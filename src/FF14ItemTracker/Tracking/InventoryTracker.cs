// 背包事件監聽 + 數量重掃的調度者。
// 六種事件（ItemAdded/ItemRemoved/ItemChanged/ItemMoved/ItemSplit/ItemMerged）一律只標記「需要重掃」，
// 真正的數量計算交給 InventoryScanner 重掃 Inventory1～4 與水晶欄（Crystals），避免假設「一個事件只影響一格／一個物品」。
using System;
using System.Collections.Generic;
using Dalamud.Game.Inventory;
using Dalamud.Game.Inventory.InventoryEventArgTypes;
using Dalamud.Plugin.Services;

namespace FF14ItemTracker.Tracking;

/// <summary>
/// 訂閱背包事件、節流重掃、套用掃描結果。
/// </summary>
public sealed class InventoryTracker : IDisposable
{
    /// <summary>
    /// 重掃的最小間隔（毫秒）。
    /// 需要節流的原因：拖曳、堆疊、拆分等動作會在極短時間內連發多個事件（一次拖動可能同時觸發 Moved/Split/Changed），
    /// 每個事件都立刻重掃是浪費；而且在同一批事件中間掃描，讀到的可能是「搬一半」的中間狀態。
    /// 因此事件只標記待掃，真正的掃描在 Framework.Update 裡做，且兩次掃描之間至少間隔這個時間。
    /// </summary>
    private const int RecountCooldownMs = 400;

    /// <summary>空數量字典（沒有追蹤物品時套用，避免每次新建）。</summary>
    private static readonly Dictionary<uint, ItemQuantity> EmptyQuantities = new();

    private readonly TrackedItemRepository repository;
    private readonly InventoryScanner scanner;
    private readonly IGameInventory inventory;
    private readonly IFramework framework;
    private readonly IClientState clientState;
    private readonly IPluginLog log;

    private readonly Dictionary<GameInventoryEvent, int> eventCounts = new();

    private bool subscribed;
    private long lastRecountTicks = long.MinValue;

    /// <summary>建立調度者。不會自動訂閱，需呼叫 <see cref="Subscribe"/>。</summary>
    public InventoryTracker(
        TrackedItemRepository repository,
        InventoryScanner scanner,
        IGameInventory inventory,
        IFramework framework,
        IClientState clientState,
        IPluginLog log)
    {
        this.repository = repository;
        this.scanner = scanner;
        this.inventory = inventory;
        this.framework = framework;
        this.clientState = clientState;
        this.log = log;
    }

    /// <summary>累計觸發過的背包事件次數（供實測核對六種事件是否真的會觸發）。</summary>
    public IReadOnlyDictionary<GameInventoryEvent, int> EventCounts => eventCounts;

    /// <summary>已執行過的重掃次數。</summary>
    public int RecountTotal { get; private set; }

    /// <summary>因為某個背包讀取失敗而放棄套用的次數。</summary>
    public int RecountFailures { get; private set; }

    /// <summary>最近一次重掃的原因標籤。</summary>
    public string LastRecountReason { get; private set; } = "(尚未掃描)";

    /// <summary>訂閱六個背包事件與 Framework.Update。</summary>
    public void Subscribe()
    {
        if (subscribed)
            return;

        inventory.ItemAdded += OnInventoryEvent;
        inventory.ItemRemoved += OnInventoryEvent;
        inventory.ItemChanged += OnInventoryEvent;
        inventory.ItemMoved += OnInventoryEvent;
        inventory.ItemSplit += OnInventoryEvent;
        inventory.ItemMerged += OnInventoryEvent;

        framework.Update += OnFrameworkUpdate;

        subscribed = true;
    }

    /// <summary>退訂所有事件。</summary>
    public void Dispose()
    {
        if (!subscribed)
            return;

        inventory.ItemAdded -= OnInventoryEvent;
        inventory.ItemRemoved -= OnInventoryEvent;
        inventory.ItemChanged -= OnInventoryEvent;
        inventory.ItemMoved -= OnInventoryEvent;
        inventory.ItemSplit -= OnInventoryEvent;
        inventory.ItemMerged -= OnInventoryEvent;

        framework.Update -= OnFrameworkUpdate;

        subscribed = false;
    }

