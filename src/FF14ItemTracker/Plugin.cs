// FF14ItemTracker 正式插件（階段 3 + 3B + 3C）：
// 1. 物品欄右鍵選單加入「追蹤物品」（3C：補上 Prefix＝方框 I，消除 Dalamud 的前綴警告）
// 2. 點擊後取得該格物品資料
// 3. 以 BaseItemId 為追蹤鍵，同一物品只留一筆
// 4. /itracker 先重掃，再把追蹤清單與 Inventory1～4＋Crystals 的 NQ／HQ／合計數量寫進 Dalamud 日誌
//    （4H-1：這一行輸出不再進聊天視窗）
// 5. 監聽六種背包事件，事件發生後重掃背包更新數量
// 6. 登出時清空追蹤清單（4E 起另外清掉水晶欄確認框與它的 pending 要求；清空清單的語意與 log 不變）
// 7. /itracker ui 開關追蹤清單視窗（4A-1：顯示旗標只存在記憶體，不寫設定檔）
// 8. 水晶欄空格按右鍵 → 四關驗證 → 自訂確認框 → 按「追蹤」才加入清單（4C-2；追蹤鍵＝推定的 BaseItemId＝slot＋2）
// 9. 追蹤成功後自動開啟追蹤清單視窗（4D-1：兩條成功路徑都算，含「已存在只更新快照」；用 Show() 只開啟不切換，已開著不會被關掉，失敗與取消不開啟）
// 10. 追蹤清單每一列最左邊的「取消」按鈕：按了取消追蹤並從表格移除（4E）。視窗只發出刪除請求，Remove 由本檔執行；不重掃、不寫 log；清單變空也不關閉視窗
// 11. 名稱欄最前面顯示該物品的 FF14 圖示（4F-2：一律按 BaseItemId 查 Icon，查不到就畫等尺寸空白，不影響名稱與數量；尺寸＝字級並對文字垂直置中）；視窗背景改成中性灰半透明（4F-2：PushStyleColor(ImGuiCol.WindowBg) 在 Begin 前、PopStyleColor 在 End 後）
// 追蹤清單只存在記憶體，不寫入設定檔。
// 4H-1（2026-12-07，使用者裁決）：**本插件不再往遊戲聊天視窗輸出任何訊息**。十處 ChatGui.Print 全部移除
// （兩條追蹤成功路徑的「已加入追蹤…」、讀不到物品的失敗提示、/itracker ui 的開關提示、/itracker 的六行清單），
// IChatGui 的注入與只服務聊天輸出的 DescribeEventCounts() 也一併移除；**所有 PluginLog 日誌一字不動地保留**，
// 功能（追蹤／取消／掃描與節流／登出清空／水晶欄確認框／視窗開關）完全沒變。
using System;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Game.Inventory;
using Dalamud.Game.Text;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FF14ItemTracker.Tracking;
using FF14ItemTracker.Ui;

namespace FF14ItemTracker;

/// <summary>
/// 插件進入點。實作 <see cref="IDalamudPlugin"/>，由 Dalamud 注入服務。
/// </summary>
public sealed class Plugin : IDalamudPlugin
{
    /// <summary>選單上顯示的文字。</summary>
    private const string TrackMenuLabel = "追蹤物品";

    /// <summary>
    /// 選單項目的識別前綴（方框字母 I）。Dalamud 對不在子選單裡的項目要求一定要有
    /// Prefix：沒設定時它會補上自己的方框 D，並在每次開選單時噴
    /// 「has no prefix, defaulting to Dalamud's」警告（見 Dalamud ContextMenu.SetupContextMenu）。
    /// </summary>
    private const SeIconChar TrackMenuPrefix = SeIconChar.BoxedLetterI;

    /// <summary>前綴圖示顏色，沿用 Dalamud 的預設前綴色（UIColor 列 539，即 IMenuItem.DalamudDefaultPrefixColor）。</summary>
    private const ushort TrackMenuPrefixColor = 539;

    /// <summary>指令。</summary>
    private const string TrackerCommand = "/itracker";

    [PluginService]
    internal static IContextMenu ContextMenu { get; private set; } = null!;

    [PluginService]
    internal static IPluginLog PluginLog { get; private set; } = null!;

    [PluginService]
    internal static ICommandManager CommandManager { get; private set; } = null!;

