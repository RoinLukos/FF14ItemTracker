// 從 Item 表讀物品顯示名稱。GetExcelSheet<Item>() 已在遊戲內實測可用。
using Dalamud.Game.Inventory;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace FF14ItemTracker.Tracking;

/// <summary>
/// 把右鍵選單拿到的 <see cref="GameInventoryItem"/> 轉換成一筆 <see cref="TrackedItem"/>，
/// 名稱由 Item 表以 BaseItemId 查出。
/// </summary>
public sealed class ItemRepository
{
    private readonly IDataManager data;
    private readonly IPluginLog log;

    /// <summary>建立名稱查詢用的 Repository。</summary>
    public ItemRepository(IDataManager data, IPluginLog log)
    {
        this.data = data;
        this.log = log;
    }

    /// <summary>
    /// 由背包物品組出一筆追蹤資料（名稱查不到時退回「未知物品(BaseId)」，不會擋下追蹤）。
    /// </summary>
    public TrackedItem CreateTrackedItem(GameInventoryItem item)
        => new(
            item.BaseItemId,
            GetItemName(item.BaseItemId),
            item.ItemId,
            item.IsHq,
            item.ContainerType,
            item.InventorySlot,
            System.DateTimeOffset.Now);

    /// <summary>
    /// 由「水晶欄的一個空格」組出一筆追蹤資料（階段 4C-2）。
    /// 空格沒有 <see cref="GameInventoryItem"/> 可用，所以快照的值依使用者 2026-12-02 裁決 B：
    /// <c>SnapshotItemId＝0</c>、<c>SnapshotIsHq＝false</c>（水晶沒有 HQ）、<c>SnapshotContainer＝Crystals</c>、
    /// <c>SnapshotSlot＝實際 slot</c>。<paramref name="baseItemId"/> 是追蹤鍵，由 <c>slot ＋ 2</c> 推定並已在 Item 表查到。
    /// 名稱仍走 <see cref="GetItemName"/>，保持「名稱一律來自 Item 表」這單一來源。
    /// </summary>
    public TrackedItem CreateCrystalSlotTrackedItem(uint baseItemId, uint slot)
        => new(
            baseItemId,
            GetItemName(baseItemId),
            0,
            false,
            GameInventoryType.Crystals,
            slot,
            System.DateTimeOffset.Now);

    /// <summary>以 BaseItemId 查 Item 表的名稱；查不到時回傳退回字串。</summary>
    public string GetItemName(uint baseItemId)
    {
        var sheet = data.GetExcelSheet<Item>();
        if (sheet is null)
        {
            log.Warning($"[ItemTracker] GetExcelSheet<Item>() 回傳 null，BaseId={baseItemId}");
            return FallbackName(baseItemId);
        }

        if (!sheet.TryGetRow(baseItemId, out var row))
        {
            log.Warning($"[ItemTracker] Item 表查不到 BaseId={baseItemId}");
            return FallbackName(baseItemId);
        }

        var name = row.Name.ToString();
        return string.IsNullOrWhiteSpace(name) ? FallbackName(baseItemId) : name;
    }

    /// <summary>查不到名稱時的顯示文字。</summary>
    private static string FallbackName(uint baseItemId)
        => $"未知物品({baseItemId})";
}
