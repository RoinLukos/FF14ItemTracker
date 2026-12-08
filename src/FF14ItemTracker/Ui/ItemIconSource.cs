// 物品圖示來源（4F-2）：把「BaseItemId → FF14 物品圖示」這一件事集中在一個類別裡，
// 讓 TrackerWindow 只負責排版（圖示＋SameLine＋名稱），不需要知道 Dalamud 圖示 API 的細節。
//
// 依據與證據等級（完整查證記錄見 docs\WORK_STATUS.md 24.11）：
//   【反射】＋【官方原始碼 tag 13.0.0.16】：ITextureProvider : IDalamudService，
//     TryGetFromGameIcon／TryGetWrap 都「不丟例外」，TryGetWrap 回來的 wrap 只在「這一幀」有效。
//   【編譯】：這一路的呼叫形狀由 tests\IconProbe\ 全部編過（九項，Debug／Release --warnaserror exit 0）。
//   ⚠ 能不能真的拿到圖示＝【遊戲實測】，尚未取得；本檔不做任何「已驗證可用」的假設。
//
// 4F-2 第一版上遊戲後的可視回饋（已【遊戲實測】）：圖示會顯示，但「比文字高一點、沒齊平」。
//   之後三版都朝同一個方向修（先 GetTextLineHeight、再 0.85×字級、再把補位改成手動座標），遊戲內
//   都回報沒齊平。已排除的兩個可能：
//   ① 【遊戲實測】診斷 log：Dalamud 字型 TextLineHeight == FontSize == 16（所以 (行高−字級)/2 恆為 0）、
//      FrameH=24（所以不能用它定尺寸）。
//   ② 【遊戲實測】r5 版改用 GetWindowDrawList().AddImage 手動座標，補位 1.20 確定有作用到圖示上
//      （icon-layout 那行 log 會印出實際落點的 Y 座標），遊戲內**還是**回報偏上
//      → 排版管道不是根因，**基準選錯**才是。
//   根因（第四十七次裁決＝用真實字型度量）：imgui 的 GetTextLineHeight() 只等於 g.FontSize，
//   **不含 descent**。字模真正的垂直範圍是 ImFont.Ascent ＋ ImFont.Descent，而 CJK 字模有一部分
//   坐在基線下面 → 拿「字級」當基準置中，圖示必定比字模偏高（用戶回報＝「偏上：圖示比文字高」）。
//   本輪改法：Measure() 用 GetFont().Ascent／Descent（【反射】查過存在，並依目前字級按比例換算）
//   當作基準，補位＝(Ascent＋Descent − 邊長)/2 ＋ IconVerticalBias，不含任何 magic number。
//
// 4G-1（本檔目前的繪製方式）：前面那些版本都還是在「排版」上打轉，真正的根因由 4G-0 查清＝
//   **錨點選錯**。表格儲存格裡 imgui 畫文字的位置是 CursorPos.y ＋ DC.CurrLineTextBaseOffset，
//   而這個位移在同列其他格有「24 px 高的取消按鈕」時被 imgui 自己設成 FramePadding.y（【讀碼】v1.88：
//   ButtonEx → ItemSize → TableEndCell 的 RowTextBaseline → TableBeginCell → TextEx）；
//   Dummy 卻只看 CursorPos（【讀碼】v1.88：Dummy 用 window->DC.CursorPos 直接建矩形）。
//   【遊戲實測】cursorToTextRect=4.00、六列截圖「圖示中心−按鈕中心」全部 −4.00 px → 圖示比字模高約 4 px。
//   所以繪製拆成兩階段：ReserveIconLayout() 只佔位，DrawIconAtTextBaseline() 用「名稱文字實際矩形的頂」
//   當錨點再 AddImage。錨點是 imgui 自己算出來的，因此列高／字級／DPI 改變都會自動跟隨，
//   **不需要也不准寫死任何像素**。尺寸與補位公式（Measure()）完全沒動。
//   ⚠ 上面那組 4G-0 查證數據（log、截圖逐列量測、v1.88 原始碼行號）尚未收進 docs\WORK_STATUS.md，
//     結案時要補進該檔的查證彙編，不要在程式碼裡擴充證據內容。
//
// 資源紀律（24.6 那三條【4F】作廢項的落地，違反就是錯）：
//   1. 只快取「BaseItemId → IconId（Excel 那層）」。ITextureProvider 的文件寫
//      "Caching the returned object is not recommended. Performance benefit will be minimal."
//      → ISharedImmediateTexture 不快取。
//   2. TryGetWrap 的文件寫 "Do not cache the result of this function across draw calls for different frames."
//      → IDalamudTextureWrap 不快取，取得後在同一幀內立刻畫完。
//   3. 不對共享資源呼叫 Dispose()（只有 Create*／RentAsync 回來的實例才該 Dispose）。
//   4. 不用 .Result／.Wait() 同步等圖示：還在載入時這一幀先佔位，下一幀自然會再問一次。
using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace FF14ItemTracker.Ui;

