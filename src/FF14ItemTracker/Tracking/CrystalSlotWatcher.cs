// 水晶欄「空格右鍵」的偵測器（階段 4A-1C 之後的第一段正式接線）。
// 4C-1 的範圍只做 watcher＋log（已結案）。4C-2 起多一件事：四關驗證通過時觸發 <see cref="EmptySlotValidated"/>，
// 由 <c>Plugin</c> 顯示確認框（26.2 限制 #4「不得右鍵直接加入追蹤」）。
// 本檔**仍然不建立 TrackedItem、不呼叫 TrackedItemRepository.Add**：加入與否的決定在 UI 端與 Plugin 端。
//
// 依據（全部來自 tests\CrystalProbe\ 的【遊戲實測】，逐筆證據在 docs\WORK_STATUS.md 23.12／25.4／26 節）：
//   1. 水晶欄 18 格對應 addon `InventoryCrystalGrid` 的節點 14～31，`eventParam` 就是該格 slot。
//   2. 空格上：右鍵送 `atkEventType=58`(DragDropClick) ＋ `eventParam=空格 slot`；左鍵完全不會送 50／51／58。
//      有物品的格子：左鍵只送 `50`(DragDropBegin)＋`51`(DragDropEnd)（真的拾起／放下），右鍵才送 `58`。
//      → 水晶欄範圍內 `58` 就是右鍵訊號（其他容器未測，不得外推）。
//   3. 具名 `AddonLifecycle.RegisterListener(PreReceiveEvent, 名稱, handler)` 在插件 reload 後、
//      背包沒有重新 Setup 的情況下也會收到事件（不需要關背包再打開）。
//   4. 同一 addon 可能有多個實例、`AddonId` 會變（實測過 119 與 115）→ **只比 `AddonName`＋`eventParam`，不比 addonId**。
using System;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Inventory;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace FF14ItemTracker.Tracking;

/// <summary>
/// 監聽水晶欄 addon 的 `PreReceiveEvent`，辨識「空格被右鍵點選」這件事，驗證後寫 log。
/// 事件回呼只記 pending slot 與時間戳；真正的讀背包與驗證都在 <see cref="IFramework.Update"/> 做。
/// </summary>
public sealed class CrystalSlotWatcher : IDisposable
{
    /// <summary>要收的事件型別：58＝`DragDropClick`（水晶欄實測為右鍵專屬）。</summary>
    private const byte DragDropClickEventType = 58;

    /// <summary>只認這個 addon（水晶欄）。其他容器本階段完全不處理。</summary>
    private const string TargetAddonName = "InventoryCrystalGrid";

    /// <summary>水晶欄的 slot 範圍（0～17，共 18 格）。</summary>
    private const int FirstSlot = 0;

    private const int LastSlot = 17;

    /// <summary>同一格連發的防抖間隔（毫秒），與 <see cref="InventoryTracker"/> 的重掃節流同值，方便對照 log。</summary>
    private const int DebounceMs = 400;

    /// <summary>水晶欄「slot → BaseId」的偏移。已在水晶欄累計實測成立，**不得外推到其他容器**。</summary>
    private const int CrystalSlotToBaseIdOffset = 2;

    private readonly IAddonLifecycle addonLifecycle;
    private readonly IGameInventory inventory;
    private readonly IClientState clientState;
    private readonly IDataManager data;
    private readonly IFramework framework;
    private readonly IPluginLog log;

    private bool subscribed;

    /// <summary>事件回呼記下的待處理 slot（－1＝沒有待處理）。</summary>
    private int pendingSlot = -1;

    /// <summary>事件回呼收到該動作的時間戳（用来量「事件 → Framework.Update」的延遲）。</summary>
    private long pendingTicks;

    /// <summary>上次實際處理的時間戳，防抖用。<see cref="long.MinValue"/>＝還沒處理過任何一次（見 <see cref="OnFrameworkUpdate"/> 的防抖條件）。</summary>
    private long lastHandledTicks = long.MinValue;

    /// <summary>已辨識出的空格右鍵次數（含驗證失敗），只供 log 核對。</summary>
    public int TriggerCount { get; private set; }

    /// <summary>
    /// 一筆「水晶欄空格被右鍵點選、且四關驗證都通過」的要求，供 UI 顯示確認框用。
    /// </summary>
    /// <param name="Slot">水晶欄 slot（0～17），來自事件的 <c>eventParam</c>。</param>
    /// <param name="BaseId">由 <c>slot + 2</c> 推定、而且已經在 Item 表查到的 BaseItemId。這是未來追蹤清單的鍵。</param>
    /// <param name="Name">Item 表查出的名稱，只供顯示與 log。</param>
    public sealed record EmptySlotRequest(int Slot, uint BaseId, string Name);

