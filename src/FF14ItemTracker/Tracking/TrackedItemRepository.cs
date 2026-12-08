// 追蹤清單的存放處：只存在記憶體，不寫設定檔，登出時清空。
// 這裡同時保存每個 BaseItemId 的數量快照（由 InventoryScanner 寫入），
// 以及「需要重掃」的髒旗標（由背包事件設定，由 InventoryTracker 消耗）。
using System;
using System.Collections.Generic;
using System.Linq;

namespace FF14ItemTracker.Tracking;

/// <summary>
/// 記憶體中的追蹤清單。鍵 = BaseItemId，同一種物品只會有一筆。
/// 假設所有存取都發生在 Dalamud 主執行緒（右鍵選單點擊、指令、登入登出、背包事件皆由 Dalamud 主執行緒派發）。
/// </summary>
public sealed class TrackedItemRepository
{
    private readonly Dictionary<uint, TrackedItem> items = new();
    private readonly Dictionary<uint, ItemQuantity> quantities = new();

    /// <summary>目前追蹤的種類數量（同一物品的 HQ 與 NQ 只算一筆）。</summary>
    public int Count => items.Count;

    /// <summary>目前是否有待重掃的背包變更。</summary>
    public bool RecountPending { get; private set; }

    /// <summary>上一次成功套用掃描結果的時間（從未套用過時為 null）。</summary>
    public DateTimeOffset? LastScanAt { get; private set; }

    /// <summary>已加入追蹤的所有 BaseItemId。</summary>
    public IReadOnlyCollection<uint> TrackedBaseIds => items.Keys.ToList();

    /// <summary>
    /// 加入或更新一筆追蹤資料。
    /// 同一 <see cref="TrackedItem.BaseItemId"/> 已存在時不會新增第二筆，只把快照（位置、HQ 狀態、時間）換成最新那一次。
    /// 新增後會標記需要重掃，讓數量立刻正確。
    /// </summary>
    /// <param name="item">要加入的追蹤資料。</param>
    /// <param name="isNew">true = 新增；false = 已存在、只更新快照。</param>
    public void Add(TrackedItem item, out bool isNew)
    {
        isNew = !items.ContainsKey(item.BaseItemId);
        items[item.BaseItemId] = item;

        // 新加入的物品還沒有數量，先補 0 並標記待掃。
        if (isNew)
            quantities[item.BaseItemId] = ItemQuantity.Zero;

        RecountPending = true;
    }

    /// <summary>
    /// 移除一筆追蹤（4E：追蹤清單視窗每一列的「取消」按鈕）。
    /// 參數型別照兩本字典的鍵型別（<see cref="uint"/>＝BaseItemId）。
    /// <list type="bullet">
    /// <item>同時移除 <c>items</c> 與 <c>quantities</c> 的對應條目：<c>ApplyScan</c> 只寫 <c>items.Keys</c>
    /// 那些鍵（見上面的 ApplyScan），只移 <c>items</c> 會在 <c>quantities</c> 留下一個永遠不會被更新、
    /// 也不會被任何顯示讀取的孤兒條目。</item>
    /// <item>刻意**不**標記待掃、也**不**觸發重掃：刪一筆不會改變其他物品的數量，重掃沒有收益（4E 裁決）。</item>
    /// <item>不碰 <c>LastScanAt</c>，也不動其他筆的數量。</item>
    /// </list>
    /// </summary>
    /// <param name="baseItemId">要取消追蹤的 BaseItemId。</param>
    /// <returns>true＝清單裡有這一筆、已移除；false＝本來就沒有這個 BaseItemId（呼叫端不需要額外處理）。</returns>
    public bool Remove(uint baseItemId)
    {
        var removed = items.Remove(baseItemId);
        quantities.Remove(baseItemId);

        return removed;
    }

    /// <summary>依加入時間由新到舊取出一份快照，供指令輸出使用。</summary>
    public List<TrackedItem> Snapshot()
        => items.Values.OrderByDescending(i => i.TrackedAt).ToList();

    /// <summary>是否已追蹤該 BaseItemId。</summary>
    public bool Contains(uint baseItemId)
        => items.ContainsKey(baseItemId);

    /// <summary>取得某物品的數量；未追蹤或尚未掃過時回傳 0。</summary>
    public ItemQuantity GetQuantity(uint baseItemId)
        => quantities.TryGetValue(baseItemId, out var q) ? q : ItemQuantity.Zero;

    /// <summary>
    /// 套用一次掃描結果：追蹤中的物品若掃不到就寫 0（追蹤紀錄仍然保留）。
    /// </summary>
    /// <param name="scanned">掃描器算出的數量。</param>
    public void ApplyScan(IReadOnlyDictionary<uint, ItemQuantity> scanned)
    {
        foreach (var baseItemId in items.Keys)
            quantities[baseItemId] = scanned.TryGetValue(baseItemId, out var q) ? q : ItemQuantity.Zero;

        LastScanAt = DateTimeOffset.Now;
        RecountPending = false;
    }

    /// <summary>標記需要重掃（背包事件、手動指令都會用）。</summary>
    public void MarkPending()
        => RecountPending = true;

    /// <summary>清空整份清單與數量（登出時使用）。</summary>
    public void Clear()
    {
        items.Clear();
        quantities.Clear();
        LastScanAt = null;
        RecountPending = false;
    }
}
