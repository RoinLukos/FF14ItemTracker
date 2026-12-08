// 追蹤清單裡的一筆資料。
// 鍵是 BaseItemId（同一種物品的 HQ 與 NQ 共用一筆，已由遊戲內實測確認 BaseItemId 相同）。
using System;
using Dalamud.Game.Inventory;

namespace FF14ItemTracker.Tracking;

/// <summary>
/// 一筆追蹤資料。
/// </summary>
/// <param name="BaseItemId">追蹤鍵。同一種物品只有一筆。</param>
/// <param name="Name">顯示名稱，來自 Item 表；查不到時為「未知物品(BaseId)」。</param>
/// <param name="SnapshotItemId">加入清單當下的 ItemId，只供對照，不當鍵使用。</param>
/// <param name="SnapshotIsHq">加入清單當下該格的 HQ/NQ 狀態，只供對照。</param>
/// <param name="SnapshotContainer">加入清單當下所在背包。</param>
/// <param name="SnapshotSlot">加入清單當下所在格子。</param>
/// <param name="TrackedAt">最後一次追蹤的時間（重複追蹤時會更新）。</param>
public sealed record TrackedItem(
    uint BaseItemId,
    string Name,
    uint SnapshotItemId,
    bool SnapshotIsHq,
    GameInventoryType SnapshotContainer,
    uint SnapshotSlot,
    DateTimeOffset TrackedAt);
