// 水晶欄空格右鍵的確認框（階段 4C-2）。
// 為什麼要有這個框：依 26.2 限制 #4，水晶欄空格**不得**右鍵直接加入追蹤，一定要先確認；
// #5 要求框裡要顯示水晶名稱（讓使用者知道即將追蹤哪一種水晶）；#6 取消＝不加入。
// 這裡只負責「顯示＋取得決定」：加入追蹤本身由 Plugin.cs 做（只有它持有 TrackedItemRepository 與 InventoryTracker）。
//
// 為什麼用普通視窗、不用 ImGui 的 popup／modal（【反射】Dalamud.Bindings.ImGui 1.0.0.0，`ImGui` 型別 1607 個靜態方法）：
//   本 runtime 沒有 OpenModal／CloseModal；只有 OpenPopup／BeginPopupModal／EndPopup／CloseCurrentPopup 那套，
//   而 OpenPopup 要在「已經 Begin 了的視窗」上下文裡呼叫，本檔案的 Draw 回呼沒有這種宿主視窗。
//   ImGuiWindowFlags.Modal（＝134217728）的存在只能標【反射】，它的語意與使用限制未查證 →
//   依「不得虛構 API」的規則，沿用 4A-1 已【遊戲實測】的 Begin(name, ref open, flags) 模式（見 TrackerWindow）。
// 用到的其他簽名全部【反射】自同一個組件：
//   Button(ImU8String, Vector2)、SameLine()、Separator()、TextDisabled(ImU8String)、SetNextWindowSize(Vector2, ImGuiCond)。
using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;
using FF14ItemTracker.Tracking;

namespace FF14ItemTracker.Ui;

/// <summary>
/// 水晶欄空格追蹤的確認框。只畫東西與回報決定：不讀背包、不查 Item 表、不動追蹤清單。
/// </summary>
internal sealed class CrystalTrackDialog : IDisposable
{
    /// <summary>視窗標題，同時也是 ImGui 的視窗識別字串。</summary>
    private const string WindowTitle = "FF14 Item Tracker: track crystal?";

    /// <summary>確認按鈕的文字。</summary>
    private const string ConfirmLabel = "追蹤";

    /// <summary>取消按鈕的文字（26.2 限制 #6：取消＝不加入）。</summary>
    private const string CancelLabel = "取消";

    /// <summary>按鈕寬度（像素）。高度給 0 是由 ImGui 依文字自動決定。</summary>
    private const float ButtonWidth = 110f;

    private readonly Action<CrystalSlotWatcher.EmptySlotRequest> onConfirmed;
    private readonly Action<CrystalSlotWatcher.EmptySlotRequest> onCanceled;

    /// <summary>訂閱時記住用的介面，Dispose 時靠它退訂。</summary>
    private IDalamudPluginInterface? host;

    /// <summary>是否已經訂閱過 Draw，避免重複訂閱。</summary>
    private bool subscribed;

    /// <summary>目前要確認的內容；null＝沒有待確認的要求（這時不會畫視窗）。</summary>
    public CrystalSlotWatcher.EmptySlotRequest? Request { get; private set; }

    /// <summary>建立確認框。不會自動訂閱繪製，需呼叫 <see cref="Attach"/>。</summary>
    /// <param name="onConfirmed">按下「追蹤」時呼叫，參數是那一格的要求。</param>
    /// <param name="onCanceled">按下「取消」或視窗的 X 時呼叫。</param>
    internal CrystalTrackDialog(
        Action<CrystalSlotWatcher.EmptySlotRequest> onConfirmed,
        Action<CrystalSlotWatcher.EmptySlotRequest> onCanceled)
    {
        this.onConfirmed = onConfirmed;
        this.onCanceled = onCanceled;
    }

    /// <summary>訂閱 Dalamud 的繪製事件。重複呼叫不會訂閱兩次。</summary>
    /// <param name="pluginInterface">插件介面，Draw 事件掛在它旗下的 UiBuilder 上。</param>
    public void Attach(IDalamudPluginInterface pluginInterface)
    {
        if (subscribed)
            return;

        host = pluginInterface;
        pluginInterface.UiBuilder.Draw += OnDraw;
        subscribed = true;
    }

    /// <summary>顯示一筆確認要求。已經有未決要求時直接以最新的為準（取代的提示由 watcher 寫 log）。</summary>
    public void Show(CrystalSlotWatcher.EmptySlotRequest request)
        => Request = request;

    /// <summary>
    /// 清掉目前的確認要求，**不算**取消（不會呼叫取消回呼）。
    /// 給「要求已經由別處處理掉」的路徑用，例如插件卸載。
    /// </summary>
    public void Clear()
        => Request = null;

    /// <summary>退訂 Draw，免得插件卸載後回呼還留在 UiBuilder 上。</summary>
    public void Dispose()
    {
        if (!subscribed || host is null)
            return;

        host.UiBuilder.Draw -= OnDraw;
        subscribed = false;
        host = null;
        Request = null;
    }

    /// <summary>
    /// 每一幀由 Dalamud 的繪製事件派發。沒有待確認要求時直接返回；
    /// <c>Begin</c> 回傳 false 時一樣要呼叫 <c>End</c>，而且那條路也要檢查 X 有沒有被按（AGENTS.md 4 節 #8）。
    /// 決定一律在 <c>End</c> 之後才付諸執行，避免在 ImGui 呼叫棧還打開的時候去動追蹤清單。
    /// </summary>
    private void OnDraw()
    {
        var request = Request;
        if (request is null)
            return;

        ImGui.SetNextWindowSize(new Vector2(360f, 150f), ImGuiCond.FirstUseEver);

        // 傳 ref open 是為了讓標題列出現 X；X 被按視為取消。
        var open = true;

        if (!ImGui.Begin(WindowTitle, ref open, ImGuiWindowFlags.NoCollapse))
        {
            ImGui.End();

            if (!open)
                Close(request, false);

            return;
        }

        // 26.2 限制 #5：要顯示水晶名稱，讓使用者知道即將追蹤哪一種水晶。
        ImGui.Text($"即將加入追蹤：{request.Name}");
        ImGui.Text($"BaseId={request.BaseId}｜水晶欄第 {request.Slot + 1} 格（這一格現在是空的）");
        ImGui.TextDisabled("數量會從 0 開始追蹤；這一格變成有物品之後，數量會跟著背包變化。");
        ImGui.Separator();

        var confirmed = ImGui.Button(ConfirmLabel, new Vector2(ButtonWidth, 0f));

        ImGui.SameLine();

        var canceled = ImGui.Button(CancelLabel, new Vector2(ButtonWidth, 0f));

        ImGui.End();

        if (confirmed)
            Close(request, true);
        else if (canceled || !open)
            Close(request, false);
    }

    /// <summary>清掉要求並回報給 Plugin。先清再呼叫，回呼裡就不會看到已經關閉的框。</summary>
    private void Close(CrystalSlotWatcher.EmptySlotRequest request, bool confirmed)
    {
        Request = null;

        if (confirmed)
            onConfirmed(request);
        else
            onCanceled(request);
    }
}
