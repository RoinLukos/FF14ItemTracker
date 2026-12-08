// 追蹤清單視窗（階段 4A-1 建立，4E 加了取消鈕，4F-2 加了物品圖示與半透明背景）：
// 把 TrackedItemRepository 裡的現值畫成五欄表格，每一列最左邊多一顆「取消」按鈕。
// 4F-2：名稱欄內部改成「圖示＋SameLine＋名稱」（不新增第六欄，五欄結構／欄寬／取消鈕 ID 全部不變），
// 背景改成中性灰＋半透明：**十二個**色一起 Push（WindowBg／TitleBg／TitleBgActive／TitleBgCollapsed／TableRowBgAlt／
// TableHeaderBg／Border／TableBorderStrong／TableBorderLight／Button／ButtonHovered／ButtonActive）
// 在 <c>Begin</c> 前、<c>PopStyleColor(WindowStyleColors.Length)</c> 在 <c>End</c> 後。
// 取代最初的 SetNextWindowBgAlpha(0.65f)：那一式只改 alpha 不改色相，遊戲內看起來不夠「灰透」；
// 只推 WindowBg 也不夠，因為視窗面積大部分被標題列、表格標題列與隔行列底蓋住。
// 圖示的取得與繪製全部交給 ItemIconSource，本檔只決定「圖示多大、失敗也要佔位」。
// 4F-2r3／r4／r5 那段**只寫一次**的視覺診斷 log（sizes／style.Colors／Push 前後的有效色）與
// 4G-0 的逐列矩形探針（RowProbe／WriteRowDiagnostics）**都在 4G-3 收尾輪拆掉**：兩件事的結論都已拿到
// （色罩由 WindowStyleColors 十二色決定；圖示偏上的根因是錨點，不是排版管道）。
// 本檔現在只剩**一行**尺寸診斷（WriteSizeDiagnostic，只在目標寬或高改變、或列高安全網有變化的那一幀印）。
// 拆掉之後本檔不再呼叫 GetItemRectMax／GetColorU32（GetItemRectMin 只留一处，
// 就是 4G-1 A1 錨點讀名稱文字矩形那一式）。
// 4H-2 起本檔重新用 GetCursorScreenPos()，但**只用于對照測量**（EndTable 前後各讀一次，反推表格實際高），
// 不參與排版；GetContentRegionAvail() 也只在名稱欄量一次，用來確認換行寬與預測一致。
// 這裡仍然不做任何數量計算、不直接改追蹤清單、不觸發重掃：按下按鈕只是「發出刪除請求」，
// 實際刪除由 Plugin.cs 執行（沿用 4A-1 裁決 C：只有 Plugin 動清單）。
// 開關有兩個：/itracker ui 與視窗右上角的 X，兩者都只改 Visible 這個旗標。
// 4D-1：追蹤成功時由 Plugin 呼叫 Show()，只把 Visible 設成 true（不切換），所以已開著不會被關掉。
// 4E：清單變空（含刪掉最後一筆）不會關閉視窗，只在表格下方多顯示一行提示。
// 4G-2：視窗高度改成「隨追蹤筆數調整」＋ Begin 加 ImGuiWindowFlags.NoResize（使用者裁決核准放棄手動調尺寸）。
// 高度一律由 style／字型度量算出（標題列＋上下內距＋表頭＋N 列），不寫死像素、也不用 AlwaysAutoResize；
// 4H-2 起**寬度也是算出來的**（WindowWidth 那個固定值已移除），而且**列高不再是固定一列高**：
// 名稱欄先擴大到「最長名稱不用換行」，只有撞到螢幕上限仍放不下才換行，
// 換行之後該列的實際高度一併計入總高度（逐列相加，不是「筆數 × 固定列高」）。
// 4H-2r2：送給 SetNextWindowSize 的寬高一律取整數（imgui.cpp:7194 會 IM_FLOOR 吃掉小數），
// 欄寬也照 imgui_tables.cpp:920 的 IM_FLOOR 建模，否則名稱會少不到 1px 而多換一行（一個字）。
// 公式與各條 imgui 1.88 原始碼依據寫在 MeasureWindowLayout()。
// 用得到的 ImGui 簽名全部出自 docs\WORK_STATUS.md 第 17 節（4A-0 反射），
// 以及開工前探針專案補的【編譯】證據（ImU8String 隱式轉換、插值字串、Vector2、尾端參數可省略）；
// 4E 新用到的那幾式（五欄 BeginTable、WidthFixed 的「操作」欄、Button(ImU8String,Vector2) 搭配
// 「取消##{BaseId}」這種 label、TextDisabled）由 tests\UiProbe\ 的探針補【編譯】證據；
// 4F-2 新用到的那幾式（Dummy(Vector2)、GetTextLineHeight、GetFontSize、GetCursorScreenPos、
// GetWindowDrawList ＋ ImDrawListPtr.AddImage(ImTextureID,Vector2,Vector2)、
// PushStyleColor(ImGuiCol,Vector4)／PopStyleColor(int)、
// TryGetFromGameIcon／TryGetWrap／Handle）由 tests\IconProbe\ 補【編譯】證據（docs 24.11、35 節），
// 其中 GetCursorScreenPos／GetWindowDrawList／AddImage／PushStyleColor(ImGuiCol,Vector4)
// 這四式的【編譯】證據是本輪正式碼建置本身（反射查證見 docs 24.11）。
// 4F-2 r6 另用到：static ImFontPtr ImGui.GetFont()、ImFontPtr.IsNull／Ascent／Descent／FontSize
// ＝【反射】（tools\reflect 對 Dalamud.Bindings.ImGui.dll），【編譯】證據是本次正式碼建置。
// 4G-2 另用到：static Vector2 ImGui.CalcTextSize(ImU8String, bool, float)、
// static Vector2 ImGui.GetWindowSize()、static void ImGui.SetNextWindowSize(Vector2, ImGuiCond)、
// ImGuiStyle.WindowPadding／FramePadding／CellPadding／ItemSpacing／WindowMinSize（Vector2）
// ＝【反射】同一輪 tools\reflect 查過（CalcTextSize 只讀 g.Font／g.FontSize，不需要 current window，
// 見 imgui.cpp:4980-5001），【編譯】證據是本次正式碼建置。
// 4H-2 另用到（這輪 tools\reflect 對同一顆 DLL 查過＝【反射】，【編譯】證據是本次正式碼建置）：
// static Vector2 ImGui.GetContentRegionAvail()、static Vector2 ImGui.GetItemRectSize()、
// static ImGuiViewportPtr ImGui.GetMainViewport()（ImGuiViewportPtr.WorkPos／WorkSize 都是 Vector2）、
// static void ImGui.PushTextWrapPos(float)／static void ImGui.PopTextWrapPos()、
// static void ImGui.SetNextWindowPos(Vector2, ImGuiCond)、static bool ImGui.IsWindowCollapsed()、
// ImGuiStylePtr.CellPadding／WindowPadding／FramePadding／ItemSpacing／WindowMinSize（Vector2）、
// ImGuiTableColumnFlags.NoResize（欄位旗標，不是視窗旗標）。
// 註：綁定**沒有** ImGuiStyle.ColumnMinWidth，但 ImGui 那邊的欄位下限是
// ImMax(1, style.FramePadding.x)（imgui_tables.cpp:727），FramePadding 取得到，所以照樣能算。
// 同一輪反射也確認：**沒有** GetTitleBarHeight()，所以標題列高只能按 imgui_internal.h:2152 自己算。
// ⚠ 這個綁定**沒有** GetTextBaseLineOffsetY 之类的基線輔助函式（同一輪反射查過、不存在），
//   所以基線只能自己從 ImFontPtr.Ascent 換算。
using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FF14ItemTracker.Tracking;

namespace FF14ItemTracker.Ui;

/// <summary>
/// 追蹤清單視窗。由 <see cref="Dalamud.Interface.IUiBuilder.Draw"/> 驅動，
/// 對倉庫只讀 <see cref="TrackedItemRepository.Snapshot"/> 與 <see cref="TrackedItemRepository.GetQuantity"/>；
/// 「取消」按鈕不會自己刪資料，只把要刪的 BaseItemId 交給建構式傳進來的回呼（由 Plugin 執行刪除）。
/// 名稱欄的圖示由建構式傳進來的 <see cref="ItemIconSource"/> 提供（4F-2）；
/// 圖示出了任何問題都不影響名稱、數量與取消按鈕。
/// </summary>
internal sealed class TrackerWindow : IDisposable
{
    /// <summary>視窗標題，同時也是 ImGui 的視窗識別字串。</summary>
    private const string WindowTitle = "FF14 Item Tracker";

    /// <summary>表格的識別字串（同一視窗內唯一）。</summary>
    private const string TableName = "tracked_items";

    /// <summary>
    /// 4H-2：寬度上限的餘量（像素）。視窗最大寬度＝主螢幕工作區寬（<c>GetMainViewport().WorkSize.X</c>）
    /// 減掉這個值，也就是**永遠留至少這麼多像素不被視窗蓋住**（裁決 2：不用固定解析度、也不用百分比方案）。
    /// 原本的 <c>WindowWidth = 430f</c> 已移除：寬度現在每幀由 <see cref="MeasureWindowLayout"/> 量出來。
    /// </summary>
    private const float ViewportWidthMargin = 40f;

    /// <summary>
    /// 寬高髒檢查的容差（像素）。目標尺寸是浮點度量加出來的，比較時留一點餘寬，
    /// 避免 0.0000x 的差讓它每幀都重設一次尺寸。寬與高共用同一個容差（裁決要求兩者一致）。
    /// </summary>
    private const float SizeEpsilon = 0.01f;

    /// <summary>
    /// 「表格實際高比預測高」要補安全網的觸發門檻（像素）。低於這個值當作浮點／<c>Floor</c> 取整的雜訊，
    /// 不補也不 log（預測本來就允許比實際多一點點）。與 <see cref="SizeEpsilon"/> 不同用途：
    /// 那個是「尺寸要不要重設」的容差，這個是「模型低估多少才需要保險」。
    /// </summary>
    private const float SafetyEpsilon = 0.5f;

    /// <summary>
    /// 名稱欄**文字**寬度的下限，單位是「幾個字級」（裁決 4）。它只進了「視窗最小寬度」的組成，
    /// 作用是讓視窗再窄也不該把名稱欄壓到只剩一兩個字；正常情況（工作區寬度遠大於需求）它不會介入。
    /// </summary>
    private const float NameMinTextWidthInFontSizes = 4f;

