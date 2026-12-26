using System.Globalization;
using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class Session
{
    sealed record Seat(int slot, uint group, bool required, ushort link, uint[] items, uint[]? npc = null);
    sealed record Hero(uint Key, Companion? Companion)
    {
        public string Number => Companion?.Number.ToString(CultureInfo.InvariantCulture) ?? "";
        public bool Wears(InventoryItem i) => Companion == null ? i.Source == ItemSource.Equipment :
            i.Source == ItemSource.Mercenary && i.OwnerCharacter == Key && i.OwnerNumber == Companion.Number && i.OwnerSlot == "equipped";
    }

    static Hero[] Heroes(SaveDocument d)
    {
        uint active = Number(d, Fields(d, "CharacterStatusSaveData").Named("_characterKey"));
        var roster = new List<Hero>();
        if (active is 1 or 4 or 6) roster.Add(new(active, null));
        if (d.Layout.Blocks.Any(b => b.Name == "MercenaryClanSaveData"))
            roster.AddRange(d.ReadCompanions().Where(c => c.Key is 1 or 4 or 6 && c.Key != active && c.Group == "playable")
                .Select(c => new Hero(c.Key, c)));
        return roster.ToArray();
    }

    static string SeatName(Seat s)
    {
        string[] zh = ["主手","副手","远程","头部","盔甲","手套","鞋子","耳环 I","耳环 II","项链","戒指 I","戒指 II",
            "匕首","双手武器","工具","提灯","披风","眼镜","面罩","背部","手镯","隐藏装备"];
        string[] en = ["Main hand","Off hand","Ranged","Head","Armor","Gloves","Boots","Earring I","Earring II","Necklace","Ring I","Ring II",
            "Dagger","Two-handed","Tool","Lantern","Cloak","Eyewear","Mask","Back","Bracelet","Hidden gear"];
        if (s.link <= 2) return Pick("备用 · " + zh[s.link], "Reserve · " + en[s.link]);
        return Pick(zh[s.slot], en[s.slot]);
    }

    Dictionary<uint,Seat[]>? heroSeats;
    Seat[] SlotsForHero(uint hero)
    {
        heroSeats ??= JsonSerializer.Deserialize<Dictionary<uint,Seat[]>>(
            File.ReadAllBytes(Path.Combine(home, "catalog", "equipment-slots.json"))) ?? throw new InvalidDataException();
        if (!heroSeats.TryGetValue(hero, out var slots) || slots.Length != (hero == 6 ? 24 : 25) ||
            slots.Where((s, i) => s.slot != i || s.items == null || (i < 22 ? s.link != ushort.MaxValue : s.link > 2)).Any())
            throw new InvalidDataException(Pick("请重新生成角色装备目录。", "Rebuild the equipment catalog."));
        return slots;
    }

    static HashSet<int> Occupied(SaveDocument doc)
    {
        var result = new HashSet<int>();
        foreach (var row in Fields(doc,"EquipmentSaveData").Named("_list").Elements("EquipSlotElementSaveData"))
        {
            var link = row.ChildFields.Named("_occupiedSlotNo");
            if (!link.Present) continue;
            result.Add((int)Number(doc,link));
            var item = row.ChildFields.Named("_item");
            if (item.Present) result.Add((int)Number(doc,item.ChildFields.Named("_slotNo")));
        }
        return result;
    }

    static string? LockedSlot(SaveDocument d, Seat s, InventoryItem? worn, HashSet<int> occupied)
    {
        if (s.slot >= 20) return Pick("剧情、隐藏及备用栏位由游戏管理，仅供查看。",
            "Story, hidden and reserve slots are managed by the game and are view-only.");
        if (occupied.Contains(s.slot)) return Pick("此栏位有联动占用，请先在游戏内解除。", "This slot is linked. Free it in game first.");
        if (worn != null && !d.CanMoveGear(worn)) return Pick("装备被多处引用或在当前模式下不可用。", "This item is shared or unavailable in the current mode.");
        return null;
    }

    bool FitsHero(Seat seat, uint key) => key != 0 && ItemRules.Visible(key) && ItemRules.Stack(key) == 1 &&
        ItemsForMode().ContainsKey(key) && Array.BinarySearch(seat.items, key) >= 0;

    // An opt-in swap can use a peer's same slot, never a different body
    // part, vehicle slot or a tag inferred solely from a character's outfit.
    uint[] CrossGear(Seat seat)
    {
        if (seat.slot is < 0 or >= 20) return [];
        return new uint[] { 1, 4, 6 }.Select(hero => SlotsForHero(hero)[seat.slot])
            .SelectMany(other => other.items).Except(seat.items).Where(key =>
                key != 0 && ItemRules.Visible(key) && ItemRules.Stack(key) == 1 &&
                ItemsForMode().GetValueOrDefault(key) == "normal").Order().ToArray();
    }

    // NPC-only pieces can lack a playable mesh or carry a damaged-item
    // flag. Never mix them with ordinary choices or cross-hero equipment.
    uint[] TrialClothes(Seat s) => s.slot is >= 3 and <= 6 or >= 16 and <= 19
        ? (s.npc ?? []).Where(k => k != 0 && ItemRules.Visible(k) && ItemRules.Stack(k) == 1 &&
            ItemsForMode().GetValueOrDefault(k) is "normal" or "experimental").ToArray() : [];

    object ReadEquipment(SaveDocument d)
    {
        var indices = d.Items.Select((i,index)=>(i,index)).ToDictionary(x=>x.i,x=>x.index);
        object Entry(InventoryItem i) => new { key = i.Key, number = i.Number.ToString(CultureInfo.InvariantCulture),
            bag = i.Bag, index = indices[i], enchantLevel = i.EnchantLevel };
        var available = d.Items.Where(i => i.Source == ItemSource.Inventory && i.Bag is 2 or 8 && d.CanMoveGear(i)).ToArray();
        return Heroes(d).Select(hero =>
        {
            var worn = d.Items.Where(hero.Wears).ToDictionary(i=>(int)i.Slot);
            HashSet<int> occupied = hero.Companion == null ? Occupied(d) : [];
            var slots = SlotsForHero(hero.Key).Select(s =>
            {
                var current = worn.GetValueOrDefault(s.slot);
                var note = LockedSlot(d, s, current, occupied);
                var cross = CrossGear(s);
                var npc = TrialClothes(s);
                return new {
                    s.slot, label = SeatName(s), s.required, readOnly = note != null, note,
                    item = current == null ? null : Entry(current),
                    npcWorn = current != null && npc.Contains(current.Key),
                    npcChoices = note != null ? [] : npc.Where(k => k != current?.Key).ToArray(),
                    npcOwned = note != null ? [] : available.Where(i => npc.Contains(i.Key)).Select(Entry).ToArray(),
                    crossWorn = current != null && cross.Contains(current.Key),
                    crossChoices = note != null ? [] : cross.Where(k => k != current?.Key).ToArray(),
                    crossOwned = note != null ? [] : available.Where(i => cross.Contains(i.Key)).Select(Entry).ToArray(),
                    owned = note != null ? [] : available.Where(i=>FitsHero(s,i.Key)).Select(Entry).ToArray(),
                    choices = note != null ? [] : s.items.Where(k=>k != current?.Key && FitsHero(s,k) && ItemsForMode()[k] == "normal").ToArray()
                };
            }).ToArray();
            return new { key = hero.Key, number = hero.Number, group = "hero", main = hero.Companion == null, slots };
        }).ToArray();
    }

    void Wear(SaveDocument d, JsonElement a)
    {
        static InvalidOperationException Invalid() => new(Pick("该装备不适用，或原栏位已有变化。", "Incompatible item or stale slot selection."));
        static ulong Serial(string text) => text == "" ? 0 :
            ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : throw Invalid();
        var hero = Heroes(d).SingleOrDefault(h=>h.Key == a.Key() && h.Number == a.Str("number")) ?? throw Invalid();
        var slots = SlotsForHero(hero.Key);
        var seat = slots.ElementAtOrDefault(a.Int("slot")) ?? throw Invalid();
        var worn = d.Items.Where(hero.Wears).ToDictionary(i=>(int)i.Slot);
        var current = worn.GetValueOrDefault(seat.slot);
        var note = LockedSlot(d, seat, current, hero.Companion == null ? Occupied(d) : []);
        if (note != null) throw new InvalidOperationException(note);
        ulong previous = Serial(a.Str("previous")), source = Serial(a.Str("source"));
        uint key = a.Key("item");
        bool cross = a.TryGetProperty("crossHero", out var flag) && flag.ValueKind == JsonValueKind.True;
        bool npc = a.TryGetProperty("npcTrial", out var trial) && trial.ValueKind == JsonValueKind.True;
        if (npc && cross) throw Invalid();
        bool accepted = npc ? TrialClothes(seat).Contains(key) :
            cross ? CrossGear(seat).Contains(key) : key == 0 || FitsHero(seat, key);
        if (!a.GetProperty("bag").TryGetUInt16(out var bag) || bag is not (2 or 8) || (current?.Number ?? 0) != previous ||
            !accepted || (key == 0 ? source != 0 || current == null || seat.required :
             source == 0 && (!npc && ItemsForMode()[key] != "normal" || current?.Key == key))) throw Invalid();
        uint fallback = 0;
        if (key == 0 && hero.Companion == null && seat.group != 0 &&
            Number(d,Fields(d,"EquipmentSaveData").Named("_lastEquipSlotNameKey")) == seat.group &&
            !slots.Any(s=>s.slot != seat.slot && s.group == seat.group && worn.ContainsKey(s.slot)))
        {
            if (!worn.ContainsKey(0) || slots[0].group == 0) throw Invalid();
            fallback = slots[0].group;
        }
        d.ChangeWornItem(hero.Companion, seat.slot, previous, key, source, bag, seat.required, fallback);
    }
}