    // 4H-1：原本這裡注入 IChatGui 供十處 ChatGui.Print 使用；依使用者裁決（2026-12-07）
    // 本插件不再往遊戲聊天視窗輸出任何訊息，注入連同輸出點一併移除（日誌全部保留）。

    [PluginService]
    internal static IDataManager DataManager { get; private set; } = null!;

    [PluginService]
    internal static IClientState ClientState { get; private set; } = null!;

    [PluginService]
    internal static IGameInventory GameInventory { get; private set; } = null!;

    [PluginService]
    internal static IFramework Framework { get; private set; } = null!;

    [PluginService]
    internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;

    /// <summary>
    /// Dalamud 的圖示服務（4F-2）。注入方式沿用本檔其他九個服務：<c>[PluginService]</c>，
    /// 不用 ECommons／<c>Svc</c>／<c>Service&lt;T&gt;.Get()</c>（依 4F-1 裁決 #3 與 AGENTS.md 2 節）。
    /// <para>
    /// 【官方原始碼 tag 13.0.0.16】<c>ITextureProvider : IDalamudService</c> → 在可注入清單內【官方原始碼】；
    /// 注入本身會不會成功仍要靠【遊戲實測】（探針只能給【編譯】證據，docs 24.11.2、35.2）。
    /// 本專案只有 <see cref="Ui.ItemIconSource"/> 會用它。
    /// </para>
    /// </summary>
    [PluginService]
    internal static ITextureProvider Textures { get; private set; } = null!;

    private readonly TrackedItemRepository tracked = new();
    private readonly ItemRepository items;
    private readonly InventoryTracker inventoryTracker;

    /// <summary>
    /// 名稱欄圖示的來源（4F-2）。由本檔把 <see cref="DataManager"/> ＋ <see cref="Textures"/> ＋
    /// <see cref="PluginLog"/> 包好再交給 <see cref="TrackerWindow"/>（4F-1 裁決 #3：
    /// 由 Plugin.cs 建立圖示來源物件，傳給 TrackerWindow 使用）。
    /// 它不持有需要 Dispose 的資源，所以卸載時不需要額外處理。
    /// </summary>
    private readonly ItemIconSource iconSource;

    /// <summary>水晶欄空格右鍵的偵測器（4C-1）。只負責偵測與四關驗證，驗證通過時觸發事件。</summary>
    private readonly CrystalSlotWatcher crystalWatcher;

    /// <summary>水晶欄空格的追蹤確認框（4C-2）。按「追蹤」才呼叫 <see cref="OnCrystalTrackConfirmed"/>。</summary>
    private readonly CrystalTrackDialog crystalDialog;

    /// <summary>唯讀的追蹤清單視窗（4A-1）。顯示與隱藏只存在記憶體，不寫設定檔。</summary>
    private readonly TrackerWindow trackerWindow;

    /// <summary>訂閱選單事件、登出事件，註冊指令，並開始監聽背包事件。</summary>
    /// <param name="pluginInterface">
    /// Dalamud 傳給插件的介面，4A-1 靠它底下的 <c>UiBuilder.Draw</c> 事件繪製視窗。
    /// 查證（CS0592＋反射＋官方文件）：<c>IDalamudPluginInterface</c> 不能用 attribute 注入，
    /// 必須由建構式要求（Dalamud v10 起如此；Dalamud 內部把介面當額外的建構參數傳進來）。
    /// </param>
    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        items = new ItemRepository(DataManager, PluginLog);

        inventoryTracker = new InventoryTracker(
            tracked,
            new InventoryScanner(GameInventory, PluginLog),
            GameInventory,
            Framework,
            ClientState,
            PluginLog);
        inventoryTracker.Subscribe();

        // 4A-1C 的接線：只監聽水晶欄 addon 的 PreReceiveEvent，辨識「空格被右鍵點選」並做四關驗證。
        crystalWatcher = new CrystalSlotWatcher(AddonLifecycle, GameInventory, ClientState, DataManager, Framework, PluginLog);

        // 4C-2：驗證通過後顯示確認框；只有按下「追蹤」才會真的加入追蹤清單（26.2 限制 #4、#6）。
        crystalDialog = new CrystalTrackDialog(OnCrystalTrackConfirmed, OnCrystalTrackCanceled);
        crystalDialog.Attach(pluginInterface);
        crystalWatcher.EmptySlotValidated += crystalDialog.Show;

        crystalWatcher.Subscribe();