/// <summary>
/// 以 <c>BaseItemId</c> 查 Item 表的 <c>Icon</c>，再用 <see cref="ITextureProvider"/> 取得
/// 「這一幀可用」的貼圖並直接繪製。查不到圖示時改畫同樣尺寸的空白，後面的排版不受影響。
/// 這個類別只讀 Item 表與圖示服務，不碰追蹤清單、不碰數量計算。
/// 它不持有任何需要 Dispose 的資源（只有自己的字典），所以不需要實作 <see cref="IDisposable"/>。
/// </summary>
internal sealed class ItemIconSource
{
    /// <summary>
    /// 圖示邊長相對於字級的比例（4F-2 第二輪裁決＝圖示 B1）。要調圖示大小只改這一個數字：
    /// 邊長＝<c>ImGui.GetFontSize() * IconSizeScale</c>，所以它會跟著 DPI／字型設定走，不是寫死的像素。
    /// 0.85 的由來：Dalamud 目前字型的 <c>GetTextLineHeight()</c> 與 <c>GetFontSize()</c> 都是 16
    /// （【遊戲實測】診斷 log），字級方塊會把 CJK 字模撐到看起來比文字高；0.85 × 16 ≈ 13.6 才與字模視覺等高。
    /// ⚠ <c>TrackerWindow</c> 的診斷 log 直接引用這個常數重算，兩邊不會失同步；改這裡診斷就跟著變。
    /// </summary>
    internal const float IconSizeScale = 0.85f;

    /// <summary>
    /// 圖示的**額外**垂直偏移（正＝再往下、負＝往上），加在 <see cref="Measure"/> 算出來的置中補位之上。
    /// 換成 <c>AddImage</c> 手動定位之後，這個數字才真的能影響圖示與文字的相對位置，
    /// 所以遊戲內要微對齊只改它（預設 0＝照字型度量置中）。
    /// ⚠ <c>TrackerWindow</c> 的診斷 log 會把它印出來，方便對照遊戲內效果。
    /// </summary>
    internal const float IconVerticalBias = 0f;

    /// <summary>
    /// 圖示的尺寸與補位（一次算好、三個地方共用：<see cref="ReserveIconLayout"/>、失敗時的佔位、<c>TrackerWindow</c> 的診斷 log）。
    /// </summary>
    /// <param name="Edge">圖示邊長（正方形）＝字級 × <see cref="IconSizeScale"/>。</param>
    /// <param name="TopGap">圖示頂部相對「文字實際矩形的頂」（4G-1 起；之前是「這一行游標位置」）的向下補位，
    /// 已含 <see cref="IconVerticalBias"/>。</param>
    /// <param name="Ascent">基線在行框頂下方多少像素（已按比例換算成目前字級）。</param>
    /// <param name="Descent">基線以下還有多高（CJK 字模會有一部分降到基線下）。</param>
    /// <param name="Extent"><paramref name="Ascent"/> ＋ <paramref name="Descent"/>＝字模真正的垂直範圍，
    /// 也是補位用的基準。<c>GetTextLineHeight()</c> 拿不到這個值（它只等於字級）。</param>
    internal readonly record struct IconLayout(float Edge, float TopGap, float Ascent, float Descent, float Extent);

