using CDSE.Core.Catalogs;

namespace CDSE.Core.Saves;

// Null means leave this value alone, including when a later edit is replayed after an earlier one was undone.
internal sealed record ItemAttributes(ushort? Enchant = null, ushort? Endurance = null, ushort? Sharpness = null,
    bool? Locked = null, int? Unlocked = null, uint[]? Gems = null)
{
    internal void Validate(uint key)
    {
        if (!ItemRules.CanCustomize(key)) throw new InvalidOperationException(Lang.Pick("此物品不支持定制装备属性。", "This item does not support equipment customization."));
        if (Enchant is { } level && (ItemRules.Enchant(key) <= 0 || level > ItemRules.Enchant(key)))
            throw new InvalidOperationException(Lang.Pick("强化等级超出此装备的上限。", "Refinement exceeds the limit for this equipment."));
    }

    internal void Verify(InventoryItem item)
    {
        if (Enchant.HasValue && (item.EnchantLevel ?? 0) != Enchant ||
            Endurance.HasValue && Endurance != item.Endurance || Sharpness.HasValue && Sharpness != item.Sharpness ||
            Locked.HasValue && Locked != item.Locked ||
            Unlocked.HasValue && Unlocked != item.Sockets.Unlocked ||
            Gems != null && !item.Sockets.Slots.Take(item.Sockets.Unlocked).Select(s => s.Key).SequenceEqual(Gems))
            throw new InvalidDataException(Lang.Pick("装备属性写入校验失败。", "Equipment attribute verification failed."));
    }
}

public sealed partial class SaveDocument
{
    internal void AddCustomized(uint key, uint count, ushort bag, ItemAttributes attributes, bool experimental = false)
    {
        attributes.Validate(key);
        if (bag is not (InventoryBag or StorageBag) || bag == StorageBag && !HasPersonalStorage)
            throw new InvalidOperationException(Lang.Pick("此存档没有所选物品栏。", "This save has no such inventory."));
        if (!ItemRules.CanAddToBag(key, experimental) || count == 0) throw new InvalidOperationException(Lang.Pick("无法添加此装备或数量无效。", "Invalid equipment or quantity."));
        // Each piece is non-stackable. AddRows gives every copy its own slot, serial number and acquisition time.
        Room(bag, count);
        var row = CustomizeRow(PlainRow(key, 1), key, attributes, null);
        AddRows(Enumerable.Repeat((bag, row), checked((int)count)).ToArray(), [], verify: (raw, layout, numbers) =>
        {
            var assigned = numbers.ToHashSet();
            var written = Inventory.Read(raw, layout, Guid.NewGuid(), ["InventorySaveData"])
                .Where(i => assigned.Contains(i.Number)).ToDictionary(i => i.Number);
            foreach (ulong number in numbers)
            {
                var item = written[number];
                if (item.Bag != bag || item.Key != key || item.Quantity != 1) throw new InvalidDataException(Lang.Pick("新增装备校验失败。", "The new equipment failed verification."));
                attributes.Verify(item);
            }
        });
    }

    internal void Customize(InventoryItem item, ItemAttributes attributes)
    {
        ValidateSelection([item], requireStackEditable: false);
        attributes.Validate(item.Key);
        if (item.Number == ulong.MaxValue || item.Quantity != 1)
            throw new InvalidOperationException(Lang.Pick("无法安全识别单件装备。", "Cannot safely identify a single piece of equipment."));

        // A worn item can also occur in the inventory. Keep its physical copies in sync,
        // but never target a neighbour of the same model or a vendor's separate record.
        static bool PlayerGear(ItemSource source) => source is ItemSource.Inventory or ItemSource.Equipment;
        bool Same(InventoryItem i) => i.Number == item.Number && i.Key == item.Key &&
            (i.Source == item.Source || PlayerGear(item.Source) && PlayerGear(i.Source));
        var targets = Items.Where(Same).ToArray();
        if (targets.GroupBy(i => i.Source).Any(g => g.Count() > 1))
            throw new InvalidOperationException(Lang.Pick("装备编号重复，无法安全定位。", "Duplicate equipment ID. Cannot safely locate this item."));
        var regions = new List<(int Start, int End, Func<int, byte[]> Encode)>();
        foreach (var target in targets)
        {
            var records = SaveRecords.ItemReferences(blob, Layout, Inventory.ClassName(target.Source));
            var record = records[(item.Number, item.Key)].Single(r => r.StartOffset == target.RecordOffset);
            var row = CustomizeRow(Movable(record), item.Key, attributes, target.Sockets);
            regions.Add((record.StartOffset, record.EndOffset, start => RecordLists.ObjectBytes(Layout, row, start)));
        }
        var candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        Transact(candidate, targets.Select(t => Inventory.ClassName(t.Source)).ToArray(), (_, items) =>
        {
            var written = items.Where(Same).ToArray();
            if (written.Length != targets.Length || items.Count != Items.Count) throw new InvalidDataException(Lang.Pick("装备数量校验失败。", "Equipment count verification failed."));
            foreach (var updated in written) attributes.Verify(updated);
        });
    }

