using CDSE.Core.Catalogs;
using static CDSE.Core.Saves.Lang;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    internal HashSet<ushort> CargoBags() =>
        new ushort[] { InventoryBag, StorageBag, 9 }.Where(b => Bag(b) != null).ToHashSet();

    internal HashSet<ulong> CargoReferences()
    {
        var links = ObjectNumbers(["EquipmentSaveData", "MercenaryClanSaveData"], "_reserveItemNo", "_recoveryItemNo");
        links.UnionWith(Items.GroupBy(i => i.Number).Where(g => g.Count() > 1).Select(g => g.Key));
        return links;
    }

    // Preserve every unrelated item including other vehicles of the same model.
    readonly record struct CargoEntry(ItemSource Source, ushort Bag, ulong Owner, string Place,
        ushort Slot, ulong Number, uint Key, ulong Quantity)
    {
        internal static CargoEntry Of(InventoryItem i) =>
            new(i.Source,i.Bag,i.OwnerNumber,i.OwnerSlot,i.Slot,i.Number,i.Key,i.Quantity);
    }

    internal void ChangeVehicleCargo(Companion vehicle, int capacity, string action, uint key, InventoryItem? source,
        ushort bag, ulong amount)
    {
        static InvalidOperationException Rejected() =>
            new(Pick("无法安全移动货物，请检查堆叠、编号和来源。", "Check the cargo stack, item ID and source."));
        static InvalidOperationException Full() => new(Pick("货舱空位不足。", "Not enough cargo space."));
        bool Cargo(InventoryItem i) => i.Source == ItemSource.Mercenary && i.OwnerNumber == vehicle.Number &&
            i.OwnerCharacter == vehicle.Key && i.OwnerSlot == "carried";
        bool Container(InventoryItem i) => i.Source == ItemSource.Inventory && i.Bag == bag;
        bool intoCargo = action is "add" or "load", unload = action == "unload";
        var cargo = Items.Where(Cargo).ToArray();
        var stock = Items.Where(Container).ToArray();
        var owner = CompanionRow(vehicle);
        var list = owner.ChildFields.Named("_inventoryItemList");
        var rows = list.Elements("ItemSaveData");
        if (rows.Length != cargo.Length || (source != null && (source.Snapshot != snapshot || source.Key != key ||
            (action == "load" ? !Container(source) : !Cargo(source))))) throw Rejected();
        var expected = Items.Select(CargoEntry.Of).ToList();
        var regions = new List<(int Start, int End, Func<int, byte[]> Encode)>();
        var stacks = ItemRules.Stack(key) > 1;
        void Quantity(InventoryItem item, ulong quantity)
        {
            if (quantity == 0 || quantity > MaxQuantity || !stacks && quantity != 1) throw Rejected();
            expected.Remove(CargoEntry.Of(item));
            expected.Add(CargoEntry.Of(item) with { Quantity = quantity });
            regions.Add((item.QuantityOffset, item.QuantityOffset + 8, _ => Bytes(quantity,8)));
        }

        if (action == "quantity")
        {
            if (source!.Quantity == amount) return;
            if (cargo.Sum(RowSlots) - RowSlots(source) + SlotsFor(key,amount) > capacity) throw Full();
            Quantity(source, amount);
        }
        else
        {
            // The game's bags store one row per stackable key, even when the
            // quantity uses multiple inventory slots. Merge into that exact row.
            var destination = intoCargo ? cargo : stock;
            var existing = stacks && action != "delete" ? destination.Where(i => i.Key == key).ToArray() : [];
            if (existing.Length > 1) throw Rejected();
            var merge = existing.SingleOrDefault();
            ulong total = amount;
            if (merge != null)
            {
                if (source != null && (source.HoldsStackState || merge.HoldsStackState || source.Locked != merge.Locked))
                    throw new InvalidOperationException(Pick("价格、转换或锁定状态不兼容，无法合并这两组货物。",
                        "Cannot merge cargo with pricing, conversion data or different lock states."));
                if (merge.HoldsContents || merge.HoldsGearState || merge.Quantity > MaxQuantity ||
                    amount > MaxQuantity - merge.Quantity || merge.Number != ulong.MaxValue && CargoReferences().Contains(merge.Number))
                    throw Rejected();
                total += merge.Quantity;
            }
            int limit = intoCargo ? capacity : bag == 9 ? 240 : unload ? SlotLimit(bag) : 0;
            if (action != "delete" && destination.Sum(RowSlots) - (merge == null ? 0 : RowSlots(merge)) + SlotsFor(key,total) > limit)
            {
                if (intoCargo) throw Full();
                if (bag == 9) throw new InvalidOperationException(Pick("贸易仓库空位不足。","Not enough trade storage space."));
                throw NoSpace(bag);
            }
            bool split = action == "load" && source!.Quantity > amount;
            if (split && source!.HoldsStackState)
                throw new InvalidOperationException(Pick("此货物含价格或转换数据，请整组装载。",
                    "Load the whole stack to keep pricing and conversion data intact."));
            RecordLists.Nested? moving = null;
            if (source != null)
            {
                var container = action == "load" ? Bag(bag)! : owner;
                var from = action == "load" ? container.ChildFields.Named("_itemList") : list;
                var before = from.Elements("ItemSaveData");
                var row = before.Single(r => r.StartOffset == source.RecordOffset);
                if (action != "delete") moving = Movable(row);
                if (split) Quantity(source,source.Quantity - amount);
                else
                {
                    expected.Remove(CargoEntry.Of(source));
                    if (before.Length == 1)
                        regions.AddRange(ListRegions(container,from,[]));
                    else
                    {
                        if (!from.Present || from.MetaKind != 6 || blob[from.StartOffset] != 0 ||
                            BitConverter.ToInt32(blob,from.StartOffset+1) != before.Length) throw Rejected();
                        regions.Add((from.StartOffset+1,from.StartOffset+5,_ => BitConverter.GetBytes(before.Length-1)));
                        regions.Add((row.StartOffset,row.EndOffset,_ => []));
                    }
                }
            }
            if (merge != null) Quantity(merge,total);
            else if (action != "delete")
            {
                // Catches created by the crew may have no serial. A bag requires
                // a real number, so allocate one on landing, just as for splits.
                ulong serial = source == null || split || source.Number == ulong.MaxValue ? NewNumbers(1)[0] : source.Number;
                var taken = destination.Select(i => (int)i.Slot).ToHashSet();
                int at = Enumerable.Range(0,limit).FirstOrDefault(n => !taken.Contains(n),-1);
                if (at < 0) throw Rejected();
                ushort slot = (ushort)at;
                var placed = With(moving ?? PlainRow(key,amount), ("_itemNo", Bytes(serial,8)),
                    ("_stackCount",Bytes(amount,8)), ("_slotNo",Bytes(slot,2)),
                    ("_timeWhenPushItem", Bytes(ItemPushTime ?? (ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds(),8)));
                if (intoCargo)
                {
                    var retained = rows.Select(Movable).Append(placed)
                        .OrderBy(r => r.Values.TryGetValue("_slotNo",out var v) ? BitConverter.ToUInt16((byte[])v) : 0).ToArray();
                    regions.AddRange(ListRegions(owner,list,retained));
                    expected.Add(new(ItemSource.Mercenary,0,vehicle.Number,"carried",slot,serial,key,amount));
                }
                else
                {
                    regions.AddRange(AppendRegions(bag,[placed]));
                    expected.Add(new(ItemSource.Inventory,bag,0,"",slot,serial,key,amount));
                }
            }
        }

        byte[] candidate = RecordLists.RewriteRegions(blob,EditBuffer,regions);
        var companions = ReadCompanions();
        string[] changed = action is "load" or "unload" ? ["MercenaryClanSaveData","InventorySaveData"] : ["MercenaryClanSaveData"];
        Transact(candidate,changed,(layout,after) =>
        {
            var remaining = expected.GroupBy(i => i).ToDictionary(g => g.Key,g => g.Count());
            if (after.Count != expected.Count || after.Select(CargoEntry.Of).Any(row =>
                !remaining.ContainsKey(row) || --remaining[row] < 0) ||
                !CompanionRecords(candidate,layout).Select(p => p.Value).SequenceEqual(companions))
                throw new InvalidDataException(Pick("载具货物回读校验失败。", "Cargo verification failed."));
        });
    }
}