    /// <summary>
    /// 4G-0 **臨時診斷**用：這一次圖示動作（<see cref="ReserveIconLayout"/> ＋ <see cref="DrawIconAtTextBaseline"/>）
    /// 實際佔了哪裡、圖實際畫在哪裡。
    /// 只記錄、完全不參與繪製決策（尺寸與補位仍由 <see cref="Measure"/> 決定）。
    /// <para>
    /// 為什麼要分開存 Dummy 與 Image 兩個矩形：這一格只有 Dummy 是 ImGui 元件，
    /// <c>AddImage</c> 是低階 DrawList 呼叫、<c>GetItemRectMin／Max</c> 讀不到它（【讀碼】imgui：
    /// 那兩式讀 <c>g.LastItemData.Rect</c>，只有走 <c>ItemAdd</c> 的元件才會更新），
    /// 所以圖的矩形只能由算出來的座標自己記一份。
    /// </para>
    /// <para>
    /// 4G-1 之後快照會寫兩次：第一階段（只有 Dummy，<c>ImageRecorded=false</c>）與第二階段
    /// （畫完圖，含 <c>ImageMin／Max</c>）→ 呼叫端要在第二階段之後讀 <see cref="LastLayoutProbe"/>，
    /// 否則一定讀到「只有佔位」那一版。
    /// </para>
    /// </summary>
    /// <param name="BaseItemId">這一格所屬的追蹤鍵（用來把 log 對到正確的列）。</param>
    /// <param name="DummyRecorded">Dummy 的矩形是否已讀到（正常恒為 true）。</param>
    /// <param name="CursorBeforeDummy">發出 Dummy 之前、這個儲存格的游標（絕對螢幕座標）。</param>
    /// <param name="DummyMin">Dummy 的 <c>GetItemRectMin()</c>。</param>
    /// <param name="DummyMax">Dummy 的 <c>GetItemRectMax()</c>。</param>
    /// <param name="ImageRecorded">這一格是否真的畫了圖（false＝只有佔位，Image 兩欄是 0）。</param>
    /// <param name="ImageMin"><c>AddImage</c> 的 pMin（＝圖的實際左上角）。</param>
    /// <param name="ImageMax"><c>AddImage</c> 的 pMax（＝圖的實際右下角）。</param>
    internal readonly record struct IconLayoutProbe(uint BaseItemId, bool DummyRecorded,
        Vector2 CursorBeforeDummy, Vector2 DummyMin, Vector2 DummyMax,
        bool ImageRecorded, Vector2 ImageMin, Vector2 ImageMax)
    {
        /// <summary>Dummy 矩形的垂直中心。</summary>
        public float DummyCenterY => (this.DummyMin.Y + this.DummyMax.Y) * 0.5f;

        /// <summary>實際圖示的垂直中心。</summary>
        public float ImageCenterY => (this.ImageMin.Y + this.ImageMax.Y) * 0.5f;
    }

    /// <summary>
    /// 4G-0 **臨時診斷**：最近一次圖示動作的座標快照（每幀覆寫，只有 <c>TrackerWindow</c>
    /// 的一次性 log 會讀）。不做快取、不影響繪製，視覺除錯結案後連同 <see cref="IconLayoutProbe"/> 一起拆掉。
    /// ⚠ 讀的時機必須在 <see cref="DrawIconAtTextBaseline"/> 之後（理由見 <see cref="IconLayoutProbe"/>）。
    /// </summary>
    internal IconLayoutProbe LastLayoutProbe { get; private set; }

