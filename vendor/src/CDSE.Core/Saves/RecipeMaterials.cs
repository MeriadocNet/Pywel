using CDSE.Core.Catalogs;
using static CDSE.Core.Saves.Lang;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    // Targets are totals for the whole recipe, including repeated inputs.
    // Only missing items need to be eligible for ordinary inventory additions.
    internal void FillRecipeMaterials(IReadOnlyDictionary<uint, ulong> required, Predicate<uint> permitted)
    {
        var inventory = Items.Where(i => i.Source == ItemSource.Inventory && i.Bag == InventoryBag).ToArray();
        var held = inventory.ToLookup(i => i.Key);
        var additions = new List<(uint Key, ulong Quantity)>();
        var patches = new List<(int, int, byte[])>();
        decimal extra = 0;
        foreach (var (key, target) in required)
        {
            if (target is 0 or > MaxQuantity) throw new ArgumentOutOfRangeException(nameof(required));
            var owned = held[key].ToArray();
            decimal count = owned.Sum(i => (decimal)i.Quantity);
            if (count >= target) continue;
            ulong stack = ItemRules.Stack(key);
            if (stack == 0 || !permitted(key) || !ItemRules.CanAdd(key) || ItemRules.Reward(key) != null)
                throw new InvalidOperationException(Pick($"材料 #{key} 不支持批量补齐。", $"Material #{key} cannot be added in a batch."));
            if (stack > 1 && owned.Length > 1 || owned.Any(i => i.Quantity == 0 || stack == 1 && i.Quantity != 1))
                throw new InvalidDataException(Pick("背包材料堆叠记录冲突。", "Conflicting material stacks in inventory."));

            if (stack > 1 && owned is [var row])
            {
                if (row.HoldsContents || row.HoldsGearState || row.Locked || EffectOf(row, target) != QuantityEffect.Set ||
                    Items.Count(i => i.Number == row.Number) != 1)
                    throw new InvalidOperationException(Pick($"无法安全修改材料 #{key} 的堆叠。", $"Cannot safely change the stack for material #{key}."));
                extra += SlotsFor(key, target) - RowSlots(row);
                patches.Add((row.QuantityOffset, row.QuantityOffset + 8, Bytes(target, 8)));
            }
            else
            {
                ulong missing = target - (ulong)count;
                extra += SlotsFor(key, missing);
                additions.Add((key, missing));
            }
        }
        if (patches.Count == 0 && additions.Count == 0) return;
        int limit = SlotLimit(InventoryBag);
        if (inventory.Sum(RowSlots) + extra > limit)
            throw new InvalidOperationException(Pick("背包剩余格数不足，未补齐任何材料。", "Not enough inventory slots. No materials were added."));

        // Check the combined slot cost before expanding any unstackable item.
        // AddRows reserves all serials together and validates before adoption.
        var rows = new List<(ushort, RecordLists.Nested)>();
        foreach (var (key, missing) in additions)
        {
            if (ItemRules.Stack(key) > 1) rows.Add((InventoryBag, PlainRow(key, missing)));
            else for (ulong i = 0; i < missing; i++) rows.Add((InventoryBag, PlainRow(key, 1)));
        }
        AddRows(rows, patches, verify: (candidate, layout, _) =>
        {
            var after = Inventory.Read(candidate, layout, Guid.Empty, ["InventorySaveData"]).Where(i => i.Bag == InventoryBag).ToArray();
            if (after.Any(i => i.Slot >= limit) || after.DistinctBy(i => i.Slot).Count() != after.Length ||
                required.Any(p => after.Where(i => i.Key == p.Key).Sum(i => (decimal)i.Quantity) !=
                    Math.Max(p.Value, held[p.Key].Sum(i => (decimal)i.Quantity))))
                throw new InvalidDataException(Pick("配方材料回读校验失败。", "Recipe material verification failed."));
        });
    }
}
