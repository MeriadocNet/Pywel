using CDSE.Core.Catalogs;
using static CDSE.Core.Saves.Lang;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    private static InvalidDataException BadWarehouse() => new(Pick("无法安全识别仓库记录。", "Unsupported warehouse record."));

    private static SaveField WarehouseList(byte[] data, ParcLayout layout) =>
        SaveRecords.Read(data, layout, "InventorySaveData").Fields.Named("_inventorylist");

    private static ushort[] WarehouseKeys(byte[] data, SaveField list)
    {
        var keys = list.Elements("InventoryElementSaveData").Select(row =>
            checked((ushort)row.ChildFields.Named("_inventoryKey").Scalar(data, "InventoryKey", 2))).ToArray();
        if (keys.Distinct().Count() != keys.Length) throw BadWarehouse();
        return keys;
    }
    internal ushort[] WarehouseKeys() => WarehouseKeys(blob, WarehouseList(blob, Layout));
    internal HashSet<ulong> WarehouseLinks() =>
        ObjectNumbers(["EquipmentSaveData", "MercenaryClanSaveData"], "_reserveItemNo", "_recoveryItemNo");

    // The game identifies inventories by their keys. An unused warehouse has an
    // InventoryElement, but its _itemList remains absent until the first deposit.
    internal void RegisterWarehouse(ushort key)
    {
        var list = WarehouseList(blob, Layout);
        var before = WarehouseKeys(blob, list);
        if (key is not (8 or 9 or 11 or 15 or 16 or 17 or 19 or 20 or 22 or 23 or 24)
            || key >= 22 && DlcContent.Hidden || before.Contains(key) || !before.Contains(InventoryBag)
            || !list.Present || list.MetaKind != 6 || blob[list.StartOffset] != 0
            || BitConverter.ToInt32(blob, list.StartOffset + 1) != before.Length || list.ListElements[^1].EndOffset != list.EndOffset)
            throw BadWarehouse();
        var record = new RecordLists.Nested("InventoryElementSaveData",
            new Dictionary<string, object> { ["_inventoryKey"] = Bytes(key, 2) });
        var candidate = RecordLists.RewriteRegions(blob, EditBuffer, [
            (list.StartOffset + 1, list.StartOffset + 5, _ => BitConverter.GetBytes(before.Length + 1)),
            (list.EndOffset, list.EndOffset, at => RecordLists.ObjectBytes(Layout, record, at))
        ]);
        Transact(candidate, ["InventorySaveData"], (layout, items) =>
        {
            var updated = WarehouseList(candidate, layout);
            if (!WarehouseKeys(candidate, updated).SequenceEqual(before.Append(key))
                || updated.ListElements[^1].ChildFields.Named("_itemList").Present || items.Count != Items.Count)
                throw BadWarehouse();
        });
    }

    // Editor validates the target's active game catalog, item groups and capacity first.
    internal void AddWarehouseRows(ushort bag, uint key, ulong quantity)
    {
        if (quantity is 0 or > MaxQuantity || ItemRules.Stack(key) == 0 || !ItemRules.Visible(key)) throw BadWarehouse();
        bool single = ItemRules.Stack(key) == 1;
        int count = single ? checked((int)quantity) : 1;
        if (count > ushort.MaxValue) throw BadWarehouse();
        var rows = Enumerable.Range(0, count).Select(_ => (bag, PlainRow(key, single ? 1UL : quantity))).ToArray();
        AddRows(rows, []);
    }

    // Preserve item records during transfer. Merge stackable items, and remove
    // the source entirely in the same transaction. A null target means deletion.
    internal void TransferWarehouseRow(InventoryItem item, ushort? destination, InventoryItem? merge)
    {
        ValidateSelection([item]);
        if (item.Source != ItemSource.Inventory || item.Bag == destination || merge != null &&
            (merge.Bag != destination || merge.Key != item.Key || ItemRules.Stack(item.Key) <= 1 ||
             merge.Source != ItemSource.Inventory || merge.Quantity > MaxQuantity || item.Quantity > MaxQuantity - merge.Quantity))
            throw BadWarehouse();
        if (merge != null) ValidateSelection([merge]);
        var list = Bag(item.Bag)?.ChildFields.Named("_itemList") ?? throw BadWarehouse();
        var rows = list.Elements("ItemSaveData");
        var source = rows.Single(r => r.StartOffset == item.RecordOffset);
        if (!list.Present || list.MetaKind != 6 || blob[list.StartOffset] != 0 ||
            BitConverter.ToInt32(blob, list.StartOffset + 1) != rows.Length || rows[^1].EndOffset != list.EndOffset)
            throw BadWarehouse();
        List<(int Start, int End, Func<int, byte[]> Encode)> regions = [
            (list.StartOffset + 1, list.StartOffset + 5, _ => BitConverter.GetBytes(rows.Length - 1)),
            (source.StartOffset, source.EndOffset, _ => [])
        ];
        if (merge != null)
            regions.Add((merge.QuantityOffset, merge.QuantityOffset + 8, _ => BitConverter.GetBytes(merge.Quantity + item.Quantity)));
        else if (destination.HasValue)
            regions.AddRange(AppendRegions(destination.Value, [Movable(source)]));
        var candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        Transact(candidate, ["InventorySaveData"], (_, after) =>
        {
            var expected = Items.Select(i => (i.Bag, i.Number, i.Key, i.Quantity)).ToList();
            expected.Remove((item.Bag, item.Number, item.Key, item.Quantity));
            if (merge != null)
            {
                expected.Remove((merge.Bag, merge.Number, merge.Key, merge.Quantity));
                expected.Add((merge.Bag, merge.Number, merge.Key, merge.Quantity + item.Quantity));
            }
            else if (destination.HasValue) expected.Add((destination.Value, item.Number, item.Key, item.Quantity));
            if (!expected.Order().SequenceEqual(after.Select(i => (i.Bag, i.Number, i.Key, i.Quantity)).Order()) ||
                after.Where(i => i.Source == ItemSource.Inventory && i.Bag == destination).GroupBy(i => i.Slot).Any(g => g.Count() > 1))
                throw BadWarehouse();
        });
    }
}