    /// <summary>
    /// 4G-1：第一階段（<see cref="ReserveIconLayout"/>）算好、要留到第二階段
    /// （<see cref="DrawIconAtTextBaseline"/>）再用的那筆狀態。
    /// <para>
    /// ⚠ 存活範圍只有「同一列同一格之內」（同一幀、同一次 <c>IUiBuilder.Draw</c>）：
    /// 資源紀律 #2 規定 <see cref="IDalamudTextureWrap"/> 不得跨 draw call／跨幀保留。
    /// 下一列的第一階段會直接覆寫它，所以就算呼叫端漏了第二階段，最多是那一格沒畫到圖，
    /// 不會留下跨幀的貼圖參考。
    /// </para>
    /// </summary>
    /// <param name="BaseItemId">這一格的追蹤鍵（診斷快照要用它對回正確的列）。</param>
    /// <param name="Wrap">這一幀拿到的貼圖；<c>null</c>＝只有佔位（查不到圖示、或還在載入）。</param>
    /// <param name="CellTopLeft">發出 Dummy 之前的游標（絕對螢幕座標）。4G-1 只用它取 **X**，Y 改由文字框決定。</param>
    /// <param name="IconSize">Dummy 與圖示共用的邊長（＝<see cref="IconLayout.Edge"/> 的方形）。</param>
    /// <param name="Layout">這一幀 <see cref="Measure"/> 的結果（邊長、補位、字型度量）。</param>
    /// <param name="DummyMin">Dummy 的 <c>GetItemRectMin()</c>（只給診斷快照）。</param>
    /// <param name="DummyMax">Dummy 的 <c>GetItemRectMax()</c>（只給診斷快照）。</param>
    private readonly record struct PendingIcon(uint BaseItemId, IDalamudTextureWrap? Wrap,
        Vector2 CellTopLeft, Vector2 IconSize, IconLayout Layout, Vector2 DummyMin, Vector2 DummyMax);

    /// <summary>這一格等待第二階段的狀態；<c>null</c>＝沒有（第二階段直接不畫，避免同一格畫兩次）。</summary>
    private PendingIcon? pendingIcon;

    /// <summary>
    /// 量出圖示該多大、該往下補多少。⚠ 必須在 ImGui 的繪製幀內呼叫（<c>GetFont()</c> 要有 current 上下文），
    /// <see cref="ReserveIconLayout"/>、<see cref="DrawIconAtTextBaseline"/> 與 <c>TrackerWindow</c> 的診斷都在 <c>Begin</c> 以內，成立。
    /// <para>
    /// ⚠ 4G-1 只改變「這個補位加在誰身上」：加點從「儲存格游標（cellTop）」換成「名稱文字實際矩形的頂」，
    /// 公式與數值都沒有動（<see cref="IconSizeScale"/>／<see cref="IconVerticalBias"/> 也維持原值）。
    /// 換加點的原因見檔案頂部與 <see cref="DrawIconAtTextBaseline"/> 的說明。
    /// </para>
    /// <para>
    /// 為什麼不用 <c>GetTextLineHeight()</c> 置中（前三版的做法，已【遊戲實測】失敗）：
    /// imgui 的 <c>GetTextLineHeight()</c> 就只是 <c>g.FontSize</c>（【讀碼】imgui；本專案的實測也吻合：
    /// 同一行 log 裡 <c>TextLineHeight=16.00 == FontSize=16.00</c>，而 <c>LineHWithSpacing=21.00</c>
    /// ＝ 16 ＋ ItemSpacing.y 5），**不含 descent**。字模真正的範圍是 <c>Ascent ＋ Descent</c>，
    /// CJK 字模還有一部分坐在基線下面 → 拿「字級」當基準置中，圖示必然比字模偏高
    /// （用戶 4F-2 第三輪回報＝「偏上：圖示比文字高」）。
    /// </para>
    /// <para>
    /// 本式改用真實字型度量：基準＝<c>Ascent ＋ Descent</c>，補位＝(基準 − 邊長) / 2 ＋ <see cref="IconVerticalBias"/>。
    /// 沒有任何 magic number，且字型或 DPI 改變時自動跟著變。
    /// 【反射】<c>static ImFontPtr ImGui.GetFont()</c>、<c>ImFontPtr.IsNull</c>、
    /// <c>ImFontPtr.Ascent {get;}</c>、<c>Descent {get;}</c>、<c>FontSize {get;}</c> 都存在。
    /// 注：<c>Ascent</c>／<c>Descent</c> 是「字型載入時那個尺寸」下的像素值，所以還要乘
    /// <c>GetFontSize() / font.FontSize</c> 才是目前渲染尺寸的像素。
    /// </para>
    /// </summary>
    internal static IconLayout Measure()
    {
        var fontSize = ImGui.GetFontSize();
        var edge = fontSize * IconSizeScale;

        float ascent;
        float descent;
        var font = ImGui.GetFont();
        if (font.IsNull)
        {
            // 拿不到字型物件（正常不會發生）→ 退回舊的「字級當行高」，至少不會把圖示畫到行外。
            ascent = fontSize;
            descent = 0f;
        }
        else
        {
            var loadSize = font.FontSize;
            var scale = loadSize > 0f ? fontSize / loadSize : 1f;
            ascent = font.Ascent * scale;
            descent = font.Descent * scale;
        }

        var extent = ascent + descent;

        // Math.Max 只是防護：把 IconSizeScale 調到比基準還大時，補位不會變成負到把圖示推出行外。
        var topGap = Math.Max(0f, (extent - edge) * 0.5f + IconVerticalBias);

        return new IconLayout(edge, topGap, ascent, descent, extent);
    }