        ContextMenu.OnMenuOpened += OnMenuOpened;
        ClientState.Logout += OnLogout;

        // 4A-1：訂閱 UiBuilder.Draw。預設不可見，所以載入後不會自己冒出視窗。
        // 4E：表格每列的「取消」按鈕只發出「要刪哪個 BaseItemId」的請求，刪除在這裡執行（只有 Plugin 動清單）。
        // 4F-2：圖示來源由本檔建立（Excel 讀 Icon ＋ 圖示服務取貼圖），再傳給視窗；
        //      視窗本身不需要知道 Dalamud 的圖示 API，也就不會碰到共享圖示的資源紀律。
        // 4F-2r3：另外把 PluginLog 傳給視窗，只用在「第一次繪製時的一行視覺診斷」（FontSize／行高／WindowBg RGBA）。
        iconSource = new ItemIconSource(DataManager, Textures, PluginLog);
        trackerWindow = new TrackerWindow(tracked, OnCancelTrackRequested, iconSource, PluginLog);
        trackerWindow.Attach(pluginInterface);

        CommandManager.AddHandler(TrackerCommand, new CommandInfo(OnTrackerCommand)
        {
            HelpMessage = "列出 FF14ItemTracker 追蹤的物品與背包數量（NQ／HQ／合計）",
        });