    /// <summary>
    /// 四關驗證通過時觸發。<b>觸發時还没有加入追蹤清單</b>，只代表「已送出確認框」。
    /// 真正的加入由訂閱者（<c>Plugin</c>）在使用者按「追蹤」之後做。
    /// </summary>
    public event Action<EmptySlotRequest>? EmptySlotValidated;

    /// <summary>目前還沒有結果的要求（沒有則 null）。只用来判斷「同一格又按了一次」要不要提示取代。</summary>
    private EmptySlotRequest? pendingRequest;

    /// <summary>建立監聽器。不會自動註冊，需呼叫 <see cref="Subscribe"/>。</summary>
    public CrystalSlotWatcher(
        IAddonLifecycle addonLifecycle,
        IGameInventory inventory,
        IClientState clientState,
        IDataManager data,
        IFramework framework,
        IPluginLog log)
    {
        this.addonLifecycle = addonLifecycle;
        this.inventory = inventory;
        this.clientState = clientState;
        this.data = data;
        this.framework = framework;
        this.log = log;
    }

    /// <summary>註冊水晶欄的 `PreReceiveEvent` 監聽與 `Framework.Update`。</summary>
    public void Subscribe()
    {
        if (subscribed)
            return;

        addonLifecycle.RegisterListener(AddonEvent.PreReceiveEvent, TargetAddonName, OnPreReceiveEvent);
        framework.Update += OnFrameworkUpdate;
        subscribed = true;
    }

    /// <summary>退訂（必須用同一个命名方法，否則退不掉）。</summary>
    public void Dispose()
    {
        if (!subscribed)
            return;

        addonLifecycle.UnregisterListener(AddonEvent.PreReceiveEvent, TargetAddonName, OnPreReceiveEvent);
        framework.Update -= OnFrameworkUpdate;
        subscribed = false;
    }

    /// <summary>
    /// 確認框有了結果（按「追蹤」、按「取消」或按視窗 X）之後呼叫，讓 <see cref="EmptySlotValidated"/>
    /// 那條「取代」提示只對真正還沒決定的要求出現。不影響任何追蹤資料。
    /// </summary>
    public void ClearPendingRequest()
        => pendingRequest = null;

    /// <summary>
    /// `PreReceiveEvent` 回呼：**只過濾＋記一筆 pending slot**，不讀背包、不查表、不碰 ImGui。
    /// 過濾條件依裁決：addon 名稱必須是水晶欄（不比 addonId）、`AtkEventType` 必須是 58、`EventParam` 必須在 0～17。
    /// </summary>
    private void OnPreReceiveEvent(AddonEvent type, AddonArgs args)
    {
        if (args is not AddonReceiveEventArgs receive)
            return;

        if (!string.Equals(receive.AddonName, TargetAddonName, StringComparison.OrdinalIgnoreCase))
            return;

        if (receive.AtkEventType != DragDropClickEventType)
            return;

        var slot = receive.EventParam;
        if (slot is < FirstSlot or > LastSlot)
            return;

        pendingSlot = slot;
        pendingTicks = Environment.TickCount64;
    }

    /// <summary>每一次 <see cref="IFramework.Update"/> 檢查一次是否有待處理的動作（防抖在這裡生效）。</summary>
    private void OnFrameworkUpdate(IFramework update)
    {
        var slot = pendingSlot;
        if (slot < 0)
            return;

        var now = Environment.TickCount64;
        // 第一次（lastHandledTicks 仍是 long.MinValue）一定要放過去：
        // 直接算 now - long.MinValue 會因 unchecked 溢位變成負數，負數永遠 < DebounceMs → 防抖會把每一次都擋掉。
        if (lastHandledTicks != long.MinValue && now - lastHandledTicks < DebounceMs)
            return;

        pendingSlot = -1;
        lastHandledTicks = now;
        HandleRightClickOnEmptySlot(slot, now - pendingTicks);
    }

