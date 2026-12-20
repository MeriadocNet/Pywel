using System.Globalization;
using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static class VehicleCargo
{
    sealed record Good(byte kind, uint max);
    sealed record Catalog(Dictionary<uint,int> capacity, Dictionary<uint,Good> goods);
    static string Id(ulong value) => value.ToString(CultureInfo.InvariantCulture);
    static InvalidOperationException Invalid() => new(Pick("货物、载具或目标仓库已变更，或不支持该操作。",
        "The cargo, vehicle or destination has changed or does not support this action."));

    static Catalog Load(string home)
    {
        var data = JsonSerializer.Deserialize<Catalog>(File.ReadAllBytes(Path.Combine(home, "catalog", "cargo.json")))
            ?? throw Invalid();
        foreach (var (key, good) in data.goods)
            if (good.kind is not (16 or 61 or 62) || good.max is 0 or > 999999999 || good.max != ItemRules.Stack(key) ||
                !ItemRules.Visible(key) || good.kind != 61 && !ItemRules.CanAdd(key))
                data.goods.Remove(key);
        return data;
    }

    static string Block(Companion c, int capacity)
    {
        if (DlcContent.Hidden && (c.Group == "ship" || DlcContent.Shared.Characters.Contains(c.Key)))
            return Pick("船只或扩展载具需要启用未知征途。", "Enable Charting the Unknown to edit this vehicle.");
        if (c.Group is not ("ship" or "wagon") || capacity < 1 || capacity > (c.Group == "wagon" ? 12 : 36))
            return Pick("无法识别该载具的货舱容量。", "The cargo capacity for this vehicle is unknown.");
        return "";
    }

    static string BlockItem(InventoryItem item, Good? good, HashSet<ulong> linked)
    {
        if (good == null) return Pick("当前模式不支持此货物。", "This cargo is not supported in the current mode.");
        if (item.HoldsContents || item.HoldsGearState || item.Quantity == 0 ||
            item.Number == 0 || (item.Number == ulong.MaxValue ? item.Source != ItemSource.Mercenary || good.kind != 16 : linked.Contains(item.Number)))
            return Pick("货物含嵌套物品或存在其他引用，仅供查看。", "Linked or nested cargo is view-only.");
        return "";
    }

    static ushort[] Bags(Good? good, HashSet<ushort> available)
    {
        if (good == null) return [];
        ushort[] targets = good.kind == 61 ? [9] : [2,8];
        return targets.Where(available.Contains).ToArray();
    }

    static bool Carries(Companion c, InventoryItem i) => i.Source == ItemSource.Mercenary && i.OwnerSlot == "carried" &&
        i.OwnerNumber == c.Number && i.OwnerCharacter == c.Key;

    internal static object Read(SaveDocument d, string home)
    {
        var catalog = Load(home);
        var incoming = d.Layout.Blocks.Any(b => b.Name == "MercenaryClanSaveData")
            ? d.ReadCompanions().Where(c => c.Group is "wagon" or "ship").ToArray() : [];
        var available = d.CargoBags();
        var references = d.CargoReferences();
        var indexed = d.Items.Select((item,index) => (item,index)).ToArray();
        var vehicles = incoming.Select(c =>
        {
            int capacity = catalog.capacity.GetValueOrDefault(c.Key);
            string blocked = Block(c, capacity);
            var cargo = indexed.Where(p => Carries(c,p.item)).OrderBy(p => p.item.Slot).ToArray();
            decimal used = cargo.Sum(p => SaveDocument.RowSlots(p.item));
            var items = cargo.Select(p =>
            {
                var i = p.item;
                var good = catalog.goods.GetValueOrDefault(i.Key);
                var reason = BlockItem(i, good, references);
                if (i.Number == ulong.MaxValue && cargo.Count(q => q.item.Number == i.Number && q.item.Key == i.Key && q.item.Slot == i.Slot) != 1)
                    reason = Pick("同一栏位有多个无编号货物。", "Multiple unnumbered items share this slot.");
                decimal room = Math.Max(0,capacity - used + SaveDocument.RowSlots(i));
                uint max = good == null ? 0 : (uint)Math.Min(999999999,good.max == 1 ? 1 : room * good.max);
                return new { p.index, key = i.Key, number = Id(i.Number), slot = i.Slot, value = Id(i.Quantity),
                    max, blocked = reason, targets = Bags(good, available) };
            }).ToArray();
            // A full hold may still have room in a partial stack. Every
            // transfer is limited to one stack, even with more slots free.
            uint Limit(uint key, uint stack)
            {
                if (blocked != "") return 0;
                var current = items.Where(i => i.key == key).Take(2).ToArray();
                if (stack == 1 || current.Length == 0) return used < capacity ? stack : 0;
                if (current is not [var row] || row.blocked != "") return 0;
                ulong quantity = d.Items[row.index].Quantity;
                return quantity >= row.max ? 0 : (uint)Math.Min(stack, row.max - quantity);
            }
            var limits = catalog.goods.ToDictionary(p => p.Key, p => Limit(p.Key, p.Value.max));
            return new { key = c.Key, number = Id(c.Number), used, capacity, blocked, items, limits };
        }).ToArray();
        var sources = indexed.Where(p => p.item.Source == ItemSource.Inventory &&
            catalog.goods.TryGetValue(p.item.Key, out var good) && Bags(good,available).Contains(p.item.Bag) &&
            BlockItem(p.item, good, references) == "").Select(p => new { p.index, key = p.item.Key, number = Id(p.item.Number),
                bag = p.item.Bag, slot = p.item.Slot, value = Id(p.item.Quantity) }).ToArray();
        return new { vehicles, sources, choices = catalog.goods.Keys.Order().ToArray(),
            limits = catalog.goods.ToDictionary(p => p.Key, p => p.Value.max) };
    }

    internal static void Edit(SaveDocument d, JsonElement a, string home)
    {
        static ulong Number(string s) => ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out ulong v) && v > 0 ? v : throw Invalid();
        var catalog = Load(home);
        var id = Number(a.Str("number"));
        var vehicle = d.ReadCompanions().SingleOrDefault(c => c.Number == id && c.Key == a.Key()) ?? throw Invalid();
        int capacity = catalog.capacity.GetValueOrDefault(vehicle.Key);
        var note = Block(vehicle, capacity);
        if (note != "") throw new InvalidOperationException(note);
        uint key = a.Key("item");
        if (!catalog.goods.TryGetValue(key, out var good)) throw Invalid();
        var action = a.Str("action");
        if (action is not ("load" or "unload" or "add" or "quantity" or "delete")) throw Invalid();
        ushort bag = 0;
        if (action is "load" or "unload")
        {
            if (!a.GetProperty("bag").TryGetUInt16(out bag) || !Bags(good,d.CargoBags()).Contains(bag)) throw Invalid();
        }
        InventoryItem? source = null;
        if (action != "add")
        {
            var serial = Number(a.Str("source"));
            var matches = d.Items.Where(i => i.Number == serial && i.Key == key &&
                (action == "load" ? i.Source == ItemSource.Inventory && i.Bag == bag : Carries(vehicle,i)));
            if (action != "load" && a.TryGetProperty("slot", out var slot))
            {
                if (!slot.TryGetUInt16(out var position)) throw Invalid();
                matches = matches.Where(i => i.Slot == position);
            }
            else if (serial == ulong.MaxValue) throw Invalid();
            if (matches.Take(2).ToArray() is not [var selected]) throw Invalid();
            source = selected;
            string reason = BlockItem(selected,good,d.CargoReferences());
            if (reason != "") throw new InvalidOperationException(reason);
        }
        ulong value = action is "add" or "quantity" || action == "load" && a.TryGetProperty("value", out _)
            ? a.Key("value") : source!.Quantity;
        if (value == 0 || (action is "add" or "load" && value > good.max) ||
            action == "load" && value > source!.Quantity ||
            action == "quantity" && (value > 999999999 || good.max == 1 && value != 1)) throw Invalid();
        d.ChangeVehicleCargo(vehicle,capacity,action,key,source,bag,value);
    }
}