    /// <summary>
    /// 立刻重掃（忽略節流）。/itracker 會用，確保看到的數量是當場算出來的。
    /// </summary>
    public void ForceRecount(string reason)
        => Recount(reason, true);

    /// <summary>
    /// 六種背包事件的共同處理：只記錄與標記待掃，不在這裡動數量。
    /// 階段 3D-1：log 依「是否涉及一般背包」分流等級，欄位精簡；
    /// 事件計數（eventCounts）、MarkPending、節流與重掃流程完全沒有改動。
    /// 階段 4B：分流的判定範圍改成「掃描範圍」（Inventory1～4 ＋ 水晶欄 Crystals），
    /// 因為水晶現在會被計數了，水晶事件從 Debug 升為 Information。
    /// </summary>
    private void OnInventoryEvent(GameInventoryEvent type, InventoryEventArgs args)
    {
        eventCounts[type] = eventCounts.TryGetValue(type, out var count) ? count + 1 : 1;

        var (inScannedScope, endpoints) = DescribeEndpoints(args);

        if (inScannedScope)
        {
            // 涉及一般背包或水晶欄：保留 Information，只印事件型別與「容器/格子」
            log.Information($"[ItemTracker] 背包事件 {type} 涉及={endpoints} → 標記待重掃");
        }
        else
        {
            // 只涉及兵裝庫、鞍囊、僱員、DamagedGear、貨幣、關鍵物品等：降為 Debug
            log.Debug($"[ItemTracker] 背包事件 {type}（args={args.GetType().Name}）涉及={endpoints} → 標記待重掃");
        }

        repository.MarkPending();
    }

    /// <summary>
    /// 判斷這次事件是否涉及「掃描範圍」（Inventory1／2／3／4 ＋ Crystals），並產生精簡的「容器/格子」清單（去重，最多 3 端）。
    /// 判斷依據是 API 13 實際的 args 型別與欄位（已【反射】確認，不是推測）：
    /// <list type="bullet">
    /// <item><description><c>InventoryEventArgs.Item</c>（<c>GameInventoryItem</c>）：<c>ContainerType</c>、<c>InventorySlot</c>；所有事件都有</description></item>
    /// <item><description><c>InventoryComplexEventArgs</c>（Moved／Split／Merged 的基底）：<c>SourceInventory</c>＋<c>SourceSlot</c>、<c>TargetInventory</c>＋<c>TargetSlot</c></description></item>
    /// <item><description><c>InventoryItemAddedArgs</c>／<c>InventoryItemRemovedArgs</c>／<c>InventoryItemChangedArgs</c>：<c>Inventory</c>＋<c>Slot</c></description></item>
    /// </list>
    /// 任何一端落在掃描範圍（Inventory1～4 ＋ Crystals）就算「值得升為 Information」。
    /// 注意：只用來決定 log 等級，不影響掃描與計數。
    /// </summary>
    private static (bool InScannedScope, string Endpoints) DescribeEndpoints(InventoryEventArgs args)
    {
        // 依 API 13 的宣告順序收集端點：先 Item（複雜事件傾向是 target 側），再 args 自己的來源／目標或位置
        var containers = new List<GameInventoryType>(3);
        var slots = new List<uint>(3);

        ref readonly var item = ref args.Item;
        containers.Add(item.ContainerType);
        slots.Add(item.InventorySlot);

        switch (args)
        {
            case InventoryComplexEventArgs complex:
                containers.Add(complex.SourceInventory);
                slots.Add(complex.SourceSlot);
                containers.Add(complex.TargetInventory);
                slots.Add(complex.TargetSlot);
                break;
            case InventoryItemAddedArgs added:
                containers.Add(added.Inventory);
                slots.Add(added.Slot);
                break;
            case InventoryItemRemovedArgs removed:
                containers.Add(removed.Inventory);
                slots.Add(removed.Slot);
                break;
            case InventoryItemChangedArgs changed:
                containers.Add(changed.Inventory);
                slots.Add(changed.Slot);
                break;
        }

        var inScannedScope = false;
        var seen = new HashSet<string>();
        var parts = new List<string>(containers.Count);
        for (var i = 0; i < containers.Count; i++)
        {
            if (IsScannedScope(containers[i]))
                inScannedScope = true;

            var text = $"{containers[i]}/{slots[i]}";
            if (seen.Add(text))
                parts.Add(text);
        }

        return (inScannedScope, string.Join(",", parts));
    }