    /// <summary>
    /// 五欄表格的欄定義（順序＝畫面順序）。4G-2 起把「欄名」收齊成一份：
    /// 表頭列的高度要照 imgui_tables.cpp:2806-2821 <c>TableGetHeaderRowHeight()</c> 的方式量，
    /// 而它量的是**各欄的欄名文字**，所以這裡一定要與 <c>TableSetupColumn</c> 用的字串完全一致，
    /// 否則「算出來的表頭高」與「實際表頭高」會變成兩套資料來源。
    /// <para>
    /// 4H-2 起**欄寬不在這份定義裡**：寬度每幀由 <see cref="MeasureWindowLayout"/> 量出來，
    /// 這裡只剩「欄名＋寬度策略」。名稱欄仍然是 <c>WidthStretch</c>（它的第三參數是權重，
    /// 傳 0 會被當成 stretch 權重 → 見 AGENTS 4 節 #8，所以那一欄走兩參數的多載）。
    /// 其餘四欄是 <c>WidthFixed</c> ＋ <c>NoResize</c>：加 <c>NoResize</c> 之後，
    /// <c>TableSetupColumn</c> 的第三參數才會**每幀**都被當成寬度
    /// （imgui_tables.cpp:804-805 把 <c>WidthAuto</c> 鎖成 <c>InitStretchWeightOrWidth</c>，
    /// 再由 855-856 套回 <c>WidthRequest</c>；不加 <c>NoResize</c> 時那個寬度只在 IsInitializing 那幾幀生效）。
    /// 表格本身**不加** <c>ImGuiTableFlags_Resizable</c>（裁決 1）。
    /// </para>
    /// </summary>
    private static readonly (string Label, ImGuiTableColumnFlags Flags)[] TableColumns =
    {
        ("操作", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize),
        ("名稱", ImGuiTableColumnFlags.WidthStretch),
        ("NQ", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize),
        ("HQ", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize),
        ("合計", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize),
    };

    /// <summary>五欄在 <see cref="TableColumns"/> 裡的索引。度量與繪製兩邊都用它，避免寫死位置的數字散落兩處。</summary>
    private const int ActionColumnIndex = 0;

    /// <summary>名稱欄索引（只有這一欄是 WidthStretch，<c>TableSetupColumn</c> 的第三參數不能給寬度）。</summary>
    private const int NameColumnIndex = 1;

    private const int NqColumnIndex = 2;

    private const int HqColumnIndex = 3;

    private const int TotalColumnIndex = 4;

    // 三個數字欄的**下限**寬度（像素）。實際寬度＝max(下限, 該欄欄名寬, 該欄最大數量文字寬)（裁決 4）：
    // 下限保證表頭與數量不會被擠成一坨，上限那邊則不因為數量只有一位數就浪費空間。
    // 必須搭配 WidthFixed，第三參數才會被當成「寬度」；
    // 如果 flags 沒給寬度策略（None），第三參數會被當成 stretch 的「權重」，欄位就壞了。
    // 依據是上游 imgui_tables.cpp：沒給策略卻傳了數值會觸發
    // "can only specify width/weight if sizing policy is set explicitly"，
    // 且表格不可調寬時，該數值會被當成 StretchWeight（權重）而不是像素寬度。
    private const float NqColumnMinWidth = 60f;
    private const float HqColumnMinWidth = 60f;
    private const float TotalColumnMinWidth = 70f;

    /// <summary>
    /// 按鈕 label 的顯示部分。實際傳給 ImGui 的 label 是 <c>取消##{BaseItemId}</c>：
    /// <c>##</c> 之後的文字 ImGui 不顯示、只拿去算 ID，所以同一欄內每一顆按鈕的 ID 都不同，
    /// 不需要 PushID／PopID（依 2026-12-03 裁決採這種寫法；探針證據見 docs 的 33 節）。
    /// </summary>
    private const string CancelButtonText = "取消";

    /// <summary>清單為空時顯示在表格下方的提示（只顯示文字，不關閉視窗）。</summary>
    private const string EmptyListHint = "目前沒有追蹤項目。";

    /// <summary>
    /// 本視窗要覆蓋的樣式色（4F-2 第三輪裁決＝背景＋標題＋表格標題＋邊框＋按鈕三態）。
    /// 全部在 <c>ImGui.Begin</c> 之前 <c>PushStyleColor</c>、在 <c>ImGui.End</c> 之後
    /// <c>PopStyleColor(WindowStyleColors.Length)</c> → 只影響這個視窗，不動全域主題、也不影響別的插件。
    /// **要調視覺效果就只改這張表**：加一個色就多一條列、減一個色就刪一條列，Pop 的數量跟著表長度自動變，
    /// 不會出現「Push 了 N 個只 Pop M 個」這種失配對。
    /// <para>
    /// 這張表是逐步長出來的，每一層都有【遊戲實測】的診斷 log 作為依據（完整記錄在 docs\WORK_STATUS.md 24.11）：
    /// <list type="bullet">
    /// <item><c>WindowBg</c>：最初的偏藍來源，但視窗面積大部分被下面幾層蓋住，所以它一個人改不夠。</item>
    /// <item><c>TableRowBgAlt</c>：Dalamud 預設 (0.137,0.161,0.216,α0.400)，B 比 R 高 0.08，是「整塊偏藍」的主因。</item>
    /// <item><c>TitleBg</c>／<c>TitleBgActive</c>：實測發現只推 <c>TitleBg</c> 時標題列**完全沒變色**
    /// （log 顯示它確實套上了：after=(0.110,0.110,0.110,α0.749)）→ 活躍視窗的標題用的其實是
    /// <c>TitleBgActive</c>（【反射】三個 Title 色都存在：TitleBg=10、TitleBgActive=11、TitleBgCollapsed=12）。
    /// 兩個都推成同一個灰，同時驗證這個判斷。
    /// 注：「活躍視窗用 TitleBgActive」已由【遊戲實測】證實（4F-2 之後標題確實是灰的）。
    /// </item>
    /// <item><c>TitleBgCollapsed</c>：4G-0 使用者回報「視窗**摺疊**之後顏色會變回藍色系」→ 摺疊時的標題列
    /// 用的就是這一層（前几輪依裁決不推它，所以只有它留著 Dalamud 的藍色預設）。本輪起也推成同一個灰。
    /// 注意推它的時機仍然正確：Push 都在 <c>Begin</c> 之前，摺疊時 <c>Begin</c> 回傳 false 也已經生效，
    /// 而且摺疊那條路徑一樣會 <c>PopStyleColor(WindowStyleColors.Length)</c> → 堆疊不會失衡。</item>
    /// <item><c>TableHeaderBg</c>：全域預設 (0.137,0.161,0.216,α1.000)，完全不透明，就是「操作／名稱／NQ／HQ／合計」
    /// 那一條偏藍帶的元凶（上一版完全沒推它）。</item>
    /// <item><c>Border</c>／<c>TableBorderStrong</c>／<c>TableBorderLight</c>：全域預設 (0.227,0.267,0.345,α1.000)
    /// 一類的藍灰邊框與格線（本輪裁決解禁）。</item>
    /// <item><c>Button</c>／<c>ButtonHovered</c>／<c>ButtonActive</c>：Dalamud 預設 (0.227,0.424,0.659)／
    /// (0.259,0.471,0.722)／(0.180,0.329,0.533)，是畫面裡最藍的三顆「取消」鈕（本輪裁決解禁）。
    /// 三個值刻意保留明暗階（0.22 → 0.32 → 0.16），不然滑鼠移到按鈕上會看不出變化。</item>
    /// </list>
    /// </para>
    /// <para>
    /// 仍然**不推**<c>TableRowBg</c>（Dalamud 預設 α=0，本來就全透明，推它反而會蓋掉透明背景）。
    /// </para>
    /// <para>
    /// 【反射】<c>static void PushStyleColor(ImGuiCol idx, Vector4 col)</c>、<c>static void PopStyleColor(int count)</c>；
    /// 表裡每個枚舉名稱都在本 runtime 的 <c>ImGuiCol</c> 裡查過（TitleBgActive=11、TableHeaderBg=44、
    /// TableBorderStrong=45、TableBorderLight=46、Border=5、Button/Hovered/Active=21/22/23）。
    /// </para>
    /// </summary>
    private static readonly (ImGuiCol Col, Vector4 Color)[] WindowStyleColors =
    {
        (ImGuiCol.WindowBg, new Vector4(0.11f, 0.11f, 0.11f, 0.75f)),
        (ImGuiCol.TitleBg, new Vector4(0.11f, 0.11f, 0.11f, 0.75f)),
        (ImGuiCol.TitleBgActive, new Vector4(0.11f, 0.11f, 0.11f, 0.75f)),
        (ImGuiCol.TitleBgCollapsed, new Vector4(0.11f, 0.11f, 0.11f, 0.75f)),
        (ImGuiCol.TableRowBgAlt, new Vector4(0.15f, 0.15f, 0.15f, 0.35f)),
        (ImGuiCol.TableHeaderBg, new Vector4(0.15f, 0.15f, 0.15f, 0.60f)),
        (ImGuiCol.Border, new Vector4(0.35f, 0.35f, 0.38f, 0.65f)),
        (ImGuiCol.TableBorderStrong, new Vector4(0.35f, 0.35f, 0.38f, 0.65f)),
        (ImGuiCol.TableBorderLight, new Vector4(0.25f, 0.25f, 0.28f, 0.40f)),
        (ImGuiCol.Button, new Vector4(0.22f, 0.22f, 0.24f, 0.85f)),
        (ImGuiCol.ButtonHovered, new Vector4(0.32f, 0.32f, 0.35f, 0.90f)),
        (ImGuiCol.ButtonActive, new Vector4(0.16f, 0.16f, 0.18f, 0.95f)),
    };

    private readonly TrackedItemRepository tracked;

    /// <summary>
    /// 名稱欄那顆圖示的來源（4F-2）。取圖、失敗佔位、資源紀律全部在它內部，
    /// 本檔只負責在名稱欄呼叫它，然後照原本的方式畫名稱。
    /// </summary>
    private readonly ItemIconSource icons;

    /// <summary>
    /// 「取消」按鈕被按時要呼叫的回呼：只負責把「要刪哪個 BaseItemId」交出去，
    /// 實際刪除由 Plugin.cs 執行（只有 Plugin 動清單，沿用 4A-1 裁決 C 的分工）。
    /// </summary>
    private readonly Action<uint> onCancelRequested;

    /// <summary>
    /// 只用來寫**一行**尺寸診斷（<see cref="WriteSizeDiagnostic"/>，4G-3 之後本檔只剩這一處 log）。
    /// 由 Plugin.cs 把 <c>[PluginService] PluginLog</c> 傳進來（本類別不自己抓服務）。
    /// </summary>
    private readonly IPluginLog log;