    private readonly IDataManager data;
    private readonly ITextureProvider textures;
    private readonly IPluginLog log;

    /// <summary>
    /// 唯一允許的快取：<c>BaseItemId → Item.Icon</c>（Excel 查詢，有實質效益且值不會變）。
    /// 查不到的那筆存 0，代表「已知沒有圖示」，於是不會每幀重複查 Excel、也不會每幀重複寫 log。
    /// ⚠ 這裡不準放 <see cref="ISharedImmediateTexture"/> 或 <see cref="IDalamudTextureWrap"/>。
    /// </summary>
    private readonly Dictionary<uint, ushort> iconIds = new();

    /// <summary>Item 表整個拿不到時只寫一次 log（這狀況每幀都會重現，洗 log 會淹掉日誌）。</summary>
    private bool sheetMissingLogged;

    /// <summary>圖示排版診斷（<c>icon-layout</c> 那行）只印一次的旗標。視覺除錯用，定案後可拆。</summary>
    private bool layoutLogged;

    /// <summary>
    /// 解析過程中被擋下的例外次數（含 Excel 查詢與圖示服務）。
    /// 只統計不每幀寫 log；第一筆例外會完整寫一次，方便事後判斷是不是系統性問題。
    /// </summary>
    private int resolutionFailures;

    /// <summary>第一筆例外已經寫過 log 的旗標（之後只累加 <see cref="resolutionFailures"/>）。</summary>
    private bool failureLogged;

    /// <param name="data">讀 Item 表用，與 <c>ItemRepository</c> 共用同一個 <see cref="IDataManager"/>。</param>
    /// <param name="textures">Dalamud 的圖示服務（4F-1 裁決 #3：由 <c>Plugin.cs</c> 以 <c>[PluginService]</c> 注入後傳進來）。</param>
    /// <param name="log">只在「查不到」與「例外」這兩種情況下寫 log，且都做了防洗牌。</param>
    internal ItemIconSource(IDataManager data, ITextureProvider textures, IPluginLog log)
    {
        this.data = data;
        this.textures = textures;
        this.log = log;
    }

    /// <summary>目前累計被擋下的解析例外次數（給日後排查用，不影響繪製）。</summary>
    internal int ResolutionFailures => this.resolutionFailures;

