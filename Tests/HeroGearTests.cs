using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using Pywel;

internal static class HeroGearTests
{
    sealed record Entry(uint key, string number, int index, int bag);
    sealed record Seat(int slot, bool required, bool readOnly, Entry? item, uint[] choices, Entry[] owned,
        uint[] crossChoices, Entry[] crossOwned, bool crossWorn, uint[] npcChoices, Entry[] npcOwned, bool npcWorn);
    sealed record Hero(uint key, string number, bool main, Seat[] slots)
    {
        public bool Wears(InventoryItem i) => main ? i.Source == ItemSource.Equipment :
            i.Source == ItemSource.Mercenary && i.OwnerCharacter == key && i.OwnerNumber.ToString() == number && i.OwnerSlot == "equipped";

        public object Wear(int slot, uint item = 0, int bag = 2, string source = "", bool crossHero = false, bool npcTrial = false) =>
            new { key, number, slot, previous = slots[slot].item?.number ?? "", item, source, bag, crossHero, npcTrial };
    }

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Hero equipment: " + detail);
    }

    public static void Run(string path, string home, string backupHome)
    {
        GameGuard.Running(path);
        var original = File.ReadAllBytes(path);
        var session = new Session(home, backupHome: backupHome);
        session.Open(path);
        SaveDocument Doc() => session.Active!.Main;
        Hero[] Read() => JsonSerializer.SerializeToElement(session.Read("equipment",
            JsonSerializer.SerializeToElement(new { }))).Deserialize<Hero[]>()!;
        Hero Active() => Read().Single(h => h.main);
        SaveDocument RoundTrip()
        {
            var bytes = SaveContainer.Encode(original, Doc().blob);
            var read = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
            Check(read.BlobSha256 == Doc().BlobSha256, "container roundtrip");
            return read;
        }
        void Change(string op, object? args = null)
        {
            var input = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
            input["revision"] = session.Revision;
            session.Change(op, JsonSerializer.SerializeToElement(input));
        }
        void Reject(object args)
        {
            var before = (session.Revision, Doc().BlobSha256);
            try { Change("wear", args); }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or ArgumentException)
            {
                Check(before == (session.Revision, Doc().BlobSha256), "rejected request modified the save or history");
                return;
            }
            throw new InvalidOperationException("Unexpected equipment change: " + args);
        }
        var roster = Read();
        var main = roster.Single(h => h.main);
        // An experimental action must be explicit, reversible and limited to one real body slot.
        foreach (var hero in roster)
        {
            foreach (var s in hero.slots)
            {
                Check(!s.choices.Intersect(s.crossChoices.Concat(s.npcChoices)).Any() &&
                    !s.crossChoices.Intersect(s.npcChoices).Any(), "overlapping native and trial candidates");
                if (s.readOnly) Check(s.crossChoices.Length + s.crossOwned.Length + s.npcChoices.Length + s.npcOwned.Length == 0,
                    "trial candidates exposed in a protected slot");
                Check(!DlcContent.Hidden || !s.crossChoices.Concat(s.npcChoices).Any(DlcContent.Shared.Items.Contains), "DLC trial leak");
            }
            var armorSeat = hero.slots[4];
            uint foreign = hero.key == 4 ? 1000524u : 1001532u;
            if (armorSeat.readOnly || armorSeat.item?.key == foreign) continue;
            Check(armorSeat.crossChoices.Contains(foreign) && !armorSeat.choices.Contains(foreign), "foreign model list");
            Reject(hero.Wear(4,foreign));
            Reject(hero.Wear(3,foreign,crossHero:true));
            Reject(hero.Wear(22,foreign,crossHero:true));
            Reject(hero.Wear(4,foreign,npcTrial:true));
            Reject(hero.Wear(4,foreign,crossHero:true,npcTrial:true));
            var start = Doc().BlobSha256;
            Change("wear",hero.Wear(4,foreign,crossHero:true));
            var swappedBody = RoundTrip();
            Check(swappedBody.Items.Single(i=>hero.Wears(i) && i.Slot==4).Key == foreign &&
                Read().Single(h=>h.key==hero.key).slots[4].crossWorn, "foreign model roundtrip");
            Change("undo");
            Check(Doc().BlobSha256 == start, "undo foreign model");
            Change("redo");
            Check(Doc().BlobSha256 == swappedBody.BlobSha256, "redo foreign model");
            session.Open(path);
        }
        const uint npc = 1000762;
        var body = main.slots[4];
        if (!body.readOnly && body.item?.key != npc)
        {
            Check(body.npcChoices.Contains(npc) && !body.choices.Contains(npc), "NPC-only costume");
            Reject(main.Wear(4,npc));
            Reject(main.Wear(4,npc,crossHero:true));
            Reject(main.Wear(5,npc,npcTrial:true));
            Reject(main.Wear(4,410011,npcTrial:true));
            var start = Doc().BlobSha256;
            Change("wear",main.Wear(4,npc,npcTrial:true));
            Check(RoundTrip().Items.Single(i=>main.Wears(i) && i.Slot==4).Key == npc &&
                Active().slots[4].npcWorn, "NPC-only readback");
            Change("historyToggle",new { index=0, enabled=false });
            Check(Doc().BlobSha256 == start,"disable NPC trial");
            Change("historyToggle",new { index=0, enabled=true });
            Check(Active().slots[4].npcWorn,"restore NPC trial");
            session.Open(path);

            foreach (bool trial in new[]{false,true})
            {
                uint key = trial ? npc : main.key == 4 ? 1000524u : 1001532u;
                var numbers = Doc().Items.Select(i=>i.Number).ToHashSet();
                Change("add",new { key, value=1, bag=8, experimental=trial });
                var storedItem = Doc().Items.Single(i=>i.Key==key && !numbers.Contains(i.Number));
                var seat = Active().slots[4];
                var source = storedItem.Number.ToString();
                Check((trial?seat.npcOwned:seat.crossOwned).Any(i=>i.number==source),"cross-slot existing piece");
                Reject(main.Wear(4,key,2,source,!trial,trial));
                Change("wear",main.Wear(4,key,8,source,!trial,trial));
                var result = RoundTrip();
                Check(result.Items.Single(i=>main.Wears(i) && i.Slot==4).Number == storedItem.Number, "source item serial");
                if (body.item!=null) Check(result.Items.Any(i=>i.Bag==8 && i.Slot==storedItem.Slot && i.Number.ToString()==body.item.number), "return previous item");
                session.Open(path);
            }
        }
        Console.WriteLine($"PASS cross-hero and NPC clothing, native guards, storage, history, readback (DLC {!DlcContent.Hidden})");
        if (!DlcContent.Hidden)
        {
            var before = Doc().BlobSha256;
            var seat = main.slots.First(s => !s.readOnly && s.choices.Any(DlcContent.Shared.Items.Contains));
            var key = seat.choices.First(DlcContent.Shared.Items.Contains);
            Change("wear", main.Wear(seat.slot, key));
            var after = RoundTrip();
            Check(after.Items.Single(i => main.Wears(i) && i.Slot == seat.slot).Key == key, "DLC replacement");
            if (seat.item != null)
                Check(after.Items.Any(i => i.Source == ItemSource.Inventory && i.Bag == 2 &&
                    i.Number.ToString() == seat.item.number && i.Key == seat.item.key), "DLC swap return");
            Change("undo");
            Check(Doc().BlobSha256 == before, "undo DLC gear");
            Console.WriteLine("PASS DLC hero gear creation, compressed readback and undo");
            return;
        }
        Check(main.number == "" && roster.All(h => h.main || h.number.Length > 0), "hero identifiers");
        foreach (var h in roster)
        {
            Check(h.slots.Select(s => s.slot).SequenceEqual(Enumerable.Range(0, h.key == 6 ? 24 : 25)), "slot mapping");
            Check(h.slots.Count(s => s.item != null) == Doc().Items.Count(h.Wears), "equipment count");
            foreach (var seat in h.slots)
            {
                if (seat.item is { } worn)
                {
                    var i = Doc().Items[worn.index];
                    Check(h.Wears(i) && i.Slot == seat.slot && i.Number.ToString() == worn.number && i.Key == worn.key, "equipped index");
                }
                foreach (var entry in seat.owned)
                {
                    var i = Doc().Items[entry.index];
                    Check(i.Source == ItemSource.Inventory && i.Bag is 2 or 8 && i.Bag == entry.bag &&
                        i.Number.ToString() == entry.number && i.Key == entry.key, "owned index");
                }
                Check(seat.choices.All(k => !DlcContent.Shared.Items.Contains(k)), "expansion gear in base mode");
            }
            Check(h.slots[0].required && h.slots.Skip(20).All(s => s.readOnly && s.choices.Length + s.owned.Length == 0), "protected slots");
            Reject(h.Wear(0));
            Reject(h.Wear(22, 1000578));
            uint wrongArmor = h.key == 4 ? 1000524u : 1001532u;
            uint wrongWeapon = h.key == 4 ? 1000578u : 200901u;
            Check(!h.slots[4].choices.Contains(wrongArmor) && !h.slots[0].choices.Contains(wrongWeapon), "body and weapon filters");
            Reject(h.Wear(4, wrongArmor));
            Reject(h.Wear(0, wrongWeapon));
            Reject(h.Wear(4, 1000521));
        }

        // Check all three body models even if this save has not unlocked a hero yet.
        using var catalog = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(home, "catalog", "equipment-slots.json")));
        foreach (var key in new[] { 1, 4, 6 })
        {
            bool Fits(int slot, uint item) => catalog.RootElement.GetProperty(key.ToString())[slot]
                .GetProperty("items").EnumerateArray().Any(v => v.GetUInt32() == item);
            Check(Fits(4, 1000524) == (key != 4) && Fits(4, 1001532) == (key == 4) &&
                Fits(3, 1000521) == (key == 1) && Fits(0, 200901) == (key == 4), $"model compatibility for {key}");
        }

        // Two independent creations must keep their serials when an earlier edit is disabled.
        var empty = main.slots.Where(s => s.slot is >= 7 and <= 11 && s.item == null && s.choices.Length > 0).Take(2).ToArray();
        if (empty.Length == 2)
        {
            var before = Doc().BlobSha256;
            var first = empty[0];
            var second = empty[1];
            Change("wear", main.Wear(first.slot, first.choices[0]));
            var after = Doc().BlobSha256;
            Check(before != after && JsonSerializer.SerializeToElement(session.Summary()).GetProperty("history").GetArrayLength() == 1, "one action");
            Change("undo");
            Check(Doc().BlobSha256 == before, "undo creation");
            Change("redo");
            Check(Doc().BlobSha256 == after, "redo creation");
            Reject(main.Wear(first.slot, first.choices[0]));
            Change("wear", main.Wear(second.slot, second.choices[0]));
            var both = Doc().BlobSha256;
            string serial = Active().slots[second.slot].item!.number;
            Change("historyToggle", new { index = 0, enabled = false });
            var replay = Active();
            Check(replay.slots[first.slot].item == null && replay.slots[second.slot].item!.number == serial, "independent replay");
            Change("historyToggle", new { index = 0, enabled = true });
            Check(RoundTrip().BlobSha256 == both, "restore both creations");
            session.Open(path);
        }

        // Swap in a customized storage item and verify the old piece uses the vacated inventory slot.
        var armor = roster.First(h => h.key is 1 or 6 && !h.slots[4].readOnly && h.slots[4].item != null);
        var old = armor.slots[4].item!;
        const uint armorKey = 9102, gem = 1001424;
        ulong number = Doc().GeneratedNumber()!.Value + 1;
        Change("add", new { key = armorKey, value = 1, bag = 8,
            attributes = new { enchant = 2, endurance = 56, sharpness = 40, locked = true, unlocked = 2, gems = new uint[] { gem, 0 } } });
        var stored = Doc().Items.Single(i => i.Number == number);
        var id = number.ToString();
        Check(Read().Single(h => h.number == armor.number).slots[4].owned.Any(i => i.number == id && i.bag == 8), "owned armor");
        Reject(armor.Wear(4, armorKey, 2, id));
        Reject(armor.Wear(4, armorKey, 8, old.number));
        Reject(armor.Wear(4, armorKey, 8, ulong.MaxValue.ToString()));
        Change("wear", armor.Wear(4, armorKey, 8, id));
        var swapped = RoundTrip();
        var moved = swapped.Items.Single(i => i.Number == number);
        Check(armor.Wears(moved) && moved.Slot == 4 && moved.Key == armorKey && moved.EnchantLevel == 2 &&
            moved.Endurance == 56 && moved.Sharpness == 40 && moved.Locked && moved.Sockets.Unlocked == 2 &&
            moved.Sockets.Slots[0].Key == gem, "preserve customized armor");
        var returned = swapped.Items.Single(i => i.Number.ToString() == old.number);
        Check(returned.Source == ItemSource.Inventory && returned.Bag == 8 && returned.Slot == stored.Slot && returned.Key == old.key, "storage swap");
        Reject(armor.Wear(4));
        session.Open(path);

        foreach (var h in roster.Where(h => !h.main))
        {
            var weapon = h.slots[0];
            if (weapon.item == null || weapon.readOnly || weapon.choices.Length == 0) continue;
            uint key = weapon.choices[0];
            Reject((h with { number = "" }).Wear(0, key, 8));
            Change("wear", h.Wear(0, key, 8));
            var replaced = RoundTrip();
            Check(replaced.Items.Single(i => h.Wears(i) && i.Slot == 0).Key == key &&
                replaced.Items.Single(i => i.Number.ToString() == weapon.item.number) is { Source: ItemSource.Inventory, Bag: 8 },
                "companion replacement");
            var hero = Read().Single(r => r.number == h.number);
            Change("wear", hero.Wear(0, weapon.item.key, 8, weapon.item.number));
            Check(RoundTrip().Items.Single(i => h.Wears(i) && i.Slot == 0).Number.ToString() == weapon.item.number, "companion swap");
            session.Open(path);
        }

        if (main.slots[3] is { readOnly: false, item: { } helmet })
        {
            var idBefore = ulong.Parse(helmet.number);
            var links = Shortcuts(Doc(), idBefore);
            if (links.Length > 0) Reject(main.Wear(3, bag: 8));
            Change("wear", main.Wear(3));
            var removed = RoundTrip();
            var loose = removed.Items.Single(i => i.Number == idBefore);
            Check(loose.Source == ItemSource.Inventory && loose.Bag == 2 && Active().slots[3].item == null, "unequip to backpack");
            Check(links.SequenceEqual(Shortcuts(removed, idBefore)), "shortcut lost on removal");
            Change("wear", Active().Wear(3, helmet.key, 2, helmet.number));
            var restored = RoundTrip();
            Check(restored.Items.Single(i => i.Number == idBefore) is { Source: ItemSource.Equipment, Slot: 3 } &&
                links.SequenceEqual(Shortcuts(restored, idBefore)), "restore helmet and shortcut");
        }
        Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "input changed on disk");
        Console.WriteLine("PASS hero equipment, model compatibility, inventory transfers, shortcuts and history");
    }

    static ulong[] Shortcuts(SaveDocument doc, ulong number)
    {
        ulong Value(SaveField[] fields, string name)
        {
            var f = fields.Named(name);
            return f.Present ? f.Scalar(doc.blob, f.TypeName, f.MetaSize) : 0;
        }
        var item = doc.Items.Single(i => i.Number == number);
        bool worn = item.Source == ItemSource.Equipment;
        var rows = SaveRecords.Read(doc.blob, doc.Layout, "EquipmentSaveData").Fields.Named("_useItemSaveList").ListElements;
        return rows.Select(r => r.ChildFields).Where(f => Value(f, "_reserveItemNo") == number).Select(f =>
        {
            var copy = f.Named("_reserveItem").ChildFields;
            Check(Value(f, "_itemKey") == item.Key && Value(copy, "_itemNo") == number && Value(copy, "_itemKey") == item.Key &&
                Value(f, "_inventoryType") == (worn ? 0UL : 2UL) && Value(f, "_inventorySlotNo") == (worn ? ushort.MaxValue : item.Slot) &&
                Value(f, "_equipSlotNo") == (worn ? item.Slot : ushort.MaxValue) && Value(copy, "_slotNo") == (worn ? item.Slot : 0UL),
                "shortcut target and cached item");
            return Value(f, "_useItemReserveSlotKey");
        }).ToArray();
    }
}