    private static RecordLists.Nested CustomizeRow(RecordLists.Nested row, uint key, ItemAttributes a, SocketState? before)
    {
        var fields = new Dictionary<string, object>(row.Values);
        void Set(string name, uint value, int size)
        {
            if (value == 0) fields.Remove(name);
            else fields[name] = Bytes(value, size);
        }
        if (a.Enchant is { } level) Set("_enchantLevel", level, 2);
        if (a.Endurance is { } durability) Set("_endurance", durability, 2);
        if (a.Sharpness is { } sharpness) Set("_sharpness", sharpness, 2);
        if (a.Locked is { } locked) Set("_isLocked", locked ? 1u : 0u, 1);
        if (a.Unlocked != null || a.Gems != null)
        {
            if (before?.Error != null || fields.GetValueOrDefault("_socketSaveDataList") is not RecordLists.Nested[] slots)
                throw new InvalidDataException(Lang.Pick("此装备的插槽记录不完整。", "Incomplete socket data for this equipment."));
            int count = a.Unlocked ?? before?.Unlocked ?? 0;
            int limit = Math.Min(ItemRules.Sockets(key), before?.Capacity ?? slots.Length);
            if (limit == 0 || count < 0 || count > limit || a.Gems != null && a.Gems.Length != count)
                throw new InvalidOperationException(Lang.Pick("开启的插槽数量或齿轮数量与装备不符。", "The number of open sockets or gears does not match this equipment."));
            // Only an explicit replacement list can clear filled sockets when closing them.
            if (before?.Slots.Skip(a.Gems == null ? count : before.Unlocked).Any(s => s.HasGem) == true)
                throw new InvalidOperationException(Lang.Pick("请先移除要关闭的插槽内的齿轮。", "Remove the Abyss Gear before closing its socket."));
            if (a.Unlocked != null) Set("_validSocketCount", (uint)count, 1);
            var updated = slots.ToArray();
            int replace = a.Gems == null ? 0 : Math.Max(count, before?.Unlocked ?? 0);
            for (int n = 0; n < replace; n++)
            {
                var old = before?.Slots[n];
                uint gem = n < count ? a.Gems![n] : 0;
                if (gem == (old?.Key ?? 0)) continue;
                if (gem != 0 && !ItemRules.CanInsert(key, gem))
                    throw new InvalidOperationException(Lang.Pick($"第 {n + 1} 个插槽的阿比斯齿轮与此装备不兼容。", $"The Abyss Gear in socket {n + 1} is incompatible with this equipment."));
                var values = new Dictionary<string, object>(slots[n].Values);
                if (gem == 0)
                {
                    values.Remove("_itemKey");
                    values.Remove("_currentEndurance");
                }
                else
                {
                    values["_itemKey"] = Bytes(gem, 4);
                    values["_currentEndurance"] = Bytes(old is { HasGem: true } ? old.Endurance : ushort.MaxValue, 2);
                }
                updated[n] = slots[n] with { Values = values };
            }
            fields["_socketSaveDataList"] = updated;
        }
        return row with { Values = fields };
    }
}