    /// <summary>
    /// 4G-1 第一階段：發出 <c>ImGui.Dummy</c> 佔位（推動排版），並把這一格需要的圖示狀態留給
    /// <see cref="DrawIconAtTextBaseline"/>。**這一階段不畫圖。**
    /// <para>
    /// 這個方法**保證只會發出一個 ImGui 元件**（就是那個 Dummy），所以呼叫端緊接著
    /// <c>ImGui.SameLine()</c> 一定是合法的，名稱與數量不會因為圖示失敗而消失或移位。
    /// </para>
    /// <para>
    /// 為什麼不再於這裡直接 <c>AddImage</c>（4G-1 查清的根因）：這個儲存格的游標 Y **不是** imgui
    /// 實際放文字的位置。【讀碼】imgui v1.88：<c>TextEx</c> 的繪製點＝<c>CursorPos.y ＋ DC.CurrLineTextBaseOffset</c>，
    /// 而每一格開始時 <c>TableBeginCell</c> 把 <c>CurrLineTextBaseOffset</c> 設成 <c>table-&gt;RowTextBaseline</c>
    /// （由同列其他格的元件累加：<c>ButtonEx</c> 呼叫 <c>ItemSize(size, FramePadding.y)</c>，
    /// <c>TableEndCell</c> 再把它收進 <c>RowTextBaseline</c>）；相對地 <c>Dummy</c> 只看 <c>DC.CursorPos</c>，
    /// 完全不看這個位移。【遊戲實測】4G-0r3：<c>cursorToTextRect=4.00</c>，六列截圖「圖示中心−取消按鈕中心」
    /// 全部 −4.00 px → 以 cellTop 為錨必然比字模高約 4 px。所以錨點只能向 imgui 要（第二階段），
    /// 不准寫死像素、也不能用 <c>AlignTextToFramePadding()</c>（它只改文字的基線位移，對 Dummy 無效）。
    /// </para>
    /// <para>
    /// 這個方法不會拋例外出去：解析段（Excel ＋ 圖示服務）全部包在 <c>try</c> 裡，
    /// 真的出問題就退回只有佔位。<c>ImGui</c> 的呼叫刻意放在 <c>try</c> 外面，
    /// 否則例外發生在元件之後會變成「同一格畫了兩個元件」。
    /// </para>
    /// </summary>
    /// <param name="baseItemId">追蹤鍵。⚠ 只能傳 <c>BaseItemId</c>，不能傳 <c>ItemId</c>（HQ 的 ItemId 帶 HQ 編碼、水晶空格是 0）。</param>
    internal void ReserveIconLayout(uint baseItemId)
    {
        // 排版基準：這個儲存格目前的游標。GetCursorScreenPos 回傳的是**絕對螢幕座標**，
        //   正好就是 AddImage 用的座標系，所以先存起來；之後的 Dummy 只會把游標往右推，
        //   不會改變這個基準的 Y。⚠ 4G-1 起只取它的 **X**，Y 改由第二階段向文字矩形要。
        // 【反射】GetCursorScreenPos()→Vector2、GetWindowDrawList()→ImDrawListPtr、
        //   ImDrawListPtr.AddImage(ImTextureID, Vector2 pMin, Vector2 pMax) 都存在（本輪正式碼建置＝【編譯】）。
        var cellTopLeft = ImGui.GetCursorScreenPos();

        // 邊長與補位一律向 Measure() 要（它用 GetFont().Ascent／Descent 當基準，理由見那裡的註解）。
        // ⚠ 刻意不用 GetFrameHeight()（實測 24.00）決定尺寸：那是「取消」按鈕撐起列高的來源，
        //   用它會讓圖示比文字大一大截（裁決明文禁止）。
        var layout = Measure();
        var iconSize = new Vector2(layout.Edge, layout.Edge);

        IDalamudTextureWrap? wrap = null;
        try
        {
            wrap = ResolveWrap(baseItemId);
        }
        catch (Exception ex)
        {
            // 走到這裡代表這筆的圖示解析出問題（Excel 或圖示服務）。
            // 只影響這一筆的圖示：名稱、NQ／HQ／合計、取消按鈕與追蹤資料都不受影響。
            this.resolutionFailures++;
            if (!this.failureLogged)
            {
                this.failureLogged = true;
                this.log.Warning(
                    $"[ItemTracker] 圖示解析拋出例外，改用空白佔位（BaseId={baseItemId}，累計 {this.resolutionFailures} 次）：{ex}");
            }

            wrap = null;
        }

        // 不論成敗都發出同一個 Dummy：它負責佔位、把游標往右推 Edge，
        // 所以後面的 SameLine() ＋ 名稱有固定起點（圖示失敗時名稱也不會頂到欄位最左邊）。
        ImGui.Dummy(iconSize);

        // 4G-0 臨時診斷（只讀、不改排版）：Dummy 是這一格唯一的 ImGui 元件，所以**緊接著**取
        // GetItemRectMin／Max 才是它實際佔的矩形；這裡刻意不插入任何其他 ImGui 元件呼叫。
        // 【反射】static Vector2 ImGui.GetItemRectMin()／GetItemRectMax()／GetItemRectSize()
        // 都存在（Dalamud.Bindings.ImGui.dll，本輪查證）。
        var dummyMin = ImGui.GetItemRectMin();
        var dummyMax = ImGui.GetItemRectMax();

        // 4G-1：把這一格的狀態交出去（貼圖只活到第二階段，不跨幀，見 PendingIcon 的說明）。
        this.pendingIcon = new PendingIcon(baseItemId, wrap, cellTopLeft, iconSize, layout, dummyMin, dummyMax);

        // 4G-0：先寫一份「只有佔位」的快照；第二階段畫完後會覆寫成含實際圖座標的那一份。
        this.LastLayoutProbe = new IconLayoutProbe(baseItemId, true, cellTopLeft, dummyMin, dummyMax,
            false, Vector2.Zero, Vector2.Zero);
    }

