// 單一 BaseItemId 的數量統計：HQ 與 NQ 分開，另有合計。
namespace FF14ItemTracker.Tracking;

/// <summary>
/// 某個 <c>BaseItemId</c> 在四個主背包裡的數量。
/// </summary>
/// <param name="Nq">非 HQ 的數量合計。</param>
/// <param name="Hq">HQ 的數量合計。</param>
public readonly record struct ItemQuantity(int Nq, int Hq)
{
    /// <summary>全部為 0 的數量。</summary>
    public static readonly ItemQuantity Zero = new(0, 0);

    /// <summary>NQ + HQ 的合計。</summary>
    public int Total => Nq + Hq;

    /// <summary>是否一個都沒有。</summary>
    public bool IsEmpty => Nq == 0 && Hq == 0;
}