        PluginLog.Information("[ItemTracker] 已載入。右鍵選單可追蹤，/itracker 列出數量，/itracker ui 開關追蹤清單視窗。");
    }

    /// <summary>退訂事件、移除指令，並清空追蹤清單。</summary>
    public void Dispose()
    {
        // 先退訂 Draw：插件卸載後 UiBuilder 上不能留下自己的回呼。
        trackerWindow.Dispose();

        inventoryTracker.Dispose();

        // 4C-2：先退掉確認框（事件與繪製），再退掉偵測器本身。
        crystalWatcher.EmptySlotValidated -= crystalDialog.Show;
        crystalDialog.Dispose();
        crystalWatcher.Dispose();

        ContextMenu.OnMenuOpened -= OnMenuOpened;
        ClientState.Logout -= OnLogout;

        CommandManager.RemoveHandler(TrackerCommand);

        tracked.Clear();
        PluginLog.Information("[ItemTracker] 已卸載。");
    }

    /// <summary>
    /// 任何右鍵選單開啟都會進這裡。只有背包選單（ContextMenuType.Inventory）
    /// 且能取得該格物品時，才加入「追蹤物品」。
    /// </summary>
    private void OnMenuOpened(IMenuOpenedArgs args)
    {
        if (args.MenuType != ContextMenuType.Inventory)
            return;

        if (GetTargetItem(args.Target) is null)
            return;

        args.AddMenuItem(new MenuItem
        {
            Name = TrackMenuLabel,
            Prefix = TrackMenuPrefix,
            PrefixColor = TrackMenuPrefixColor,
            OnClicked = OnTrackClicked,
        });
    }

    /// <summary>
    /// 點擊「追蹤物品」：把該格物品加入追蹤清單。
    /// 4H-1：結果**只寫 Dalamud 日誌**，不再輸出到遊戲聊天視窗（兩條成功路徑與失敗那條都一樣）。
    /// </summary>
    private void OnTrackClicked(IMenuItemClickedArgs args)
    {
        var item = GetTargetItem(args.Target);
        if (item is null)
        {
            // 4H-1：這句話不再進聊天視窗，只寫日誌（文字一字未改，往後比對舊 log 仍成立）。
            var miss = "[ItemTracker] 讀不到該格物品，未加入追蹤。";
            PluginLog.Warning($"{miss} Target={DescribeTarget(args.Target)}");
            return;
        }

        var value = item.Value;
        var trackedItem = items.CreateTrackedItem(value);
        tracked.Add(trackedItem, out var isNew);

        // 4D-1：追蹤成功（新增與「已存在只更新快照」都算）就開啟主視窗。
        // 用 Show() 而不是 Toggle()，已經開著就不會被关闭；失敗那條路（上面 item is null）已經 return，不會走到這裡。
        trackerWindow.Show();

        // 剛加入的物品還沒有數量，立刻掃一次（忽略節流），讓接下來的回報就有數量。
        inventoryTracker.ForceRecount("track");
        var quantity = tracked.GetQuantity(trackedItem.BaseItemId);

        var state = isNew ? "已加入追蹤" : "已在追蹤清單中（已更新該格快照）";
        var message = $"[ItemTracker] {state}：{trackedItem.Name}（BaseId={trackedItem.BaseItemId}，HQ={trackedItem.SnapshotIsHq}，{trackedItem.SnapshotContainer} 第 {trackedItem.SnapshotSlot + 1} 格）背包數量 NQ={quantity.Nq} HQ={quantity.Hq} 合計={quantity.Total}";

        PluginLog.Information($"{message} ItemId={trackedItem.SnapshotItemId} 追蹤數量={tracked.Count}");
    }

    /// <summary>
    /// 確認框按下「追蹤」：把水晶欄那一格（按的當下是空的）加入追蹤清單；
    /// 結果**只寫 Dalamud 日誌**（4H-1：不再輸出到聊天視窗）。
    /// 追蹤鍵是推定出來的 BaseItemId（＝slot＋2，四關驗證已確認它存在於 Item 表），
    /// 所以這一格後來變成有物品時，既有的掃描邏輯會直接把數量算出來，不需要額外處理；
    /// 屆時對同一格再走右鍵選單的「追蹤物品」，因為 BaseItemId 相同，只會更新快照而不會多出一筆。
    /// </summary>
    private void OnCrystalTrackConfirmed(CrystalSlotWatcher.EmptySlotRequest request)
    {
        var trackedItem = items.CreateCrystalSlotTrackedItem(request.BaseId, (uint)request.Slot);
        tracked.Add(trackedItem, out var isNew);
        crystalWatcher.ClearPendingRequest();

        // 4D-1：確認框按下「追蹤」才算追蹤成功（新增與「已存在只更新快照」都算），此時開啟主視窗。
        // 走到這裡代表四關驗證已通過且使用者已確認；取消／驗證失敗不會進這個回呼。
        // 用 Show()（只開不切換）；確認框的 Request 在呼叫這個回呼之前就已經被 Close() 清掉，所以同一幀不會兩框並存。
        trackerWindow.Show();

        // 與右鍵選單那條路徑相同：剛加入的還沒有數量，立刻掃一次（忽略節流），讓接下來的回報就有數量。
        inventoryTracker.ForceRecount("crystal");
        var quantity = tracked.GetQuantity(trackedItem.BaseItemId);

        var state = isNew ? "已加入追蹤" : "已在追蹤清單中（已更新該格快照）";
        var message = $"[ItemTracker] {state}：{trackedItem.Name}（BaseId={trackedItem.BaseItemId}，HQ={trackedItem.SnapshotIsHq}，{trackedItem.SnapshotContainer} 第 {trackedItem.SnapshotSlot + 1} 格）背包數量 NQ={quantity.Nq} HQ={quantity.Hq} 合計={quantity.Total}";

        PluginLog.Information($"{message} ItemId={trackedItem.SnapshotItemId} 追蹤數量={tracked.Count} 來源＝水晶欄空格確認框");
    }

    /// <summary>確認框取消（按「取消」或視窗的 X）：不動追蹤清單，只留一行 log。</summary>
    private void OnCrystalTrackCanceled(CrystalSlotWatcher.EmptySlotRequest request)
    {
        crystalWatcher.ClearPendingRequest();
        PluginLog.Information(
            $"[ItemTracker] 已取消水晶欄空格追蹤：slot={request.Slot} 推定 BaseId={request.BaseId}（{request.Name}）；追蹤清單未變動（目前 {tracked.Count} 筆）");
    }

    /// <summary>
    /// 追蹤清單視窗「操作」欄那顆「取消」按鈕的刪除請求（4E）。
    /// <see cref="TrackerWindow"/> 只負責發出請求（它對倉庫只讀），實際刪除只發生在這裡，
    /// 沿用 4A-1 裁決 C 的分工：只有 Plugin 動追蹤清單。
    /// <list type="bullet">
    /// <item>刻意**不**呼叫 <c>ForceRecount</c>／<c>MarkPending</c>：刪一筆不會改變其他物品的數量，
    /// 重掃沒有收益（對現有掃描路徑的影響見 docs\WORK_STATUS.md 32.8）。</item>
    /// <item>刻意**不**寫 log、也不動聊天視窗：依 2026-12-03 裁決，本輪不增加取消追蹤的輸出文案，
    /// 已實測通過的既有輸出（「已加入追蹤…」「已取消水晶欄空格追蹤…」「登出…已清空」）一字不變。</item>
    /// <item><c>Remove</c> 的回傳值也不看：false 只代表這一筆在請求送達前已經不在清單裡，沒有需要補處理的狀態。</item>
    /// </list>
    /// </summary>
    private void OnCancelTrackRequested(uint baseItemId)
        => tracked.Remove(baseItemId);

    /// <summary>
    /// /itracker：先確保數量是最新的，再把追蹤清單與背包數量寫進 Dalamud 日誌。
    /// 4H-1 起**不再有任何聊天視窗輸出**（含 <c>/itracker ui</c> 的開關提示）→ 打指令時聊天視窗不會有回應。
    /// <c>/itracker ui</c> 只開關視窗，不重掃也不動追蹤資料。
    /// </summary>
    private void OnTrackerCommand(string command, string arguments)
    {
        // 4A-1：子參數 ui ＝只切換視窗顯示。這一段刻意放在 ForceRecount 之前，
        // 所以它不會觸發重掃，也不會讀寫追蹤清單；其他寫法（包含空字串與別的字樣）
        // 一律走原本那條路。
        if (!string.IsNullOrEmpty(arguments)
            && arguments.Trim().Equals("ui", StringComparison.OrdinalIgnoreCase))
        {
            trackerWindow.Toggle();
            return;
        }

        // 忽略節流，保證指令輸出對應「按下指令那一刻」的背包狀態。
        inventoryTracker.ForceRecount("command");

        var list = tracked.Snapshot();
        if (list.Count == 0)
            return;

        // 4H-1：刪掉聊天輸出後，這個迴圈只剩「湊出合計」一個目的，而合計喂的是下面那行日誌
        // （/itracker 的數量仍然要在 Dalamud 日誌裡查得到）。GetQuantity 是唯讀，
        // 呼叫次數與原本相同（每筆一次），掃描與節流邏輯完全沒動。
        var grandTotal = 0;
        foreach (var item in list)
            grandTotal += tracked.GetQuantity(item.BaseItemId).Total;

        PluginLog.Information($"[ItemTracker] /itracker 列出 {list.Count} 筆，合計 {grandTotal}");
    }

    /// <summary>
    /// 登出時清空追蹤清單（不寫設定檔，所以登出後就沒了）。
    /// 4E 只在**後面**追加「清掉水晶欄確認框與它的 pending 要求」，
    /// 原本的 <c>tracked.Clear()</c> 語意與那行 log 一字未動（AGENTS.md 2 節／4 節 #6：不得修改登出清空行為）。
    /// </summary>
    private void OnLogout(int type, int code)
    {
        var before = tracked.Count;
        tracked.Clear();

        // 4E：水晶欄的確認框開著的時候登出，框會留在畫面上（第三十九次已目視確認，docs 31.6 步 10）。
        // CrystalTrackDialog.Clear() 只把存起來的要求清掉，**不會**呼叫取消回呼（Ui\CrystalTrackDialog.cs 的 Clear），
        // 所以不會多出一行「已取消水晶欄空格追蹤…」，也不會動追蹤清單。
        // ClearPendingRequest() 是把 watcher 那筆「還沒決定」的要求一起作廢，
        // 否則登出後再對同一格按右鍵，會看到「水晶欄確認框被取代…」那行 log（要求明明已經不該存在）。
        // 這裡只清 UI 與 pending 狀態，不擴大到其他視窗，也不改登出流程本身（2026-12-03 裁決 #3）。
        crystalDialog.Clear();
        crystalWatcher.ClearPendingRequest();

        PluginLog.Information($"[ItemTracker] 登出（type={type} code={code}），追蹤清單已清空（原本 {before} 筆）");
    }

    /// <summary>
    /// 從選單 Target 取出該格物品；不是背包目標、或該格是空格時回傳 null。
    /// </summary>
    private static GameInventoryItem? GetTargetItem(MenuTarget? target)
    {
        if (target is not MenuTargetInventory inventoryTarget)
            return null;

        var item = inventoryTarget.TargetItem;
        if (item is null || item.Value.IsEmpty)
            return null;

        return item;
    }

    /// <summary>把 MenuTarget 的實際型別名稱寫成字串，供記錄用。</summary>
    private static string DescribeTarget(MenuTarget? target)
        => target is null ? "null" : target.GetType().Name;
}