    /// <summary>
    /// 這個容器是否在掃描範圍內（範圍的定義見 <see cref="InventoryScanner"/> 的 Scopes：Inventory1～4 ＋ Crystals）。
    /// 4B 之前只比對四個主背包；水晶納入計數後一併納入，所以水晶事件的 log 從 Debug 升為 Information。
    /// </summary>
    private static bool IsScannedScope(GameInventoryType container)
        => container is GameInventoryType.Inventory1
            or GameInventoryType.Inventory2
            or GameInventoryType.Inventory3
            or GameInventoryType.Inventory4
            or GameInventoryType.Crystals;

    /// <summary>每一次 Framework.Update 檢查一次是否有待掃的變更（節流在這裡生效）。</summary>
    private void OnFrameworkUpdate(IFramework update)
    {
        if (!repository.RecountPending)
            return;

        Recount("event", false);
    }

    /// <summary>執行一次重掃並套用結果。</summary>
    private void Recount(string reason, bool ignoreCooldown)
    {
        // 注意：`lastRecountTicks` 的初始值是 `long.MinValue`，直接做減法會因 unchecked 溢位變成負數，
        // 負數永遠小於冷卻毫秒數 → 事件觸發的重掃會被無條件擋掉，直到某次 ignoreCooldown=true 的路徑
        // （/itracker、追蹤點擊走 ForceRecount）把時間戳設成真實值為止。所以第一次一定要放過去。
        if (!ignoreCooldown && lastRecountTicks != long.MinValue
            && Environment.TickCount64 - lastRecountTicks < RecountCooldownMs)
            return;

        lastRecountTicks = Environment.TickCount64;

        if (repository.Count == 0)
        {
            // 沒有追蹤任何物品時不需要掃，直接把待掃旗標清掉。
            // 注意：這裡提前返回同時保證了「沒有追蹤物品時不會印下面的重掃完成 log」
            // （階段 3D-1 要求重掃完成 log 只在有追蹤物品時輸出，由這個分支成立，不需要另外加判斷）。
            repository.ApplyScan(EmptyQuantities);
            return;
        }

        if (!clientState.IsLoggedIn)
        {
            // 未登入（選角畫面等）時背包資料可能不可用，跳過並保留待掃旗標，下次再掃。
            // 注意：IsLoggedIn 作為「能不能讀背包」的判斷只到【反射】，尚未【遊戲實測】。
            log.Information($"[ItemTracker] 目前未登入，跳過重掃（reason={reason}）");
            return;
        }

        var result = scanner.Scan(repository.TrackedBaseIds);
        if (result.Failures.Count > 0)
        {
            // 有任何一個背包掃不動，這批數字就是半套的（會把掃不到的物品誤寫成 0）。
            // 所以不套用結果，保留待掃旗標，等下一次冷卻結束後再掃。
            RecountFailures++;
            log.Warning($"[ItemTracker] 重掃未完成（reason={reason}）失敗背包={string.Join(",", result.Failures)}，不套用結果、保留待掃旗標");
            return;
        }

        repository.ApplyScan(result.Quantities);

        RecountTotal++;
        LastRecountReason = reason;

        log.Information(
            $"[ItemTracker] 重掃完成（reason={reason} 第 {RecountTotal} 次）" +
            $" 格子={result.SlotsScanned} 非空={result.NonEmptySlots} 有數量的物品={result.Quantities.Count}");
        // 這一行只在 repository.Count > 0 時才會到達（上面已有追蹤物品為 0 的分支會提前返回）→ 階段 3D-1 的降噪要求
    }
}