    /// <summary>
    /// 上一次真的送給 <c>SetNextWindowSize</c> 的尺寸（(0,0)＝這一輪還沒套過）。
    /// 4H-2 起寬與高**共用同一個髒檢查**：只有 X 或 Y 任一項與這裡差超過 <see cref="SizeEpsilon"/>
    /// 才再送一次 <c>SetNextWindowSize</c>，不是每幀無條件送（需求裁決）。
    /// </summary>
    private Vector2 appliedWindowSize;

    /// <summary>
    /// 這一幀準備套用的寬度是否比上一幀**更寬**。只有「變寬、而且右界會超出工作區」才回推 X（裁決 3）；
    /// 變窄一律不動位置。由 <see cref="ApplyWindowSize"/> 設定、給 <see cref="ApplyWindowPosIfNeeded"/> 用。
    /// </summary>
    private bool widthIncreased;

    /// <summary>
    /// 上一幀（<c>Begin</c> 成功之後）讀到的視窗位置。<c>SetNextWindowPos</c> 必須在 <c>Begin</c> **之前**呼叫，
    /// 而 <c>GetWindowPos()</c> 只能在 <c>Begin</c> 之後讀到這個視窗 → 所以位置一律用「上一幀的實際值」，
    /// 也就是先量再修；使用者自己拖動視窗之後，下一幀就用新位置重新判斷，不會每幀強制定位。
    /// </summary>
    private Vector2 lastWindowPos;

    /// <summary><see cref="lastWindowPos"/> 是否已經有值（第一幀、或上一幀被折疊時沒有）。</summary>
    private bool lastWindowPosKnown;

    /// <summary>
    /// 4H-2 列高預測的安全網（像素）。做法：<see cref="DrawTableAndCollectCancellations"/> 每幀量一次
    /// 「表格實際畫了多高」，若**比** <see cref="MeasureWindowLayout"/> 預測的還高，就把差額加到下一幀的總高上
    /// （只增不減：分析式算出的表格高比實際多 <c>CellPadding.Y</c> 的餘量，往下修會破壞 4G-2 已驗收的 88.00／28.00）。
    /// 它是「模型假設錯了也不會裁切名稱」的保險，不是高度公式的一部分；為 0 時完全照分析式。
    /// </summary>
    private float heightSafety;

    /// <summary>
    /// 4G-2 診斷：這一幀真的改過尺寸，就在畫完表格之後印一行組成分解
    /// （數量與尺寸都沒變就不印，不會洗日誌）。4H-2 起寬度改變也會觸發它。
    /// </summary>
    private bool sizeLogPending;

    /// <summary>4H-2 診斷：<see cref="heightSafety"/> 這一幀有變化 → 記在它下面那一行一起印。</summary>
    private bool safetyLogPending;

    /// <summary>
    /// 4H-2 對照用（每幀由 <see cref="DrawTableAndCollectCancellations"/> 重算）：EndTable 之後量到的
    /// 「表格實際高度」，用來與預測的 <c>HeaderHeight ＋ RowsHeight</c> 對照。
    /// </summary>
    private float measuredTableHeight;

    /// <summary>
    /// 4H-2 對照用（每幀重算）：名稱欄**實際**可用的換行寬（<c>GetContentRegionAvail().X</c>）與
    /// <see cref="WindowLayout.NameTextWrapWidth"/> 預測值之間的最大差。正常應該是 0.0x 等級的浮點誤差。
    /// </summary>
    private float wrapWidthMaxError;

    /// <summary>4H-2 對照用（每幀重算）：最後一個名稱欄實測到的換行寬，只給診斷 log 看。</summary>
    private float measuredWrapWidth;

    /// <summary>訂閱時記住用的介面，Dispose 時靠它退訂。</summary>
    private IDalamudPluginInterface? host;

    /// <summary>是否已經訂閱過 Draw，避免重複訂閱。</summary>
    private bool subscribed;

    /// <summary>視窗目前要不要繪製。只存在記憶體，登出與卸載都不會留下；按視窗的 X 也會把它關掉。</summary>
    public bool Visible { get; private set; }