    /// <summary>
    /// 4G-1 第二階段：以「名稱文字實際矩形的頂端」為錨點，用原本的 <c>AddImage</c> 把圖畫出來。
    /// 圖示頂部＝<paramref name="textRectTopY"/> ＋ <see cref="IconLayout.TopGap"/>（公式與常數都沒動，
    /// 只有加點的基準從 cellTop 換成文字框頂）。
    /// <para>
    /// ⚠ <paramref name="textRectTopY"/> 必須是 <c>ImGui.Text</c> 之後**緊接著**讀取的
    /// <c>ImGui.GetItemRectMin().Y</c>：那一式讀 <c>g.LastItemData.Rect</c>，中間插入別的 ImGui 元件
    /// 就會讀到別的元件。⚠ 不可改用 <c>GetCursorScreenPos().Y</c>（實測比文字框頂少 4 px）、
    /// 也不可改用「取消」按鈕的矩形（那是另一格、另一個元件）。
    /// </para>
    /// <para>
    /// 圖層（交替列底色會不會蓋掉圖示）：【讀碼】imgui v1.88 表格把列底色（<c>ImGuiCol_TableRowBg／
    /// TableRowBgAlt</c>，本視窗有開 <c>ImGuiTableFlags.RowBg</c>）畫進 <c>TABLE_DRAW_CHANNEL_BG0</c>＝
    /// 通道 0，而每一格的内容（文字、按鈕、我們用 <c>GetWindowDrawList()</c> 畫的圖）畫進通道 ≥2
    /// （<c>TableSetupDrawChannels</c> 從 2 開始配通道），最後 <c>DrawSplitter.Merge()</c> 由小到大合併
    /// → 底色一定在内容下面，跟「<c>AddImage</c> 排在 <c>Text</c> 之前或之後」無關。
    /// 同一格內的相對順序只影響同通道物件彼此遮蓋，而圖示與名稱的 X 範圍不重疊
    /// （圖示右緣＝dummyMax.X，名稱起點＝dummyMax.X ＋ ItemSpacing.x）。
    /// </para>
    /// <para>
    /// 非同步載入與失敗處理照舊：這一次拿不到貼圖（還在載入、Item 表查不到、解析丟例外）就只留 Dummy，
    /// 下一幀第一階段會重新問一次；<see cref="pendingIcon"/> 用過即清，同一格不可能畫兩次。
    /// </para>
    /// </summary>
    /// <param name="textRectTopY">名稱文字的 <c>GetItemRectMin().Y</c>（＝imgui 實際繪製這行文字的位置）。</param>
    internal void DrawIconAtTextBaseline(float textRectTopY)
    {
        if (this.pendingIcon is not { } pending || float.IsNaN(textRectTopY))
            return;

        // 用過即清：就算呼叫端在同一列內重複呼叫，也不會畫出兩張圖。
        this.pendingIcon = null;

        if (pending.Wrap is null)
            return; // 只有佔位：排版已由 Dummy 完成，這一次沒有圖可畫（下一幀第一階段會再問）

        // X 沿用 Dummy 那一格的起點（所以圖示與名稱的水平排列完全沒變），
        // Y 改以「文字實際矩形的頂」為準 ＋ 原本就算好的 TopGap。
        var iconTopLeft = new Vector2(pending.CellTopLeft.X, textRectTopY + pending.Layout.TopGap);
        var iconSize = pending.IconSize;
        ImGui.GetWindowDrawList().AddImage(pending.Wrap.Handle, iconTopLeft, iconTopLeft + iconSize);

        // 視覺除錯用、只印一次：圖示實際落在螢幕哪一段，加上文字實際繪製的頂與字型的真實度量。
        // 有了 textRectTop 與 iconY 的實際數字，往後要微對齊（IconVerticalBias）就不靠目測猜方向。
        if (!this.layoutLogged)
        {
            this.layoutLogged = true;
            this.log.Warning(
                $"[ItemTracker][diag icon-layout] FontSize={ImGui.GetFontSize():F2} "
                + $"TextLineHeight={ImGui.GetTextLineHeight():F2} Ascent={pending.Layout.Ascent:F2} "
                + $"Descent={pending.Layout.Descent:F2} extent={pending.Layout.Extent:F2} scale={IconSizeScale:F2} "
                + $"edge={pending.Layout.Edge:F2} bias={IconVerticalBias:F2} topGap={pending.Layout.TopGap:F2} | "
                + $"textRectTop={textRectTopY:F1} iconY=[{iconTopLeft.Y:F1},{iconTopLeft.Y + pending.Layout.Edge:F1}] "
                + $"iconCenter={(iconTopLeft.Y + pending.Layout.Edge * 0.5f):F1}");
        }

        // 4G-0：覆寫成「含實際圖座標」的快照，呼叫端（TrackerWindow）在同一列內湊齊
        // 「圖示＋文字＋按鈕」再印一次。
        this.LastLayoutProbe = new IconLayoutProbe(pending.BaseItemId, true, pending.CellTopLeft,
            pending.DummyMin, pending.DummyMax, true, iconTopLeft, iconTopLeft + iconSize);
    }

