using CDSE.Core.Catalogs;
using static CDSE.Core.Saves.Lang;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    // Apply a complete skill-granting outfit against a private copy. Half a set must
    // never reach the session if another piece won't fit or its source has changed.
    internal void ChangeCompanionSet(Action<SaveDocument> apply)
    {
        var staged = new SaveDocument(SourcePath, originalFile, blob.ToArray(), Layout, DamagedRows)
        {
            lobbyFile = this.lobbyFile,
            ItemPushTime = this.ItemPushTime
        };
        apply(staged);
        if (staged.Position == 0) return;
        Transact(staged.blob, ["InventorySaveData", "MercenaryClanSaveData"]);
    }

    internal bool CanMoveGear(InventoryItem item) => item.Number is not (0 or ulong.MaxValue) && item.Quantity == 1 &&
        !item.HoldsContents && ItemRules.Visible(item.Key) && Items.Count(i => i.Number == item.Number) == 1;

    // Caller resolves the character and compatible item keys. Move the original record,
    // including its dyes, charges, sockets and serial. Only a catalog creation gets a new ID.
    internal void ChangeWornItem(Companion? owner, int slot, ulong previous, uint key, ulong source, ushort bag,
        bool required, uint fallbackWeapon = 0)
    {
        static InvalidOperationException Invalid() => new(Pick("装备或槽位已变化，无法安全换装。", "The item or slot has changed. Refresh your equipment."));
        if (slot is < 0 or >= ushort.MaxValue || bag is not (InventoryBag or StorageBag) ||
            key == 0 && (required || source != 0 || previous == 0)) throw Invalid();
        if (key != 0) DlcContent.Refuse(DlcContent.Shared.Items.Contains(key));
        bool Worn(InventoryItem i) => owner == null ? i.Source == ItemSource.Equipment :
            i.Source == ItemSource.Mercenary && i.OwnerNumber == owner.Number && i.OwnerCharacter == owner.Key && i.OwnerSlot == "equipped";
        var old = Items.SingleOrDefault(i => Worn(i) && i.Slot == slot);
        if ((old?.Number ?? 0) != previous || old != null && !CanMoveGear(old)) throw Invalid();
        var next = source == 0 ? null : Items.SingleOrDefault(i => i.Source == ItemSource.Inventory && i.Bag == bag && i.Number == source);
        if (source != 0 && (next == null || next.Key != key || !CanMoveGear(next))) throw Invalid();
        var main = SaveRecords.Read(blob, Layout, "EquipmentSaveData").Fields;
        var character = owner == null ? null : CompanionRow(owner);
        var worn = character?.ChildFields.Named("_equipItemList") ?? main.Named("_list");
        var equipped = worn.Elements(owner == null ? "EquipSlotElementSaveData" : "ItemSaveData");
        SaveField Item(SaveField row) => owner == null ? row.ChildFields.Named("_item") : row;
        if (owner == null && equipped.Any(r => !Item(r).Present || r.ChildFields.Named("_occupiedSlotNo") is { Present: true } link &&
                (SlotOf(Item(r)) == (ulong)slot || link.Scalar(blob, link.TypeName, 2) == (ulong)slot))) throw Invalid();
        var match = equipped.SingleOrDefault(r => SlotOf(Item(r)) == (ulong)slot);
        if (old?.RecordOffset != (match == null ? (int?)null : Item(match).StartOffset)) throw Invalid();
        var list = Bag(bag)?.ChildFields.Named("_itemList") ?? throw Invalid();
        var rows = list.Elements("ItemSaveData");
        var incoming = next == null ? null : rows.Single(r => r.StartOffset == next.RecordOffset);
        var regions = new List<(int Start, int End, Func<int, byte[]> Encode)>();
        void Replace(SaveField f, RecordLists.Nested row) =>
            regions.Add((f.StartOffset, f.EndOffset, at => RecordLists.ObjectBytes(Layout, row, at)));
        void Count(SaveField f, int count)
        {
            if (f.MetaKind != 6 || !f.Present) throw Invalid();
            regions.Add((f.StartOffset + 1, f.StartOffset + 5, _ => BitConverter.GetBytes(count)));
        }
        ushort returnedSlot = 0;
        if (match != null)
        {
            var replaced = Movable(Item(match));
            if (incoming != null)
            {
                returnedSlot = next!.Slot;
                Replace(incoming, With(replaced, ("_slotNo", Bytes(returnedSlot, 2))));
            }
            else
            {
                Room(bag, 1);
                var used = rows.Select(SlotOf).ToHashSet();
                returnedSlot = checked((ushort)Enumerable.Range(0, SlotLimit(bag)).First(n => !used.Contains((ulong)n)));
                regions.AddRange(AppendRegions(bag, [replaced]));
            }
        }
        else if (incoming != null)
        {
            Count(list, rows.Length - 1);
            regions.Add((incoming.StartOffset, incoming.EndOffset, _ => []));
        }

        ulong number = key == 0 ? 0 : source != 0 ? source : NewNumbers(1)[0];
        if (key == 0)
        {
            Count(worn, equipped.Length - 1);
            regions.Add((match!.StartOffset, match.EndOffset, _ => []));
            if (owner == null && fallbackWeapon != 0)
            {
                var last = main.Named("_lastEquipSlotNameKey");
                if (!last.Present || last.MetaSize != 4) throw Invalid();
                regions.Add((last.StartOffset, last.EndOffset, _ => Bytes(fallbackWeapon, 4)));
            }
        }
        else
        {
            var gear = incoming == null
                ? With(NewGear(key, number, slot), ("_timeWhenPushItem", Bytes(ItemPushTime ?? (ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds(), 8)))
                : With(Movable(incoming), ("_slotNo", Bytes((ulong)slot, 2)));
            if (match != null) Replace(Item(match), gear);
            else if (!worn.Present && character != null) regions.AddRange(ListRegions(character, worn, [gear]));
            else
            {
                var record = owner != null ? gear : new RecordLists.Nested("EquipSlotElementSaveData", new Dictionary<string, object> { ["_item"] = gear });
                int offset = equipped.FirstOrDefault(r => SlotOf(Item(r)) > (ulong)slot)?.StartOffset ?? worn.EndOffset;
                Count(worn, equipped.Length + 1);
                regions.Add((offset, offset, at => RecordLists.ObjectBytes(Layout, record, at)));
            }
        }
        // Keep quick-use links pointing to the same physical item. No examples support
        // references into storage or across owners, so refuse those transitions.
        var linked = main.Named("_useItemSaveList").ListElements;
        var companions = MercenaryList(blob, Layout).Elements("MercenarySaveData");
        foreach (var refRow in linked.Concat(companions.SelectMany(c => c.ChildFields.Named("_useItemReserveSlotSaveList").ListElements)))
        {
            var fields = refRow.ChildFields;
            var id = fields.Named("_reserveItemNo");
            if (!id.Present) continue;
            ulong n = id.Scalar(blob, id.TypeName, 8);
            if (n == 0 || n != previous && n != source) continue;
            var move = n == previous ? old! : next!;
            if (owner != null || bag != InventoryBag || !linked.Contains(refRow))
                throw new InvalidOperationException(Pick("该物品已绑定快捷栏。请先解除绑定，或在当前角色和随身背包间换装。",
                    "This item is on a shortcut. Unbind it in game or move it between the active hero and Inventory."));
            var cache = fields.Named("_reserveItem");
            if (fields.Named("_itemKey").Scalar(blob, "ItemKey", 4) != move.Key ||
                cache.ChildFields.Named("_itemNo").Scalar(blob, "ItemNo", 8) != n ||
                cache.ChildFields.Named("_itemKey").Scalar(blob, "ItemKey", 4) != move.Key) throw Invalid();
            var values = Movable(refRow).Values.ToDictionary();
            var copy = ((RecordLists.Nested)values["_reserveItem"]).Values.ToDictionary();
            if (n == previous)
            {
                values["_inventoryType"] = Bytes(InventoryBag, 2);
                if (returnedSlot == 0) values.Remove("_inventorySlotNo");
                else values["_inventorySlotNo"] = Bytes(returnedSlot, 2);
                values["_equipSlotNo"] = Bytes(ushort.MaxValue, 2);
                copy.Remove("_slotNo");
            }
            else
            {
                values.Remove("_inventoryType");
                values["_inventorySlotNo"] = Bytes(ushort.MaxValue, 2);
                values["_equipSlotNo"] = copy["_slotNo"] = Bytes((ulong)slot, 2);
            }
            values["_reserveItem"] = new RecordLists.Nested("ItemSaveData", copy);
            Replace(refRow, new RecordLists.Nested(refRow.ChildTypeName, values));
        }
        var candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        Transact(candidate, ["InventorySaveData", owner == null ? "EquipmentSaveData" : "MercenaryClanSaveData"], (_, after) =>
        {
            var result = after.SingleOrDefault(i => Worn(i) && i.Slot == slot);
            bool returned = old == null || after.Any(i => i.Source == ItemSource.Inventory && i.Bag == bag &&
                i.Slot == returnedSlot && i.Number == previous && i.Key == old.Key && i.Quantity == 1);
            var original = Items.Select(i => (i.Number,i.Key,i.Quantity));
            if (key != 0 && source == 0) original = original.Append((number, key, 1UL));
            if (!returned || (result?.Number ?? 0) != number || (result?.Key ?? 0) != key ||
                !original.Order().SequenceEqual(after.Select(i => (i.Number,i.Key,i.Quantity)).Order()) ||
                after.Where(i => i.Source == ItemSource.Inventory && i.Bag == bag).GroupBy(i => i.Slot).Any(g => g.Count() > 1))
                throw Invalid();
        });
    }
}