    /// <param name="tracked">要顯示的追蹤清單（這個類別對它只讀不寫）。</param>
    /// <param name="onCancelRequested">按下某一列「取消」按鈕時要呼叫的回呼，參數是該列的 BaseItemId。
    /// 由 Plugin.cs 提供，刪除在那邊執行；本類別不會自己動清單。</param>
    /// <param name="icons">名稱欄的圖示來源（4F-2），由 Plugin.cs 建好傳進來
    /// （圖示服務本身依 4F-1 裁決 #3 用 <c>[PluginService]</c> 注入在 Plugin.cs，再由此處注入本類別）。</param>
    /// <param name="log">用來寫那一行尺寸診斷（<see cref="WriteSizeDiagnostic"/>），不影響繪製。</param>
    internal TrackerWindow(TrackedItemRepository tracked, Action<uint> onCancelRequested, ItemIconSource icons,
        IPluginLog log)
    {
        this.tracked = tracked;
        this.onCancelRequested = onCancelRequested;
        this.icons = icons;
        this.log = log;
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

    /// <summary>切換顯示與隱藏（<c>/itracker ui</c> 用）。不重掃、也不動追蹤資料。</summary>
    public void Toggle()
        => Visible = !Visible;

    /// <summary>
    /// 只把視窗開啟、不切換（4D-1：追蹤成功時用）。已經開著就什麼都不做，
    /// 所以再次追蹤不會讓視窗閃一下關掉。關閉仍然只有標題列的 X 與 <c>/itracker ui</c> 兩條路。
    /// </summary>
    public void Show()
        => Visible = true;

    /// <summary>退訂 Draw，免得插件卸載後回呼還留在 UiBuilder 上。</summary>
    public void Dispose()
    {
        if (!subscribed || host is null)
            return;

        host.UiBuilder.Draw -= OnDraw;
        subscribed = false;
        host = null;
    }

    /// <summary>
    /// 每一幀由 Dalamud 的繪製事件派發。不可見時直接返回；
    /// <c>Begin</c> 回傳 false（例如視窗被折疊）時依然要呼叫 <c>End</c>，否則 ImGui 的呼叫棧會不平衡。
    /// 傳 <c>ref open</c> 是為了讓標題列出現 X 按鈕（上游 imgui.cpp：<c>has_close_button = (p_open != NULL)</c>）。
    /// 按下 X 只把 <see cref="Visible"/> 關掉，不碰追蹤資料，<c>/itracker ui</c> 依然可以再打開。
    /// <para>
    /// 4G-2：<see cref="Visible"/> 為 true 的那一幀，尺寸依追蹤數量與內容重算（<see cref="MeasureWindowLayout"/>），
    /// 而且只在目標尺寸改變時才送 <c>SetNextWindowSize</c>（<see cref="ApplyWindowSize"/>）。
    /// 4H-2：送的內容不再是「固定寬＋算出来的高」，而是「算出來的寬＋算出來的高」，
    /// 必要時另外送一次 <c>SetNextWindowPos</c> 把視窗往左推（<see cref="ApplyWindowPosIfNeeded"/>，裁決 3）。
    /// 視窗同時帶 <c>ImGuiWindowFlags.NoResize</c>＝使用者不能拉寬也無法拉高，
    /// 所以「尺寸剛好包住表格」這個結論不會被手動拖曳破壞。
    /// </para>
    /// </summary>
    private void OnDraw()
    {
        if (!Visible)
            return;

        // 4G-2：倉庫快照每幀只取一次，同時供給「算高度」與「畫表格」兩邊（原本的 Snapshot() 呼叫在
        // DrawTableAndCollectCancellations 裡面，現在搬到這裡，呼叫次數沒變、仍是每幀一次）。
        // 這樣高度與列數一定來自同一個瞬間的清單，不會出現「高度按 N 筆算、表格畫 N±1 筆」。
        // ⚠ 取消鈕的刪除照舊延到 End() 之後才交出去（見本方法尾端）→ 刪掉一筆是「下一幀」才反映，
        //   而那一幀的快照與表格仍然一致，不會錯開一幀。
        var snapshot = tracked.Snapshot();

        // 4G-2：先算目標尺寸再 Begin。順序不能換：NextWindowData 是被「同一次的 Begin」吃掉的
        //（imgui.cpp:6125-6129 讀 g.NextWindowData 再 SetWindowSize），Begin 之後才呼叫就套不到這個視窗。
        // 4H-2：同一份度量同時決定寬與高 —— 名稱要不要換行、每列多高都取決於寬度，
        // 所以兩件事必須在同一次度量裡算完，不能分成「算寬」與「算高」兩段。
        var layout = MeasureWindowLayout(snapshot);
        ApplyWindowSize(layout);
        ApplyWindowPosIfNeeded(layout);

        // 4F-2 第三輪（裁決＝第 1～3 點）＋4G-0（摺態標題色）：標題三態、表格標題、邊框、按鈕三態都蓋成中性灰，共十二個色。
        // 全部 Push 都必須在 Begin 之前，才套到「這一次 Begin 的視窗」；對應的 Pop 放在 End 之後。
        // ⚠ Begin 回傳 false（視窗被折疊）那條路徑也要 End ＋ PopStyleColor(同一個數量)，
        //   否則樣式堆疊每幀淨增加 11 層：ImGui 會報 stack under/overflow，還會污染其他插件的視窗。
        // 數量一律取自 WindowStyleColors.Length，不寫死數字 → 加減顏色不可能失配對。
        foreach (var (col, color) in WindowStyleColors)
            ImGui.PushStyleColor(col, color);

        // Begin 的 ref 參數需要可取址的變數，屬性的 getter 不能直接用 → 先複製出來，呼叫完再寫回。
        var open = Visible;

        // 4G-2：加 NoResize（使用者裁決核准）。依據 imgui 1.88 原始碼：
        // ・imgui.cpp:5625 UpdateWindowManualResize() 一開頭就因 NoResize 直接 return
        //   → 四邊拖曳、右下角 grip、double-click grip 觸發 auto-fit 全部不會發生（手動調寬／調高都禁掉）。
        // ・imgui.cpp:5852 「Render resize grips」外面那層 if 是 !(flags & NoResize) → grip 也不會被畫出來。
        // ・折疊與 X 不受影響：has_collapse_button（imgui.cpp:5878）只看 NoCollapse 與
        //   style.WindowMenuButtonPosition，has_close_button 只看 p_open，兩者都跟 NoResize 無關。
        // ・這旗標不會擋掉程式端的 SetNextWindowSize：API 設尺寸的路徑（imgui.cpp:6125-6129、7178-7198）
        //   完全沒看 NoResize，而且 6269 那一行確保「這一幀由 API 給過高度」之後 auto-fit 不會覆蓋它。
        // 其他旗標（NoMove／NoCollapse／AlwaysAutoResize…）本輪沒有裁決，一律不加。
        if (!ImGui.Begin(WindowTitle, ref open, ImGuiWindowFlags.NoResize))
        {
            // 被折疊時 Begin 回傳 false，但標題列上的 X 仍可能被按 → 這條路也要看 open。
            // WindowStyleColors 那麼多個色已經進堆疊了，所以這條路同樣要 Pop 同一個數量，不能只 Pop 一次。
            ImGui.End();
            ImGui.PopStyleColor(WindowStyleColors.Length);

            if (!open)
                Visible = false;

            return;
        }

        // 4G-2 自我檢查：度量是在 Begin **之前**做的，而 GetFontSize() 讀的是 g.FontSize，
        // 它只在 SetCurrentWindow()（imgui.cpp:3342-3348）與 SetCurrentFont()（6869-6876）時更新
        // → Begin 之前讀到的是「上一個被設為 current 的視窗」的字級。本插件不 PushFont、
        // 也不 SetWindowFontScale，兩邊理應相同（4G-1【遊戲實測】FontSizes=16.00 就是這個值）。
        // 真的不同（别的插件改了視窗字級，或 DPI／字型在這一幀变了）就把已套用尺寸與安全網歸零，
        // 下一幀一定重算並重設尺寸；正常情況這個判斷永遠不成立，不會造成每幀設尺寸。
        if (Math.Abs(ImGui.GetFontSize() - layout.FontSize) > SizeEpsilon)
        {
            this.appliedWindowSize = Vector2.Zero;
            this.heightSafety = 0f;
        }

        var pendingCancellations = DrawTableAndCollectCancellations(snapshot, layout);

        // 4H-2：Begin 成功之後才量得到的兩個實際值，都留給**下一幀**用（这一幀的目標尺寸已經送出去了）：
        // ① 視窗位置 → 下一幀的 X 回推判斷（裁決 3：只在寬度變寬且右界超出工作區時才動 X）；
        // ② 表格實際高度 → 與預測對照，必要時把差額加到下一幀的總高（見 heightSafety）。
        this.lastWindowPos = ImGui.GetWindowPos();
        this.lastWindowPosKnown = true;
        UpdateHeightSafety(layout);

        // 4G-2 診斷：只在「這一幀真的改過尺寸」或「安全網有變化」印一行組成分解（都沒變就不印，不會每幀洗 log）。
        // 4H-2 移到畫完表格之後，才同時量得到 GetWindowSize()／GetWindowPos()／表格實際高／換行寬誤差。
        if (this.sizeLogPending || this.safetyLogPending)
        {
            this.sizeLogPending = false;
            this.safetyLogPending = false;
            WriteSizeDiagnostic(layout);
        }

        ImGui.End();

        // 與上面那一組 PushStyleColor 配對：一律用 PopStyleColor(WindowStyleColors.Length) 一次吐乾淨，
        // 不要寫成多次 PopStyleColor()（容易在後續修改時漏掉一個），也不要寫死數字（加減顏色會失配對）。
        ImGui.PopStyleColor(WindowStyleColors.Length);

        // 刪除請求一律延到 ImGui.EndTable()／ImGui.End() 之後才交出去：
        // 表格疊代中途動清單會讓「已畫出的列」與實際清單不一致（同 4C-2 把 Close() 放 End() 之後那一族做法）。
        foreach (var baseItemId in pendingCancellations)
            onCancelRequested(baseItemId);

        if (!open)
            Visible = false;
    }

    /// <summary>
    /// 4G-2：一次布局度量的結果。各組成都留著，是為了診斷 log 能把「這個尺寸是怎麼湊出來的」拆開印，
    /// 萬一某個環境（DPI／字型／style 不同）尺寸不對，從數字就能看出是哪一項的假設錯了。
    /// 4H-2 起這份度量同時決定寬度、逐列高度與換行寬 —— 三者互相依賴，必須一次算完。
    /// </summary>
    /// <param name="FontSize">度量時讀到的字級（<c>ImGui.GetFontSize()</c>）。標題列高與列高都從它來。</param>
    /// <param name="CellPaddingX"><c>style.CellPadding.X</c>。表格欄與欄之間的間距由它算（<c>CellPadding.X * 2 * (欄數 - 1)</c>）。</param>
    /// <param name="CellPaddingY"><c>style.CellPadding.Y</c>＝表格儲存格的上下內距。</param>
    /// <param name="ItemSpacingX"><c>style.ItemSpacing.X</c>＝<c>SameLine()</c> 在圖示與名稱之間加的距離（換行寬要扣它）。</param>
    /// <param name="ItemSpacingY"><c>style.ItemSpacing.Y</c>＝元件之間的間距（只有 0 件的提示要用到）。</param>
    /// <param name="WindowPaddingX"><c>style.WindowPadding.X</c>＝視窗內容與視窗左右邊緣的內距。</param>
    /// <param name="WindowPaddingY"><c>style.WindowPadding.Y</c>＝視窗內容與視窗上下邊緣的內距。</param>
    /// <param name="IconEdge">名稱欄那顆 Dummy 的邊長（＝圖示邊長，向 <see cref="ItemIconSource.Measure"/> 要）。
    /// 名稱文字的起點在它後面，所以換行寬要扣它與 <paramref name="ItemSpacingX"/>。</param>
    /// <param name="TitleBarHeight">標題列高。</param>
    /// <param name="HeaderHeight">表頭列高。</param>
    /// <param name="SingleRowHeight">名稱只有一行時的列高（4G-2【遊戲實測】的 28.00 就是這個值，4H-2 不能把它改掉）。</param>
    /// <param name="TallestRowHeight">這一幀最高的那一列（名稱被換行的列）；沒有換行時等於 <paramref name="SingleRowHeight"/>。</param>
    /// <param name="RowsHeight">所有資料列的實際高度相加（不是「筆數 × 固定列高」）。</param>
    /// <param name="WrappedRowCount">有幾列的名稱被換行（診斷用；0＝每個名稱都放得下）。</param>
    /// <param name="BelowHeaderHeight">表頭之下要留的高度（0 件時是「一列額度」與提示取較大者）。</param>
    /// <param name="ContentHeight">表頭＋列＝表格內容要佔的高度。</param>
    /// <param name="TotalHeight">要送給 <c>SetNextWindowSize</c> 的視窗總高（已含 <see cref="heightSafety"/>）。</param>
    /// <param name="TotalWidth">要送給 <c>SetNextWindowSize</c> 的視窗總寬（已被螢幕工作區上限夾過）。</param>
    /// <param name="TableWidth">表格能拿到的寬（＝<paramref name="TotalWidth"/> − <c>WindowPadding.X*2</c>）。</param>
    /// <param name="NameCellWidth">名稱欄 <c>WidthGiven</c> 的預測值（stretch 欄由剩餘寬度算出來）。</param>
    /// <param name="NameTextWrapWidth">名稱文字的換行寬＝<paramref name="NameCellWidth"/> − 圖示邊長 − 同列間距。
    /// ⚠ 這個值必須與繪製時 <c>GetContentRegionAvail().X</c> 量到的實際值一致，否則「測量的換行」與
    /// 「實際的換行」會差一列，名稱就會截尾或多換一行。</param>
    /// <param name="MaxNameTextWidth">最長名稱**不換行**時的實際文字寬（決定視窗要多寬）。</param>
    /// <param name="ViewportMaxWidth">寬度上限（主螢幕工作區寬 − <see cref="ViewportWidthMargin"/>）。</param>
    /// <param name="HeightSafety">加進 <paramref name="TotalHeight"/> 的安全增量（上一幀實測比預測高才會非 0）。</param>
    /// <param name="DisplayRowCount">算高度時當作幾列來算（0 件也算 1 列）。</param>
    /// <param name="ColumnWidths">五欄的寬度，順序同 <see cref="TableColumns"/>，直接送給 <c>TableSetupColumn</c>。
    /// ⚠ 索引 <see cref="NameColumnIndex"/> 那欄是 WidthStretch，**不會**把這個值送進去（第三參數是權重），
    /// 那位置放的是 <paramref name="NameCellWidth"/> 的預測值，只給診斷 log 對照用。</param>
    private readonly record struct WindowLayout(
        float FontSize, float CellPaddingX, float CellPaddingY, float ItemSpacingX, float ItemSpacingY,
        float WindowPaddingX, float WindowPaddingY, float IconEdge,
        float TitleBarHeight, float HeaderHeight, float SingleRowHeight, float TallestRowHeight,
        float RowsHeight, int WrappedRowCount, float BelowHeaderHeight, float ContentHeight,
        float TotalHeight, float TotalWidth, float TableWidth, float NameCellWidth,
        float NameTextWrapWidth, float MaxNameTextWidth, float ViewportMaxWidth,
        float HeightSafety, int DisplayRowCount, float[] ColumnWidths);

    /// <summary>
    /// 4G-2 建立、4H-2 擴成「寬度＋逐列高度」一起量：用 ImGui 自己的 style／字型度量算出
    /// 「剛好包住表格」的視窗尺寸。每個數字都是 API 量出來的，**沒有寫死像素**
    /// （28px、140px 這些只是本機目前環境下的計算結果，DPI、字型、style 或名稱長度改變時它們跟著變）。
    /// <para>
    /// 【讀碼】imgui 1.88（temp\scratch\imgui*-1.88.*，取自與本機 <c>imguiVer=1.88</c> 同版的 tag）。
    /// **高度**四條依據：
    /// </para>
    /// <list type="number">
    /// <item>視窗總高＝內容高＋<c>WindowPadding*2</c>＋(0, TitleBarHeight＋MenuBarHeight)：
    /// <c>CalcWindowAutoFitSize()</c> imgui.cpp:5483-5489；同一處 5452-5458 還會把最終尺寸抬到
    /// <c>style.WindowMinSize</c> 之上，所以這裡也自己抬一次，髒檢查比的才是實際會生效的值。
    /// 內容起點 <c>DC.CursorStartPos.Y = Pos.Y + WindowPadding.Y + decoration_up_height</c>（imgui.cpp:6547）。</item>
    /// <item>標題列高＝<c>CalcFontSize() + style.FramePadding.Y*2</c>：<c>TitleBarHeight()</c>
    /// imgui_internal.h:2152（**不是** WindowPadding）。本視窗沒 MenuBar → <c>MenuBarHeight()</c>＝0（同檔 2154）。
    /// API 13 的 Dalamud.Bindings.ImGui 沒有 <c>GetTitleBarHeight()</c>（【反射】查過），所以自己算。</item>
    /// <item>資料列高（4H-2 改版）＝<c>CellPadding.Y*2 + max(GetFrameHeight(), 名稱文字總高 + FramePadding.Y)</c>：
    /// <c>TableBeginCell()</c> 把格頂放在 <c>RowPosY1 + CellPaddingY</c>（imgui_tables.cpp:1958），
    /// <c>TableEndCell()</c> 把格底算成 <c>CursorMaxPos.Y + CellPaddingY</c>（2016），列與列之間不加
    /// <c>ItemSpacing.Y</c>（<c>TableNextRow()</c> 1699-1700 只先預留 <c>CellPaddingY*2</c>，
    /// <c>TableBeginRow()</c> 1724 把下一列的頂設成上一列的底）。兩項來源：
    ///   ・「取消」按鈕：<c>ButtonEx</c> 的 <c>size=(0,0)</c> 取 <c>label 高 + FramePadding.Y*2</c>
    ///     ＝<c>GetFrameHeight()</c>（imgui_widgets.cpp:688、imgui.cpp:8582-8585），而且它呼叫
    ///     <c>ItemSize(size, style.FramePadding.y)</c>（widgets.cpp:691）→ <c>PrevLineTextBaseOffset</c>
    ///     ＝<c>FramePadding.Y</c>，经 <c>TableEndCell()</c> 2021 收進 <c>RowTextBaseline</c>，
    ///     再由 <c>TableBeginCell()</c> 1961 傳給後面的儲存格 → 名稱與數字的文字起點都比格頂低
    ///     <c>FramePadding.Y</c>（4G-1【遊戲實測】那 4px 就是這裡來的）。
    ///   ・名稱：<c>TextEx</c> 用 <c>CalcTextSize(..., wrap_width)</c> 的**多行**尺寸呼叫
    ///     <c>ItemSize(text_size, 0.0f)</c>（imgui_widgets.cpp:174-177），<c>ItemSize()</c> 8285 那一行的
    ///     <c>line_height = max(CurrLineSize.Y, 文字總高 + CurrLineTextBaseOffset)</c> → 名稱撑高列時
    ///     貢獻的是「文字總高＋<c>FramePadding.Y</c>」。
    /// 名稱只有一行時 <c>字級 + FramePadding.Y = 20 &lt; GetFrameHeight() = 24</c>，所以列高仍是
    /// <c>GetFrameHeight() + CellPadding.Y*2 = 28.00</c>（4G-2【遊戲實測】逐筆 +28.00 不會被破壞）。
    /// 數量那三欄是單行 <c>Text</c>，貢獻 <c>16 + 4 = 20 &lt; 24</c>，也不會撑高。</item>
    /// <item>表頭列高＝<c>max(GetTextLineHeight(), 各欄欄名的 CalcTextSize().Y) + CellPadding.Y*2</c>：
    /// 照抄 <c>TableGetHeaderRowHeight()</c>（imgui_tables.cpp:2806-2821），它正是 <c>TableHeadersRow()</c>
    /// 傳給 <c>TableNextRow()</c> 的 <c>row_min_height</c>（2843）。欄名取自 <see cref="TableColumns"/>，
    /// 與 <c>TableSetupColumn</c> 同一份來源。</item>
    /// </list>
    /// <para>
    /// **寬度**的依據（4H-2 新增；前提是 <c>BeginTable</c> 只帶 <see cref="ImGuiTableFlags.RowBg"/>）：
    /// </para>
    /// <list type="number">
    /// <item>表格可用寬 <c>W = Size.X - WindowPadding.X*2</c>：<c>BeginTable()</c> 的
    /// <c>outer_width = ImMax(GetContentRegionAvail().X, 1)</c>（imgui_tables.cpp:324-326），
    /// 非 scroll 的表 <c>WorkRect = OuterRect</c>（403）；<c>GetContentRegionAvail()</c> 在表格之外
    /// 量的是視窗 <c>ContentRegionRect.Max</c>（imgui.cpp:8608-8622）＝寬度減左右內距。</item>
    /// <item>欄間距總和 <c>= CellPadding.X * 2 * (欄數 - 1)</c>：flags 沒給 Borders/PadOuter 時
    /// <c>CellSpacingX1 = CellSpacingX2 = style.CellPadding.X</c>、<c>CellPaddingX = 0</c>、
    /// <c>OuterPaddingX = 0</c>（429-441），<c>width_spacings</c> 就是 895 那一式。
    /// ⚠ 這三個值取決於 <c>BeginTable</c> 的 flags，**改 flags 就要重算這一項**。</item>
    /// <item>四個固定欄：<c>WidthAuto = InitStretchWeightOrWidth</c>（804-805，需要 <c>NoResize</c>）
    /// → <c>WidthRequest</c>（855-856，每幀）→ <c>WidthGiven = Floor(max(WidthRequest, MinColumnWidth))</c>（920）。
    /// <c>MinColumnWidth = max(1, style.FramePadding.X)</c>（727，_bindings_ 沒有 <c>style.ColumnMinWidth</c>）。
    /// ⚠ 920 那個 <c>IM_FLOOR</c> 代表**實際生效的欄寬一定是整數**，度量時也要照樣取整，
    /// 否則 <c>Σ固定欄寬</c> 會比 ImGui 用的值大（每欄最多 1px），名稱欄就被擠窄。
    /// <c>TableGetMaxColumnWidth()</c> 的縮限（2058-2062）對本表不會生效：名稱欄的名義上限是
    /// <c>W - 欄名寬 - 24</c>，比預測值大 <c>NQ寬 + HQ寬 + 合計寬 - 3*MinColumnWidth</c>（恒正）。</item>
    /// <item>名稱欄（唯一的 <c>WidthStretch</c>、權重 1、SizingStretchSame）：
    /// <c>WidthRequest = Floor(max(W - 欄間距 - Σ固定欄寬, MinColumnWidth) + 0.01f)</c>（897、910），
    /// Part 5 的餘額再分配（924-936）也不會觸發：<c>W</c> 與固定欄寬都是整數時 remainer ＝ <c>+0.01</c> 那點零頭。
    /// 儲存格可用寬 <c>WorkMaxX - WorkMinX = WidthGiven</c>（996、1003-1004），格內游標起點＝<c>WorkMinX</c>（1953-1957）。</item>
    /// <item>名稱文字的換行寬 <c>= WidthGiven - 圖示邊長 - ItemSpacing.X</c>：
    /// <c>PushTextWrapPos(0f)</c> 讓 <c>CalcWrapWidthForPos()</c> 取 <c>window->WorkRect.Max.X</c>
    /// （imgui.cpp:3634-3641），而表格儲存格把那個值設成 <c>column->WorkMaxX</c>（tables:1966），
    /// 最後 <c>ImMax(wrap_x - pos.x, 1)</c>（3648）；<c>pos.x</c> 由 Dummy 寬＋<c>SameLine()</c> 的
    /// <c>ItemSpacing.X</c> 決定（imgui.cpp:8289、8400）。
    /// 繪製前用 <c>GetContentRegionAvail().X</c> 可以把同一個值**實測**出來（表格存在時它取
    /// <c>window->WorkRect.Max.X</c>，imgui.cpp:8613-8614）→ <see cref="WindowLayout.NameTextWrapWidth"/>
    /// 與它必須一致，否则「用來算列高的換行」與「實際換行」會差一行。</item>
    /// <item>【4H-2r2，遊戲實測修正】 ImGui 把寬度**無條件往下取整**兩處：
    /// <c>SetWindowSize()</c> 的 <c>SizeFull.x = IM_FLOOR(size.x)</c>（imgui.cpp:7194、7198，高也是）
    /// 與 <c>column-&gt;WidthGiven = ImFloor(...)</c>（tables:920）。
    /// 4H-2 首版送 355.60／381.60／425.60 → 實得 355.00／381.00／425.00，
    /// 名稱換行寬因而少 0.60px（實測 <c>nameMax=90.00</c> 卻只有 <c>wrap=89.40</c>），
    /// 而换行的判斷是 <c>line_width + word_width &gt; wrap_width</c>（imgui_draw.cpp:3418，
    /// **等於時不換行**）→ 差不到 1px 就會把最後一個字推下去，這就是「剛好多換一個字」的根因。
    /// 做法：固定欄寬先照 920 取整、<c>tableWidth</c> 取整後才換成 <c>totalWidth</c>（=整數＋padding*2＝整數，
    /// 送出去不會被吃掉），名稱欄則**反推** needed 並 <c>Ceiling</c>，另外留 0.01f 只為讓
    /// 「剛好放得下」那一格通過 3418 的嚴格大於判斷（不會多擠出一個字的寬度）。</item>
    /// </list>
    /// <para>
    /// ⚠ 這裡讀到的字級是 Begin **之前** g.FontSize（＝上一個被 current 的視窗的字級），
    /// 與本視窗 Begin 之後的值不同時，由 <see cref="OnDraw"/> 裡那條自我檢查負責下一幀重算。
    /// </para>
    /// </summary>
    /// <param name="snapshot">這一幀的追蹤快照（與畫表格用的是同一份，所以筆數與名稱文字必然一致）。</param>
    private WindowLayout MeasureWindowLayout(List<TrackedItem> snapshot)
    {
        var style = ImGui.GetStyle();
        var fontSize = ImGui.GetFontSize();
        var cellPaddingX = style.CellPadding.X;
        var cellPaddingY = style.CellPadding.Y;
        var itemSpacingX = style.ItemSpacing.X;
        var itemSpacingY = style.ItemSpacing.Y;
        var windowPaddingX = style.WindowPadding.X;
        var windowPaddingY = style.WindowPadding.Y;
        var frameHeight = ImGui.GetFrameHeight();
        // 圖示邊長＝IconSizeScale × 目前字級。Measure() 內部读的 GetFontSize() 與上面那個 fontSize
        // 是同一次（都在 Begin 之前），所以兩邊的字級基準一致，不會出現「欄寬用 A 字級、圖示用 B 字級」。
        var iconEdge = ItemIconSource.Measure().Edge;
        var minColumnWidth = Math.Max(1f, style.FramePadding.X);

        // ① 標題列（imgui_internal.h:2152）
        var titleBarHeight = fontSize + style.FramePadding.Y * 2.0f;

        // ④ 表頭列（TableGetHeaderRowHeight()）
        var headerHeight = ImGui.GetTextLineHeight();
        foreach (var column in TableColumns)
            headerHeight = Math.Max(headerHeight, ImGui.CalcTextSize(column.Label, true, 0f).Y);
        headerHeight += cellPaddingY * 2.0f;

        // ⑤ 四個固定欄：max(下限, 欄名寬, 該欄最大內容寬)。操作欄的內容是一顆按鈕，
        // 按鈕寬＝label 寬 + FramePadding.X*2（imgui_widgets.cpp:688），label 顯示部分只有「取消」
        // （##之後不参与度量）。hideTextAfterDoubleHash 一律給 false：名稱與數量都是 ImGui.Text，
        // 而 TextEx 自己度量時也用 false（imgui_widgets.cpp:174），兩邊必須同一套才算得出同樣的字模寬。
        var actionWidth = ImGui.CalcTextSize(CancelButtonText, false, 0f).X + style.FramePadding.X * 2.0f;
        actionWidth = Math.Max(actionWidth, ImGui.CalcTextSize(TableColumns[ActionColumnIndex].Label, true, 0f).X);
        var nqWidth = Math.Max(NqColumnMinWidth, ImGui.CalcTextSize(TableColumns[NqColumnIndex].Label, true, 0f).X);
        var hqWidth = Math.Max(HqColumnMinWidth, ImGui.CalcTextSize(TableColumns[HqColumnIndex].Label, true, 0f).X);
        var totalColumnWidth = Math.Max(TotalColumnMinWidth,
            ImGui.CalcTextSize(TableColumns[TotalColumnIndex].Label, true, 0f).X);

        // 名稱欄：**不換行**時最長名稱的文字寬（決定視窗要多寬），同時順手把數量欄的最大數字寬度量掉。
        var maxNameTextWidth = 0f;
        foreach (var item in snapshot)
        {
            maxNameTextWidth = Math.Max(maxNameTextWidth, ImGui.CalcTextSize(item.Name, false, 0f).X);

            var quantity = this.tracked.GetQuantity(item.BaseItemId);
            nqWidth = Math.Max(nqWidth, ImGui.CalcTextSize(quantity.Nq.ToString(), false, 0f).X);
            hqWidth = Math.Max(hqWidth, ImGui.CalcTextSize(quantity.Hq.ToString(), false, 0f).X);
            totalColumnWidth = Math.Max(totalColumnWidth, ImGui.CalcTextSize(quantity.Total.ToString(), false, 0f).X);
        }

        // ② 欄間距總和（依 <see cref="ImGuiTableFlags.RowBg"/> 推導，見方法開頭的依據 2）
        var spacingWidth = cellPaddingX * 2.0f * (TableColumns.Length - 1);

        // 名稱欄之外，名稱**文字**起點前还要留「圖示邊長＋SameLine 間距」；
        // 名稱文字寬的下限＝4 個字級（裁決 4），所以視窗的最小寬度也把這段算進去。
        var namePrefixWidth = iconEdge + itemSpacingX;
        var nameMinTextWidth = NameMinTextWidthInFontSizes * fontSize;

        // ⑤b 把四個固定欄換成「ImGui 實際會用的寬度」：imgui_tables.cpp:920 是最後一道關卡，
        // <c>WidthGiven = IM_FLOOR(max(WidthRequest, MinColumnWidth))</c> → 實際欄寬恒為整數。
        // 上面量出來的值多半帶小數，不取整的話 <c>Σ固定欄寬</c> 會比 ImGui 用的值大（每欄最多 1px），
        // 名稱欄就被擠窄，這是「剛好多換一個字」的一半成因（另一半見下面 ⑥b）。
        var actionGivenWidth = (float)Math.Floor(Math.Max(actionWidth, minColumnWidth));
        var nqGivenWidth = (float)Math.Floor(Math.Max(nqWidth, minColumnWidth));
        var hqGivenWidth = (float)Math.Floor(Math.Max(hqWidth, minColumnWidth));
        var totalGivenWidth = (float)Math.Floor(Math.Max(totalColumnWidth, minColumnWidth));
        var fixedColumnsWidth = actionGivenWidth + nqGivenWidth + hqGivenWidth + totalGivenWidth;

        // ⑥ 寬度上限：主螢幕工作區寬 − ViewportWidthMargin（裁決 2）。
        // 先取整再減掉內距：imgui.cpp:7194 會把視窗寬 IM_FLOOR，預先取整可以保證
        // 「上限」不會因為取整而比 WorkSize.X − margin 還寬。
        var viewport = ImGui.GetMainViewport();
        var viewportMaxWidth = Math.Max(1f, viewport.WorkSize.X - ViewportWidthMargin);
        var tableWidthMax = Math.Max(1f, (float)Math.Floor(viewportMaxWidth) - windowPaddingX * 2.0f);

        // ⑥b 名稱欄「不放下的最小寬度」：WidthGiven 恒為整數（tables:920、910），
        // 所以要讓「最長名稱不用換行」成立，名稱欄至少得給到 Ceiling(圖示＋間距＋名稱寬)。
        // 那 0.01f 不是多留一個字：換行判斷是 <c>line_width + word_width &gt; wrap_width</c>
        //（imgui_draw.cpp:3418），寬度剛好相等時不換行，但兩邊是不同管道加出來的浮點數，
        // 留 0.01 才不會因為 0.0000x 的誤差多換一行。
        var nameCellNeeded = (float)Math.Ceiling(namePrefixWidth + maxNameTextWidth + 0.01f);
        var nameCellMin = (float)Math.Ceiling(namePrefixWidth + nameMinTextWidth + 0.01f);

        // 名稱放得下所需寬 → 夹到 [最低寬, 工作區上限]。tableWidth 一律取整數，
        // 這樣 totalWidth = tableWidth + WindowPadding.X*2 也是整數，送給 SetNextWindowSize
        // 不會被 imgui.cpp:7194 的 IM_FLOOR 吃掉小數（4H-2 首版就是被吃掉 0.60px）。
        var tableWidthMin = spacingWidth + fixedColumnsWidth + nameCellMin;
        var tableWidthNeeded = spacingWidth + fixedColumnsWidth + nameCellNeeded;
        var tableWidth = Math.Max(tableWidthMin, tableWidthNeeded);
        tableWidth = Math.Min(tableWidth, tableWidthMax);

        // 工作區上限比「五欄都還有有效寬度」還小時（理論上不會發生：本機算法約 270px），
        // 以「欄寬有效」優先，讓 <see cref="ApplyWindowPosIfNeeded"/> 把視窗整個推回工作區內，
        // 也不要給出 0 或負的欄寬。最後一道是把視窗最小寬換成表格寬，取代 4H-2 首版在
        // totalWidth 那邊抬 WindowMinSize 的寫法（抬了會被 IM_FLOOR 吃，log 还会出现兩套數字）。
        tableWidth = Math.Max(tableWidth, spacingWidth + fixedColumnsWidth + minColumnWidth);
        tableWidth = Math.Max(tableWidth, (float)Math.Floor(style.WindowMinSize.X - windowPaddingX * 2.0f));

        // ⑦ 名稱欄的最後寬度：tableWidth 已是整數、固定欄寬也已取整，所以這一式與
        // imgui_tables.cpp:897＋910 逐字對應（含那個 +0.01f 與 Floor）；Part 5（924-936）的
        // 餘額再分配這時候 remainer＝0.01，不會觸發。
        var nameCellWidth = (float)Math.Floor(
            Math.Max(tableWidth - spacingWidth - fixedColumnsWidth, minColumnWidth) + 0.01f);
        var nameTextWrapWidth = Math.Max(1f, nameCellWidth - namePrefixWidth);

        // ⑧ 逐列高度：名稱在 nameTextWrapWidth 下會換成幾行，就撐到多高（依據 3）。
        // 名稱只有一行時这一式回 <c>GetFrameHeight() + CellPadding.Y*2</c>＝4G-2 實測的 28.00。
        var singleRowHeight = frameHeight + cellPaddingY * 2.0f;
        var rowTextBaseline = style.FramePadding.Y;
        var rowsHeight = 0f;
        var tallestRowHeight = singleRowHeight;
        var wrappedRowCount = 0;
        foreach (var item in snapshot)
        {
            var nameTextHeight = ImGui.CalcTextSize(item.Name, false, nameTextWrapWidth).Y;
            var rowHeight = cellPaddingY * 2.0f + Math.Max(frameHeight, nameTextHeight + rowTextBaseline);
            rowsHeight += rowHeight;
            tallestRowHeight = Math.Max(tallestRowHeight, rowHeight);
            if (rowHeight > singleRowHeight + SizeEpsilon)
                wrappedRowCount++;
        }

        // 表頭之下要留多少。0 件時表格只畫表頭，下面的提示是表格**以外**的元件：
        // EndTable 之後 ImGui 把游標往下推了一個 ItemSpacing.Y 才畫它（imgui_tables.cpp:1355 的 ItemSize），
        // 所以比的是「一列的額度」與「ItemSpacing.Y＋提示實際高」；取較大者、不相加
        // → 提示比一列矮的時候（本機 5.00+16.00 < 28.00）0 件與 1 件同高，來回切換不會跳。
        var displayRowCount = Math.Max(1, snapshot.Count);
        var belowHeader = rowsHeight;
        if (snapshot.Count == 0)
        {
            var hintHeight = ImGui.CalcTextSize(EmptyListHint, false, 0f).Y;
            belowHeader = Math.Max(singleRowHeight, itemSpacingY + hintHeight);
        }

        var contentHeight = headerHeight + belowHeader;

        // ① 總高（CalcWindowAutoFitSize）＋ WindowMinSize 下限（CalcWindowSizeAfterConstraint:5452-5458）
        var totalHeight = contentHeight + windowPaddingY * 2.0f + titleBarHeight + this.heightSafety;
        totalHeight = Math.Max(totalHeight, style.WindowMinSize.Y);
        // 4H-2r2：高度也 Ceiling。imgui.cpp:7198 同樣是 <c>SizeFull.y = IM_FLOOR(size.y)</c>，
        // 小數一定被丟掉；本模型算出來的值在 4G-2【遊戲實測】的環境下本來就是整數
        // （88.00／116.00…），Ceiling 對它完全無作用，只是預防別哪天冒出 x.60 被吃掉 0.6px。
        totalHeight = (float)Math.Ceiling(totalHeight);
        // 寬度那邊不需要再抬 WindowMinSize.X：上面 ⑥ 最後一行已經把 tableWidth 抬到
        // WindowMinSize.X − padding*2，所以 totalWidth 天然 ≥ WindowMinSize.X，
        // 這樣 log 裡的 tableW 一定等於 totalW − padding*2，不會出現兩套數字。
        var totalWidth = tableWidth + windowPaddingX * 2.0f;

        return new WindowLayout(fontSize, cellPaddingX, cellPaddingY, itemSpacingX, itemSpacingY,
            windowPaddingX, windowPaddingY, iconEdge,
            titleBarHeight, headerHeight, singleRowHeight, tallestRowHeight,
            rowsHeight, wrappedRowCount, belowHeader, contentHeight,
            totalHeight, totalWidth, tableWidth, nameCellWidth, nameTextWrapWidth,
            maxNameTextWidth, viewportMaxWidth, this.heightSafety, displayRowCount,
            // 索引＝欄序（名稱欄也在裡面，方便 log 逐欄對照）。這裡的四個固定欄是 **ImGui 取整後**
            // 會用的寬度（tables:920），不是 CalcTextSize 的原始值 → 傳給 TableSetupColumn 的
            // 就是這一組，兩邊不可能再差 1px。
            [actionGivenWidth, nameCellWidth, nqGivenWidth, hqGivenWidth, totalGivenWidth]);
    }

    /// <summary>
    /// 4G-2 建立、4H-2 改版：把目標**尺寸**（寬與高都是量出來的）送給 <c>SetNextWindowSize</c>，
    /// 但只在「與上次套用的差超過 <see cref="SizeEpsilon"/>」時才送（需求裁決：不得每幀無條件呼叫）。
    /// 比的是算出來的寬與高，不是筆數或名稱長度，所以 style／字型改變導致尺寸改變時一樣會更新。
    /// <para>
    /// 用 <c>ImGuiCond.Always</c> 而不是 FirstUseEver／Once：【讀碼】imgui.cpp:7178-7198 <c>SetWindowSize()</c>
    /// 在套過 Once／FirstUseEver／Appearing 之後會把這幾個 cond 旗標清掉（7185），同一個 session 內
    /// 第二次呼叫就不生效；Always 沒這個問題（7181 的條件恒成立）。
    /// 而且 imgui.cpp:6269 那邊是「這一幀有由 API 給過尺寸 → auto-fit 不覆蓋」，所以尺寸由我們說了算。
    /// </para>
    /// <para>
    /// 順手把 <see cref="widthIncreased"/> 记下來（這一幀的寬度比上一幀宽）：<see cref="ApplyWindowPosIfNeeded"/>
    /// 只在這個條件成立時才考慮回推 X，變窄一律不動位置（裁決 3）。
    /// </para>
    /// </summary>
    private void ApplyWindowSize(in WindowLayout layout)
    {
        if (Math.Abs(layout.TotalHeight - this.appliedWindowSize.Y) <= SizeEpsilon
            && Math.Abs(layout.TotalWidth - this.appliedWindowSize.X) <= SizeEpsilon)
        {
            this.widthIncreased = false;
            return;
        }

        this.widthIncreased = layout.TotalWidth > this.appliedWindowSize.X + SizeEpsilon;
        ImGui.SetNextWindowSize(new Vector2(layout.TotalWidth, layout.TotalHeight), ImGuiCond.Always);
        this.appliedWindowSize = new Vector2(layout.TotalWidth, layout.TotalHeight);
        this.sizeLogPending = true;
    }

    /// <summary>
    /// 4H-2 裁決 3：只有「這一幀寬度變寬、而且變寬之後右界會超出主螢幕工作區」才送一次
    /// <c>SetNextWindowPos</c> 把視窗往左推；Y 一律照上一幀的實際值不動，也不置中、不每幀強制定位。
    /// <para>
    /// 【讀碼】<c>SetNextWindowPos()</c>（imgui.cpp:7133-7155）寫的是 <c>g.NextWindowData.PosVal</c> 與
    /// <c>PosCond</c>，由**同一次的 Begin** 吃進去（6121-6123 那一區塊），所以呼叫位置必須在
    /// <c>Begin</c> 之前、與 <see cref="ApplyWindowSize"/> 同一幀；cond 用 <c>Always</c> 的理由與尺寸相同
    /// （<c>Once</c>／<c>FirstUseEver</c> 在 SetWindowPos 7140 那裏會被清掉，之後就不生效）。
    /// </para>
    /// <para>
    /// 位置來源是 <see cref="lastWindowPos"/>（上一幀 <c>Begin</c> 之後讀的實際值）：这一幀的尺寸已經送出去，
    /// 現在改寬度还没有反映到 <c>GetWindowPos()</c> 上，用上一幀的位置才不會拿「還沒生效的值」去判斷。
    /// 使用者自己拖動視窗之後，下一幀讀到的就是新位置，判斷會重新做，不會把視窗鎖死在某个 X。
    /// 只推 X（推到右界剛好貼工作區右邊，另外留 <see cref="ViewportWidthMargin"/> 的餘量在裁決 2 的
    /// 寬度上限裡已經扣掉了，這裡只處理「剛好超出」）；若視窗比整個工作區還寬（理論上不會），
    /// 左界停在 <c>WorkPos.X</c>，不要再把視窗推出螢幕。
    /// </para>
    /// </summary>
    private void ApplyWindowPosIfNeeded(in WindowLayout layout)
    {
        // 折疊時 Begin 回傳 false → 那一幀不會更新 lastWindowPos；第一幀也还没有值。兩種情況都不動位置。
        if (!this.widthIncreased || !this.lastWindowPosKnown)
            return;

        var viewport = ImGui.GetMainViewport();
        var workRight = viewport.WorkPos.X + viewport.WorkSize.X;
        var workLeft = viewport.WorkPos.X;
        var right = this.lastWindowPos.X + layout.TotalWidth;
        if (right <= workRight + SizeEpsilon)
            return;

        var newX = Math.Max(workLeft, this.lastWindowPos.X - (right - workRight));
        ImGui.SetNextWindowPos(new Vector2(newX, this.lastWindowPos.Y), ImGuiCond.Always);
    }

    /// <summary>
    /// 4H-2：把「表格實際畫了多高」與預測對照，必要時給下一幀一個安全增量（<see cref="heightSafety"/>）。
    /// 實際值由 <see cref="DrawTableAndCollectCancellations"/> 每幀量一次（<see cref="measuredTableHeight"/>）。
    /// <para>
    /// 量法：BeginTable 之前的 <c>GetCursorScreenPos().Y</c> 就是 <c>table->OuterRect.Min.Y</c>；
    /// EndTable 在 <c>inner_window == outer_window</c> 的路徑上呼叫
    /// <c>ItemSize(table->OuterRect.GetSize())</c>（imgui_tables.cpp:1355，游標先被還原到 OuterRect.Min，1341），
    /// 而 <c>ItemSize()</c> 8292 那一行把游標設成 <c>Floor(起點 + 高 + ItemSpacing.Y)</c>
    /// → 實際高＝（EndTable 之後的游標 Y）−（BeginTable 之前的游標 Y）− <c>ItemSpacing.Y</c>。
    /// 表格的實際高＝<c>RowPosY2 - OuterRect.Min.Y</c>（tables:1235-1240），正是
    /// 「表頭列高＋各列高相加」這一式，所以兩者應該逐位相同。
    /// </para>
    /// <para>
    /// 只增不減：預測比實際多一点点（<c>Floor</c> 取整）是正常現象，往下修會讓 4G-2【遊戲實測】
    /// 驗收過的 88.00／28.00 變成别的值。增量取整數像素（<c>Ceiling</c>），避免 0.0x 的浮點雜訊
    /// 每幀觸發一次尺寸重設與一行 log。
    /// </para>
    /// </summary>
    private void UpdateHeightSafety(in WindowLayout layout)
    {
        if (this.measuredTableHeight <= 0f)
            return;

        var predicted = layout.HeaderHeight + layout.RowsHeight;
        var shortfall = this.measuredTableHeight - predicted;
        var newSafety = shortfall > SafetyEpsilon ? (float)Math.Ceiling(shortfall) : 0f;
        if (Math.Abs(newSafety - layout.HeightSafety) <= SizeEpsilon)
            return;

        this.heightSafety = newSafety;
        this.safetyLogPending = true;
    }

    /// <summary>
    /// 4G-2 的尺寸診斷（**4G-3 收尾後本檔唯一留下的 log**，4H-2 起改成寬高一起印）：
    /// 印一行「目標尺寸是怎麼湊出來的」＋ Begin 之後實際的尺寸與位置。
    /// 只在改過尺寸或安全網有變化的那一幀印（<see cref="sizeLogPending"/>／<see cref="safetyLogPending"/>），
    /// 數量與尺寸都沒變就不印 → 不會每幀洗日誌。這個方法**只讀**，不 Push、不改尺寸。
    /// <para>
    /// 用途：① 看 padding／titleBar／header／row／欄寬在遊戲內實際是多少（本機推算 8.00／24.00／20.00／28.00）；
    /// ② <c>actual</c> 與 <c>target</c> 若不同，代表 ImGui 那邊還有我們沒算進去的下限（例如 WindowMinSize）；
    /// ③ <c>tablePred</c> 與 <c>tableReal</c> 對照**表格實際高**與預測高，不同就代表列高公式的假設錯了
    /// （这时 <c>safety</c> 會自己補上去，log 看得出差多少）；
    /// ④ <c>wrapErr</c> 是「名稱換行寬的預測」與儲存格內實測 <c>GetContentRegionAvail().X</c> 的最大差，
    /// 正常应是 0.00（不為 0 就是欄寬模型錯了，名稱會多換一行或少換一行）；
    /// ⑤ <c>cols</c> 是四個固定欄送進 <c>TableSetupColumn</c> 的寬度，對照畫面就能看出欄寬是否跟隨內容。
    /// </para>
    /// <para>
    /// 4G-3：移除 <c>DiagBuildTag</c> 後，log 前綴是固定的 <c>[ItemTracker][height]</c>；
    /// 4H-2 起前綴改成 <c>[ItemTracker][size]</c>（欄位名稱與順序仍盡量沿用 4G-2 那份，
    /// 讓 1～6 件＝88／116／144／172／200／228 那份 log 能直接逐欄對照）。
    /// </para>
    /// </summary>
    private void WriteSizeDiagnostic(in WindowLayout layout)
    {
        var size = ImGui.GetWindowSize();
        var pos = ImGui.GetWindowPos();
        var columns = layout.ColumnWidths;
        this.log.Warning(
            $"[ItemTracker][size] items={layout.DisplayRowCount} "
            + $"target=({layout.TotalWidth:F2},{layout.TotalHeight:F2}) actual=({size.X:F2},{size.Y:F2}) pos=({pos.X:F2},{pos.Y:F2}) "
            + $"| font={layout.FontSize:F2} padding=({layout.WindowPaddingX:F2},{layout.WindowPaddingY:F2}) titleBar={layout.TitleBarHeight:F2} "
            + $"header={layout.HeaderHeight:F2} row={layout.SingleRowHeight:F2} rowMax={layout.TallestRowHeight:F2} rows={layout.RowsHeight:F2} "
            + $"cellPad=({layout.CellPaddingX:F2},{layout.CellPaddingY:F2}) spacing=({layout.ItemSpacingX:F2},{layout.ItemSpacingY:F2}) "
            + $"belowHeader={layout.BelowHeaderHeight:F2} content={layout.ContentHeight:F2} safety={layout.HeightSafety:F2} "
            + $"tablePred={layout.HeaderHeight + layout.RowsHeight:F2} tableReal={this.measuredTableHeight:F2} "
            + $"| tableW={layout.TableWidth:F2} maxW={layout.ViewportMaxWidth:F2} cols=({columns[ActionColumnIndex]:F2},"
            + $"{columns[NqColumnIndex]:F2},{columns[HqColumnIndex]:F2},{columns[TotalColumnIndex]:F2}) "
            + $"nameCell={layout.NameCellWidth:F2} nameMax={layout.MaxNameTextWidth:F2} wrap={layout.NameTextWrapWidth:F2} "
            + $"wrapReal={this.measuredWrapWidth:F2} wrapErr={this.wrapWidthMaxError:F2} wrapped={layout.WrappedRowCount}");
    }

    /// <summary>
    /// 五欄表格：操作／名稱／NQ／HQ／合計（4E：名稱欄左邊多一欄「操作」；4F-2：名稱欄內部最前面多一顆圖示，
    /// 欄數、欄寬與欄位順序都沒有變）。
    /// 4H-2：欄寬不再是寫死的數字，全部取自 <paramref name="layout"/>（<see cref="MeasureWindowLayout"/> 量的）。
    /// 名稱欄仍然 <c>WidthStretch</c> 吸收剩餘寬度（第三參數是權重 → 那一欄走兩參數多載，AGENTS 4 節 #8），
    /// 其餘四欄 <c>WidthFixed</c>＋<c>NoResize</c>，第三參數才是「每幀生效的像素寬度」
    /// （imgui_tables.cpp:804-805、855-856）。
    /// 名稱文字現在會**換行**（<c>PushTextWrapPos(0f)</c>）→ 寬度不夠時名稱不會被裁切，
    /// 而是往下長、把那一列撐高（列高公式見 <see cref="MeasureWindowLayout"/> 的依據 3）。
    /// 數值直接取自倉庫，這裡不加總、不判斷有無、也不碰 <c>InventoryScanner</c>。
    /// 圖示那一格永遠會得到一個等尺寸的 Dummy（成功的話再加上一張用 DrawList 畫在同一處的圖），
    /// 所以 <c>SameLine()</c> 的排版在圖示失敗時也不會變樣。
    /// 按鈕被按時只把 BaseItemId 放進回傳的清單，實際刪除延到呼叫端（<see cref="OnDraw"/>）在
    /// <c>ImGui.End()</c> 之後執行，本方法不會自己動清單。
    /// 清單是空的時候：表格照樣畫（只有標題列），並在表格下方顯示一行提示，**不關閉視窗**。
    /// <para>
    /// 4H-2 另外做兩件**唯讀**的對照測量（只寫欄位、不影響繪製，給 <see cref="WriteSizeDiagnostic"/> 與
    /// <see cref="UpdateHeightSafety"/> 用）：
    /// ① 名稱欄在 <c>SameLine()</c> 之後實測 <c>GetContentRegionAvail().X</c>＝實際換行寬，
    ///    與預測值比較（<see cref="wrapWidthMaxError"/>）；
    /// ② <c>EndTable</c> 前後各讀一次 <c>GetCursorScreenPos().Y</c> 反推表格實際高
    ///    （<see cref="measuredTableHeight"/>，量法見 <see cref="UpdateHeightSafety"/>）。
    /// </para>
    /// </summary>
    /// <param name="snapshot">這一幀的追蹤快照（由 <see cref="OnDraw"/> 取一次傳進來）。4G-2 起它同時是
    /// 算尺寸那份資料 → 兩邊看到的筆數必然一致，本方法不會再自己 Snapshot() 一次。</param>
    /// <param name="layout">同一幀在 Begin **之前**算好的度量；欄寬與換行寬只取決於 style 與內容，
    /// Begin 前後量的值相同，所以直接用這一份，不再重算（真的不一致時，上面那兩條對照會把它顯在 log 裡）。</param>
    /// <returns>這一幀被按下的「取消」按鈕所對應的 BaseItemId（沒有則為空清單）。</returns>
    private List<uint> DrawTableAndCollectCancellations(List<TrackedItem> snapshot, in WindowLayout layout)
    {
        var cancellations = new List<uint>();

        // 對照測量的起點：BeginTable 之前的游標 Y 就是 table->OuterRect.Min.Y
        //（EndTable 先把游標還原到那裡再 ItemSize，imgui_tables.cpp:1341、1355）。
        this.measuredTableHeight = 0f;
        this.wrapWidthMaxError = 0f;
        var tableTopY = ImGui.GetCursorScreenPos().Y;

        if (!ImGui.BeginTable(TableName, TableColumns.Length, ImGuiTableFlags.RowBg))
            return cancellations;

        // 欄位定義取自 TableColumns（順序、欄名、寬度策略），寬度取自 layout（4H-2：每幀重新給一次）。
        // WidthStretch 那一欄走兩參數的多載：第三參數是 width_or_weight，
        // 沒給 WidthFixed／WidthStretch 卻傳數值會被當成 stretch 權重（AGENTS 4 節 #8）。
        for (var columnIndex = 0; columnIndex < TableColumns.Length; columnIndex++)
        {
            var column = TableColumns[columnIndex];
            if ((column.Flags & ImGuiTableColumnFlags.WidthFixed) != 0)
                ImGui.TableSetupColumn(column.Label, column.Flags, layout.ColumnWidths[columnIndex]);
            else
                ImGui.TableSetupColumn(column.Label, column.Flags);
        }

        ImGui.TableHeadersRow();

        foreach (var item in snapshot)
        {
            var quantity = tracked.GetQuantity(item.BaseItemId);

            ImGui.TableNextRow();

            // label＝「取消##{BaseId}」：畫面只顯示「取消」，ID 則帶著這一筆的 BaseItemId，
            // 所以同一欄內多顆按鈕不會共用 ID（不需要 PushID／PopID 配對）。
            ImGui.TableNextColumn();
            if (ImGui.Button($"{CancelButtonText}##{item.BaseItemId}", new Vector2(0f, 0f)))
                cancellations.Add(item.BaseItemId);

            ImGui.TableNextColumn();

            // 4F-2：圖示放在名稱欄「內部」，先圖再 SameLine 再名稱（4F-1 裁決 #1：圖示與文字同欄、不新增欄）。
            // 4G-1：原本的 DrawIcon 拆成兩個階段——ReserveIconLayout() 只發出 Dummy 佔位（X 的排版照舊），
            // 圖本身改到「名稱文字畫完之後」由 DrawIconAtTextBaseline() 畫，錨點＝文字實際矩形的頂端。
            // 根因（見 ItemIconSource 的說明）：表格儲存格裡 imgui 會把文字往下推（同列「取消」按鈕撐出來的
            // 文字基線位移），而 Dummy 不看那個位移 → 以 cellTop 為錨的圖示必然比字模高（實測 4 px）。
            // ⚠ ImGui 元件的發送順序完全沒變：Dummy → SameLine → Text，所以欄寬、名稱起點、SameLine 的
            //   合法性都與 4G-0 相同；只有 AddImage（低階 DrawList 呼叫，不是元件）往後移。
            //   4H-2 在 Text 外面多包一層 PushTextWrapPos(0f)／PopTextWrapPos()：它是**樣式堆疊**的一對，
            //   不是元件、不會動 LastItemData，所以 4G-1 的 GetItemRectMin() 錨點照舊有效。
            this.icons.ReserveIconLayout(item.BaseItemId);
            ImGui.SameLine();

            // 換行寬的實際值就在這裡量：表格存在時 GetContentRegionMaxAbs() 取 window->WorkRect.Max.x
            // ＝ column->WorkMaxX（imgui.cpp:8613-8614），減掉現在的游標 X 就是 ImGui 要用來換行的寬度；
            // PushTextWrapPos(0f) 走的正是同一個 WorkRect.Max.x（CalcWrapWidthForPos，imgui.cpp:3634-3648）
            // → 這裡量到的值與 MeasureWindowLayout 用的 NameTextWrapWidth 必須一致，否則
            // 「算列高時的換行」與「實際的換行」會差一行，名稱就會截尾或多撐一列。
            var availableWrapWidth = ImGui.GetContentRegionAvail().X;
            this.wrapWidthMaxError = Math.Max(this.wrapWidthMaxError,
                Math.Abs(availableWrapWidth - layout.NameTextWrapWidth));
            this.measuredWrapWidth = availableWrapWidth;

            // 名稱必須完整顯示：寬度不夠就換行、不是截尾。
            // ⚠ 刻意不用 ImGui.TextWrapped()：需求裁決只用 PushTextWrapPos(0f) 包現有的 Text
            // （名稱是使用者可見的原始字串，走 TextWrapped 的多載路徑對 '%' 這類字元沒有比較安全，
            //  而且換行寬要與上面那條實測對得上）。
            ImGui.PushTextWrapPos(0f);
            ImGui.Text(item.Name);
            ImGui.PopTextWrapPos();
            // 4G-1 A1 錨點的第一半：緊接在 ImGui.Text 之後讀 GetItemRectMin()，拿到的才是名稱文字自己的
            // 矩形（中間插入任何 ImGui 元件就會讀到別的元件）。它下面直接交給 DrawIconAtTextBaseline()，
            // **不是**診斷用的臨時值。
            var textMin = ImGui.GetItemRectMin();

            // 4G-1 第二階段：textMin.Y 就是上面那行文字的實際繪製頂端（中間只呼叫了唯讀的 GetItemRectMin()
            // 與 PopTextWrapPos()（樣式堆疊，不是元件），LastItemData 仍是這行文字）。
            // ⚠ 名稱換行之後文字矩形可能比較高，但**頂端**就是第一行的頂端 → 圖示仍然齊第一行，
            //   这正是 4G-1 那個錨點在 4H-2 不需要改的原因。
            // ⚠ 刻意不傳游標 Y（【遊戲實測】比文字框頂少 4 px）、也不傳按鈕矩形（那是另一格另一個元件）。
            this.icons.DrawIconAtTextBaseline(textMin.Y);

            ImGui.TableNextColumn();
            ImGui.Text(quantity.Nq.ToString());

            ImGui.TableNextColumn();
            ImGui.Text(quantity.Hq.ToString());

            ImGui.TableNextColumn();
            ImGui.Text(quantity.Total.ToString());
        }

        ImGui.EndTable();

        // 表格實際高（給 UpdateHeightSafety 與診斷 log）：EndTable 在 inner_window == outer_window 的
        // 路徑上呼叫 ItemSize(table->OuterRect.GetSize())（imgui_tables.cpp:1355），而 ItemSize() 8292
        // 把游標設成 Floor(起點 + 高 + ItemSpacing.Y) → 扣掉 ItemSpacing.Y 才是表格的高。
        // 表格實際高本身＝RowPosY2 - OuterRect.Min.Y（tables:1235-1240），正是「表頭高＋各列高相加」。
        this.measuredTableHeight = ImGui.GetCursorScreenPos().Y - tableTopY - layout.ItemSpacingY;

        // 空清單：只顯示提示文字。刻意不動 Visible（需求是「刪掉最後一筆時視窗仍保持開啟」）。
        if (snapshot.Count == 0)
            ImGui.TextDisabled(EmptyListHint);

        return cancellations;
    }

}