    /// <summary>
    /// BaseItemId → 這一幀可用的貼圖。任何一環失敗都回 null（不拋例外），呼叫端在同一幀內畫掉它。
    /// </summary>
    private IDalamudTextureWrap? ResolveWrap(uint baseItemId)
    {
        var iconId = ResolveIconId(baseItemId);
        if (iconId == 0)
            return null; // Item 表查不到這一筆，或該列 Icon=0（沒有圖示）→ 直接佔位，不問圖示服務

        // 每幀重取：GameIconLookup 只是查詢條件（struct），不是資源；
        // TryGetFromGameIcon 回來的 ISharedImmediateTexture 與 TryGetWrap 回來的 wrap 都不留。
        if (!this.textures.TryGetFromGameIcon(new GameIconLookup(iconId), out var shared))
            return null; // 這一個 iconId 不存在（或此刻還不能建）→ 下一幀再問

        if (!shared.TryGetWrap(out var wrap, out var loadError))
        {
            // false 通常代表「還在載入」。文件明確寫 TryGetWrap 不拋例外，loadError 只是說明用途，
            // 這裡刻意不寫 log：同一個圖示在載入完成前會每幀走到這裡一次。
            _ = loadError;
            return null;
        }

        return wrap;
    }

    /// <summary>
    /// BaseItemId → Item 表的 <c>Icon</c>（<c>ushort</c>），帶快取。查不到時存 0。
    /// 走的是本專案已【遊戲實測】過的 <c>GetExcelSheet&lt;Item&gt;()</c> ＋ <c>TryGetRow</c> 鏈路（與 <c>ItemRepository</c> 同源）。
    /// </summary>
    private ushort ResolveIconId(uint baseItemId)
    {
        if (this.iconIds.TryGetValue(baseItemId, out var cached))
            return cached;

        ushort iconId = 0;
        var sheet = this.data.GetExcelSheet<Item>();

        if (sheet is null)
        {
            if (!this.sheetMissingLogged)
            {
                this.sheetMissingLogged = true;
                this.log.Warning($"[ItemTracker] GetExcelSheet<Item>() 回傳 null，圖示一律改用空白佔位（首筆 BaseId={baseItemId}）");
            }

            return 0; // 整個表都拿不到時「不」寫入快取：稍後可能就有了
        }

        if (sheet.TryGetRow(baseItemId, out var row))
        {
            iconId = row.Icon; // 【反射】Lumina.Excel.Sheets.Item：ushort Icon {get;}
        }
        else
        {
            // 這一筆在 Item 表不存在 → 記成 0 並快取，避免每幀重複查與重複寫 log。
            this.log.Warning($"[ItemTracker] Item 表查不到 BaseId={baseItemId}，該筆圖示改用空白佔位");
        }

        this.iconIds[baseItemId] = iconId;
        return iconId;
    }
}