    /// <summary>
    /// 對「水晶欄 slot 被右鍵點選」做四關驗證。任何一關失敗只記錄原因、不送出確認框；
    /// 全部通過時寫 log 並觸發 <see cref="EmptySlotValidated"/>（此時仍**沒有**加入追蹤清單）。
    /// </summary>
    /// <param name="slot">事件帶過來的 slot（0～17）。</param>
    /// <param name="latencyMs">事件到 <see cref="IFramework.Update"/> 之間花了多久。</param>
    private void HandleRightClickOnEmptySlot(int slot, long latencyMs)
    {
        TriggerCount++;

        // 關卡 1：沒登入時背包不可靠（與 InventoryTracker 用的掃描閘門同一個條件）
        if (!clientState.IsLoggedIn)
        {
            log.Information($"[ItemTracker] 水晶欄空格右鍵 slot={slot} → 驗證失敗：未登入（IsLoggedIn=false）");
            return;
        }

        // 一次走訪水晶欄，同時取得「該格是否真的空」與左右鄰居的 BaseId（鄰居用来交叉驗證偏移規律）
        var targetFound = false;
        var targetIsEmpty = false;
        uint? prevBaseId = null;
        uint? nextBaseId = null;
        var spanLength = 0;

        try
        {
            var items = inventory.GetInventoryItems(GameInventoryType.Crystals);
            spanLength = items.Length;

            for (var i = 0; i < items.Length; i++)
            {
                ref readonly var item = ref items[i];
                var itemSlot = (int)item.InventorySlot;

                if (itemSlot == slot)
                {
                    targetFound = true;
                    targetIsEmpty = item.IsEmpty || item.BaseItemId == 0;
                }
                else if (itemSlot == slot - 1 && !item.IsEmpty)
                {
                    prevBaseId = item.BaseItemId;
                }
                else if (itemSlot == slot + 1 && !item.IsEmpty)
                {
                    nextBaseId = item.BaseItemId;
                }
            }
        }
        catch (Exception e)
        {
            log.Error(e, "[ItemTracker] 水晶欄空格右鍵 slot={Slot} → 驗證失敗：讀 Crystals 失敗", slot);
            return;
        }

        // 關卡 2：該格必須在 span 裡、而且真的是空的（非空格走的是既有的右鍵選單路徑，不屬於本檔）
        if (!targetFound)
        {
            log.Information($"[ItemTracker] 水晶欄空格右鍵 slot={slot} → 驗證失敗：Crystals span（長度 {spanLength}）裡找不到這個 slot");
            return;
        }

        if (!targetIsEmpty)
        {
            log.Information($"[ItemTracker] 水晶欄空格右鍵 slot={slot} → 驗證失敗：該格不是空的");
            return;
        }

        // 關卡 3：用鄰居交叉驗證「BaseId = slot + 2」這條只在水晶欄成立的規律，兩側都驗不到就當作不成立
        var baseId = (uint)(slot + CrystalSlotToBaseIdOffset);
        var neighborText = $"{slot - 1}:{prevBaseId?.ToString() ?? "(查不到)"} {slot + 1}:{nextBaseId?.ToString() ?? "(查不到)"}";

        var prevOk = prevBaseId is not null && prevBaseId == baseId - 1;
        var nextOk = nextBaseId is not null && nextBaseId == baseId + 1;
        if (!prevOk && !nextOk)
        {
            log.Information(
                $"[ItemTracker] 水晶欄空格右鍵 slot={slot} → 驗證失敗：鄰居不符合 BaseId={baseId} 的連續規律（鄰居={neighborText}）");
            return;
        }

        // 關卡 4：Item 表查得到這個 BaseId（查不到就不該建議追蹤它）
        var sheet = data.GetExcelSheet<Item>();
        if (sheet is null)
        {
            log.Information($"[ItemTracker] 水晶欄空格右鍵 slot={slot} → 驗證失敗：GetExcelSheet<Item>() 回傳 null");
            return;
        }

        if (!sheet.TryGetRow(baseId, out var row))
        {
            log.Information($"[ItemTracker] 水晶欄空格右鍵 slot={slot} → 驗證失敗：Item 表查不到 BaseId={baseId}");
            return;
        }

        var name = row.Name.ToString();

        // 四關都過了才把這一格丟給確認框。加入追蹤本身不在這裡做（26.2 限制 #4：一定要先顯示確認框）。
        var request = new EmptySlotRequest(slot, baseId, name);

        // 上一次的確認框還沒按，又按了另一格（或同一格）→ 以最後一次為準，前一次視同取消。
        if (pendingRequest is not null)
            log.Information(
                $"[ItemTracker] 水晶欄確認框被取代：slot={pendingRequest.Slot}（{pendingRequest.Name}）→ slot={slot}（{name}）；前一次沒按按鈕，視同取消");

        pendingRequest = request;

        log.Information(
            $"[ItemTracker] 水晶欄空格右鍵：slot={slot} → 推定 BaseId={baseId}（{name}）四關驗證通過；" +
            $"鄰居={neighborText} span={spanLength} 延遲={latencyMs}ms 第 {TriggerCount} 次；已顯示確認框，按「追蹤」才會加入追蹤清單");

        EmptySlotValidated?.Invoke(request);
    }
}
