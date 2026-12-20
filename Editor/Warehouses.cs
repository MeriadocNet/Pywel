using System.Globalization;
using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static class Warehouses
{
    sealed record Definition(int initial, int maximum, uint[] items);
    sealed record Layout(ushort bag, ulong stack, uint charges, bool cooldown);
    sealed record Entry(ushort Id, bool Present, int Initial, int Total, decimal Used,
        HashSet<uint> Allowed, Dictionary<uint, InventoryItem[]> Held)
    {
        public string Block => Id switch
        {
            10 => Pick("银行涉及投资记录，仅供查看。", "Bank deposits are tied to investments and are view-only."),
            18 => Pick("请从背包的收藏品目录添加。", "Use the collection catalog in Inventory."),
            _ => ""
        };
        public bool ReadOnly => Block.Length != 0;
        public bool Create => !Present && Id != 2 && !ReadOnly;
        public ulong Capacity(uint key, InventoryItem? stack = null)
        {
            var slots = Math.Max(0, Total - Used + (stack == null ? 0 : SaveDocument.RowSlots(stack)));
            return (ulong)Math.Min(SaveDocument.MaxQuantity, slots * Math.Min(SaveDocument.MaxQuantity, ItemRules.Stack(key)));
        }
    }

    static string Label(ushort bag) => bag switch
    {
        2 => Pick("随身背包", "Inventory"),
        8 => Pick("个人仓库", "Personal Storage"),
        9 => Pick("贸易仓库", "Trade Storage"),
        10 => Pick("银行", "Bank"),
        11 => Pick("饲料桶", "Feed Bin"),
        15 => Pick("衣橱", "Wardrobe"),
        16 => Pick("嘟嘟鸟冰箱", "Kuku Cooler"),
        17 => Pick("纪念品仓库", "Keepsake Storage"),
        18 => Pick("收藏品保管箱", "Collectibles Chest"),
        19 => Pick("采集物保管箱", "Gatherables Chest"),
        20 => Pick("鸟饲料槽", "Bird Feeder"),
        22 => Pick("沙马卡岛仓库", "Xamaca Island Storage"),
        23 => Pick("斯帕诺拉海岛仓库", "Spagnola Island Storage"),
        24 => Pick("德朗加岛仓库", "Drangar Island Storage"),
        _ => throw Invalid()
    };

    static InvalidOperationException Invalid() => new(Pick("请核对仓库、物品类型、数量和空位。", "Check the warehouse, item type, quantity and free slots."));
    static ushort Bag(JsonElement a, string field) => a.GetProperty(field).TryGetUInt16(out var id) ? id : throw Invalid();

    sealed class View
    {
        public readonly Dictionary<ushort, Entry> Bags = [];
        readonly HashSet<ulong> reserved;
        readonly HashSet<ulong> repeated;

        public View(SaveDocument d, string home)
        {
            T Load<T>(string file) => JsonSerializer.Deserialize<T>(File.ReadAllBytes(Path.Combine(home, "catalog", file + ".json"))) ?? throw Invalid();
            var types = Load<Dictionary<ushort, Definition>>("warehouses");
            var layouts = Load<Dictionary<uint, Layout>>("item-layouts");
            var present = d.WarehouseKeys().ToHashSet();
            reserved = d.WarehouseLinks();
            repeated = d.Items.GroupBy(i => i.Number).Where(g => g.Count() != 1).Select(g => g.Key).ToHashSet();
            foreach (var (bag, type) in types)
            {
                if (DlcContent.Hidden && bag >= 22) continue;
                if (type.initial < 1 || type.maximum < type.initial || type.maximum > 10000) throw Invalid();
                bool Compatible(uint key)
                {
                    if (!layouts.TryGetValue(key, out var l) || !ItemRules.Visible(key) || l.charges != 1 || l.cooldown ||
                        l.stack == 0 || l.stack != ItemRules.Stack(key)) return false;
                    if (bag is 2 or 8 && l.bag == 4 && ItemRules.Reward(key) != null) return ItemRules.CanAdd(key);
                    return bag == 9 ? l.bag == 9 : l.bag == 2 && ItemRules.CanAdd(key);
                }
                // Mirror the Inventory picker for edition bonuses tagged as special items.
                var candidates = bag is 2 or 8
                    ? type.items.Concat(layouts.Keys.Where(k => ItemRules.Reward(k) != null)) : type.items;
                var held = d.Items.Where(i => i.Source == ItemSource.Inventory && i.Bag == bag).ToArray();
                int total = bag == 2 ? d.BagSpace().Total : type.maximum;
                Bags.Add(bag, new(bag, present.Contains(bag), type.initial, total, held.Sum(SaveDocument.RowSlots),
                    candidates.Where(Compatible).ToHashSet(), held.GroupBy(i => i.Key).ToDictionary(g => g.Key, g => g.ToArray())));
            }
        }

        public string Protected(Entry bag, InventoryItem i)
        {
            if (bag.ReadOnly) return bag.Block;
            if (!bag.Allowed.Contains(i.Key) || i.HoldsContents || i.Number is 0 or ulong.MaxValue ||
                repeated.Contains(i.Number) || ItemRules.Stack(i.Key) > 1 && bag.Held[i.Key].Length != 1)
                return Pick("专用物品、内含物或编号冲突，仅供查看。", "Special item, nested contents or ambiguous ID. View only.");
            if (reserved.Contains(i.Number)) return Pick("请先在游戏内解除快捷栏关联。", "Unbind this item from shortcuts in game first.");
            return "";
        }

        public ulong Limit(Entry bag, uint key)
        {
            if (!bag.Present || bag.ReadOnly || !bag.Allowed.Contains(key)) return 0;
            if (ItemRules.Stack(key) == 1 || !bag.Held.TryGetValue(key, out var held)) return bag.Capacity(key);
            if (held is not [var existing] || Protected(bag, existing).Length > 0) return 0;
            var max = bag.Capacity(key, existing);
            return existing.Quantity >= max ? 0 : max - existing.Quantity;
        }

        public bool Accepts(Entry to, InventoryItem i)
        {
            if (to.Id == i.Bag || i.Quantity == 0 || i.Quantity > Limit(to, i.Key)) return false;
            if (ItemRules.Stack(i.Key) == 1) return i.Quantity == 1;
            if (!to.Held.TryGetValue(i.Key, out var existing)) return true;
            // Merging would discard individual attributes of one stack.
            return !i.HoldsStackState && !existing[0].HoldsStackState && !i.HoldsGearState && !existing[0].HoldsGearState &&
                i.Locked == existing[0].Locked;
        }
    }

    internal static object Read(SaveDocument d, string home)
    {
        var view = new View(d, home);
        var indices = d.Items.Select((i,index) => (i,index)).ToDictionary(e => e.i,e => e.index);
        var bags = view.Bags.Values.Select(b =>
        {
            var rows = b.Held.Values.SelectMany(items => items).OrderBy(i => i.Slot).Select(i =>
            {
                string note = view.Protected(b, i);
                bool editable = note.Length == 0;
                ushort[] targets = editable ? view.Bags.Values.Where(to => view.Accepts(to, i)).Select(to => to.Id).ToArray() : [];
                return new
                {
                    index = indices[i], key = i.Key, number = i.Number.ToString(CultureInfo.InvariantCulture), slot = i.Slot,
                    quantity = i.Quantity.ToString(CultureInfo.InvariantCulture), max = ItemRules.Stack(i.Key) <= 1 ? 1 : b.Capacity(i.Key, i),
                    canMove = targets.Length > 0, canEdit = editable && ItemRules.Stack(i.Key) > 1,
                    canDelete = editable && !i.Locked, targets, note
                };
            }).ToArray();
            uint[] choices = b.Present && !b.ReadOnly ? b.Allowed.Order().ToArray() : [];
            return new
            {
                bag = b.Id, label = Label(b.Id), present = b.Present, used = b.Used, initial = b.Initial, total = b.Total,
                readOnly = b.ReadOnly, blocked = b.Block, canCreate = b.Create, choices,
                limits = choices.ToDictionary(k => k, k => view.Limit(b, k)), rows
            };
        }).ToArray();
        return new { bags };
    }

    internal static void Edit(SaveDocument d, JsonElement a, string home)
    {
        var view = new View(d, home);
        if (!view.Bags.TryGetValue(Bag(a, "bag"), out var bag) || bag.ReadOnly) throw Invalid();
        string action = a.Str("action");
        if (action == "create")
        {
            if (!bag.Create) throw Invalid();
            d.RegisterWarehouse(bag.Id);
            return;
        }
        uint key = a.Key();
        if (!bag.Present || !bag.Allowed.Contains(key)) throw Invalid();
        if (action == "add")
        {
            uint value = a.Key("value");
            if (value == 0 || value > view.Limit(bag, key)) throw Invalid();
            if (ItemRules.Stack(key) > 1 && bag.Held.TryGetValue(key, out var existing))
                d.SetQuantity(existing[0], existing[0].Quantity + value);
            else d.AddWarehouseRows(bag.Id, key, value);
            return;
        }
        if (!ulong.TryParse(a.Str("number"), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) ||
            !bag.Held.TryGetValue(key, out var found) || found.SingleOrDefault(i => i.Number == id) is not { } item ||
            view.Protected(bag, item).Length > 0) throw Invalid();
        switch (action)
        {
            case "quantity":
                uint value = a.Key("value");
                if (ItemRules.Stack(key) <= 1 || value == 0 || value > bag.Capacity(key, item)) throw Invalid();
                d.SetQuantity(item, value);
                return;
            case "remove":
                if (item.Locked) throw Invalid();
                d.TransferWarehouseRow(item, null, null);
                return;
            case "move":
                if (!view.Bags.TryGetValue(Bag(a, "target"), out var to) || !view.Accepts(to, item)) throw Invalid();
                var merge = ItemRules.Stack(key) > 1 ? to.Held.GetValueOrDefault(key)?.Single() : null;
                d.TransferWarehouseRow(item, to.Id, merge);
                return;
            default: throw Invalid();
        }
    }
}
