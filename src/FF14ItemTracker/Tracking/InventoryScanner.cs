// 數量計算的唯一來源：掃 Inventory1～4 與水晶欄（Crystals），對指定 BaseItemId 累加 NQ/HQ。
// 初次掃描與事件更新都呼叫同一個 Scan()，確保兩條路徑的算法一致。
using System;
using System.Collections.Generic;
using Dalamud.Game.Inventory;
using Dalamud.Plugin.Services;

namespace FF14ItemTracker.Tracking;

/// <summary>
/// 掃四個主背包（Inventory1～4）與水晶欄（Crystals）的數量掃描器。
/// 不包含兵裝庫、鞍囊、僱員背包、自由公司背包、住宅倉庫等其他空間。
/// </summary>
public sealed class InventoryScanner
{
    /// <summary>
    /// 掃描範圍：四個主背包（各 35 格）＋水晶欄（18 格）。
    /// 水晶欄是 4B 加進來的：水晶被追蹤時原本恆為 0，因為它不在這組 scope 裡。
    ///
    /// 水晶欄（GameInventoryType.Crystals = 2001）的 slot 排列與主背包相反，
    /// 這裡只記事實、不參與計數（計數只看 BaseItemId，跟 slot 順序無關）：
    /// - 遊戲畫面是 6 排（火、冰、雷、土、風、水）× 3 直排（碎晶、水晶、晶簇），
    ///   slot 由左上往下數完一直排才換下一直排 → column-major；
    ///   主背包 Inventory1..4 是每排 5 格、7 排、row-major。
    /// - 【遊戲實測】四筆 log 完全吻合 slot = BaseId − 2：
    ///   火之碎晶 2→0、火之水晶 8→6、土之水晶 11→9、火之晶簇 14→12
    /// - 換算表：slot 0～5＝碎晶、6～11＝水晶、12～17＝晶簇，每組內依火→冰→雷→土→風→水
    ///   （與 BaseId 2..19 的順序一致）。
    /// - 水晶沒有 HQ（使用者裁決），所以 HQ 欄對水晶恆為 0；既有 IsHq 分流不需要特殊處理。
    /// </summary>
    private static readonly GameInventoryType[] Scopes =
    {
        GameInventoryType.Inventory1,
        GameInventoryType.Inventory2,
        GameInventoryType.Inventory3,
        GameInventoryType.Inventory4,
        GameInventoryType.Crystals,
    };

    private readonly IGameInventory inventory;
    private readonly IPluginLog log;

    /// <summary>建立掃描器。</summary>
    public InventoryScanner(IGameInventory inventory, IPluginLog log)
    {
        this.inventory = inventory;
        this.log = log;
    }

    /// <summary>一次掃描的結果。</summary>
    /// <param name="Quantities">BaseItemId → 數量。只包含被詢問的物品；掃不到數量的物品不會出現在這裡（要由呼叫方補 0）。</param>
    /// <param name="SlotsScanned">實際走訪的格子數（含空格）。</param>
    /// <param name="NonEmptySlots">非空格數。</param>
    /// <param name="Failures">掃描過程中失敗的背包（正常時應為空）。</param>
    public readonly record struct ScanResult(
        Dictionary<uint, ItemQuantity> Quantities,
        int SlotsScanned,
        int NonEmptySlots,
        List<string> Failures);

    /// <summary>
    /// 掃 <see cref="Scopes"/>（Inventory1～4 ＋ Crystals），累加 <paramref name="trackedBaseIds"/> 裡每個物品的 NQ/HQ 數量。
    /// 單一背包讀取失敗時只會記錄並跳過該背包，不會丟例外（避免半套結果被當成完整結果）。
    /// </summary>
    public ScanResult Scan(IReadOnlyCollection<uint> trackedBaseIds)
    {
        var wanted = new HashSet<uint>(trackedBaseIds);
        var quantities = new Dictionary<uint, ItemQuantity>();
        var failures = new List<string>();
        var slots = 0;
        var nonEmpty = 0;

        foreach (var scope in Scopes)
        {
            try
            {
                var items = inventory.GetInventoryItems(scope);
                for (var i = 0; i < items.Length; i++)
                {
                    ref readonly var item = ref items[i];
                    slots++;

                    if (item.IsEmpty)
                        continue;

                    nonEmpty++;

                    if (!wanted.Contains(item.BaseItemId))
                        continue;

                    var current = quantities.TryGetValue(item.BaseItemId, out var existing) ? existing : ItemQuantity.Zero;
                    quantities[item.BaseItemId] = item.IsHq
                        ? current with { Hq = current.Hq + item.Quantity }
                        : current with { Nq = current.Nq + item.Quantity };
                }
            }
            catch (Exception e)
            {
                failures.Add(scope.ToString());
                log.Error(e, "[ItemTracker] 掃描 {Scope} 失敗", scope);
            }
        }

        return new ScanResult(quantities, slots, nonEmpty, failures);
    }
}
