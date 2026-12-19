using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using Pywel;

internal static class AnimalTests
{
    static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("Mount/pet test: " + message);
    }

    public static void Run(string path, string home, string backupHome)
    {
        GameGuard.Running(path);
        var session = new Session(home, backupHome: backupHome);
        session.Open(path);
        var original = File.ReadAllBytes(path);
        SaveDocument Doc() => session.Active!.Main;
        var initial = Doc().BlobSha256;
        var mounts = JsonSerializer.SerializeToElement(session.Read("animals", JsonSerializer.SerializeToElement(new {})));
        var horse = mounts.EnumerateArray().FirstOrDefault(c => c.Str("group") == "horse" && !c.GetProperty("readOnly").GetBoolean());
        if (horse.ValueKind == JsonValueKind.Undefined)
        {
            Console.WriteLine("SKIP mount edits: no registered horse.");
            return;
        }
        var number = horse.Str("number");
        var key = horse.Key();
        ulong id = ulong.Parse(number);
        void Change(object data, string op = "editAnimal")
        {
            var args = JsonSerializer.SerializeToNode(data)!.AsObject();
            args["revision"] = session.Revision;
            session.Change(op, JsonSerializer.SerializeToElement(args));
        }
        void Reject(object args)
        {
            var before = (Doc().BlobSha256, session.Revision);
            try { Change(args); }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
            {
                Check(before == (Doc().BlobSha256, session.Revision), "invalid edit changed save");
                return;
            }
            throw new InvalidOperationException("Unexpectedly accepted " + args);
        }
        SaveDocument RoundTrip()
        {
            var bytes = SaveContainer.Encode(original, Doc().blob);
            var copy = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
            Check(copy.BlobSha256 == Doc().BlobSha256, "roundtrip");
            return copy;
        }
        Reject(new { number, key, action = "stats", name = "bad", stats = new { hp = "-1" } });
        Reject(new { number, key, action = "stats", stats = new { exp = "9223372036854775808" } });
        Reject(new { number, key, action = "stats", stats = new { character = "1" } });
        Reject(new { number, key = key + 1, action = "stats", stats = new { hp = "10" } });
        Change(new { number, key, action = "stats", name = "烈风 · Gale", stats = new
            { level = "4", exp = "1001", hp = "341", mp = "21", skillPoints = "3" } });
        var changed = RoundTrip();
        var stats = changed.ReadCompanionDetails()[id];
        Check(stats is { Level: 4, Experience: 1001, Health: 341, Mana: 21, SkillPoints: 3 } &&
            changed.ReadCompanions().Single(c => c.Number == id).Name == "烈风 · Gale", "horse stats");
        Change(new { number, key, action = "stats", name = "", stats = new
            { level = "", exp = "", hp = "", mp = "", skillPoints = "" } });
        var reset = RoundTrip();
        Check(reset.ReadCompanionDetails()[id] is { Level: null, Experience: null, Health: null, Mana: null, SkillPoints: null } &&
            reset.ReadCompanions().Single(c => c.Number == id).Name == null, "reset optional fields");
        Change(new {}, "undo");
        Check(Doc().BlobSha256 == changed.BlobSha256, "one undo restores all stats");
        Change(new {}, "undo");
        Check(Doc().BlobSha256 == initial, "horse undo");

        var slots = horse.GetProperty("slots").EnumerateArray().ToArray();
        var saddle = slots.Single(s => s.Int("slot") == 2);
        Check(saddle.GetProperty("required").GetBoolean(), "required saddle");
        string Previous(JsonElement slot) => slot.GetProperty("item") is {ValueKind: JsonValueKind.Object} item ? item.Str("number") : "";
        Reject(new { number, key, action = "gear", slot = 2, previous = Previous(saddle), source = "", item = 0, bag = 8 });
        var armor = slots.Single(s => s.Int("slot") == 1);
        string previous = Previous(armor);
        uint first = armor.GetProperty("choices")[0].GetUInt32();
        uint second = armor.GetProperty("choices")[1].GetUInt32();
        object Gear(string prev, uint item, string source = "") => new { number, key, action = "gear", slot = 1, previous = prev, source, item, bag = 8 };
        Reject(Gear(previous, 1001422));
        Change(Gear(previous, first));
        InventoryItem Worn(SaveDocument d) => d.Items.Single(i => i.OwnerNumber == id && i.OwnerSlot == "equipped" && i.Slot == 1);
        var one = Worn(RoundTrip());
        Check(one.Key == first, "horse armor creation");
        Reject(Gear(previous, second));
        Change(Gear(one.Number.ToString(), second));
        var two = Worn(RoundTrip());
        Check(two.Key == second && Doc().Items.Any(i => i.Bag == 8 && i.Number == one.Number), "replaced armor returned");
        Change(Gear(two.Number.ToString(), first, one.Number.ToString()));
        Check(Worn(Doc()).Number == one.Number && Doc().Items.Any(i => i.Bag == 8 && i.Number == two.Number), "storage swap preserves serials");
        Change(new { number, key, action = "gear", slot = 1, previous = one.Number.ToString(), source = "", item = 0, bag = 2 });
        Check(RoundTrip().Items.Any(i => i.Bag == 2 && i.Number == one.Number), "unequip to inventory");
        for (int i = 0; i < 4; i++) Change(new {}, "undo");
        Check(Doc().BlobSha256 == initial, "undo gear");
        Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(original), "source was modified");
        Console.WriteLine("PASS horse name, five attributes, sparse fields, equipment creation, swapping, unequip, undo and readback");
        Pet(path, original, Doc(), home);
    }

    static void Pet(string path, byte[] original, SaveDocument seed, string home)
    {
        // A save with no pets lacks a pet spawn position. Simulate one on a separate in-memory
        // snapshot to let the normal AddPet path initialize a fresh, unequipped cat record.
        var raw = seed.blob.ToArray();
        if (!seed.CanAddPets)
        {
            var row = SaveRecords.Read(raw, seed.Layout, "MercenaryClanSaveData").Fields.Named("_mercenaryDataList")
                .Elements("MercenarySaveData").FirstOrDefault(r => r.ChildFields.Named("_spawnPosition").Present &&
                    r.ChildFields.Named("_spawnYaw").Present && r.ChildFields.Named("_spawnFieldInfoKey").Present);
            if (row == null) { Console.WriteLine("SKIP simulated pet: no spawn record."); return; }
            BitConverter.GetBytes(30001u).CopyTo(raw, row.ChildFields.Named("_characterKey").StartOffset);
        }
        var doc = new SaveDocument(path, original, raw);
        var cat = doc.AddPet(30007, allowOverLimit: true).Last();
        using var catalog = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(home, "catalog", "items.json")));
        var keys = catalog.RootElement.EnumerateObject().Select(p => uint.Parse(p.Name)).ToArray();
        var number = cat.Number.ToString();
        var key = cat.Key;
        var before = doc.BlobSha256;
        void Edit(object args) => Animals.Edit(doc, JsonSerializer.SerializeToElement(args), keys);
        Edit(new { number, key, action = "stats", name = "毛球", stats = new { level = "2", exp = "45", hp = "12", mp = "0", skillPoints = "1" } });
        var slot = JsonSerializer.SerializeToElement(Animals.Read(doc, keys)).EnumerateArray().Single(r => r.Str("number") == number)
            .GetProperty("slots")[0];
        var item = slot.GetProperty("choices")[0].GetUInt32();
        Check(GearCatalog.Shared.CanWear(key, 0, item), "species-specific pet gear");
        Edit(new { number, key, action = "gear", slot = 0, item, previous = "", source = "", bag = 2 });
        var bytes = SaveContainer.Encode(original, doc.blob);
        var copy = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
        Check(copy.ReadCompanionDetails()[cat.Number] is { Health: 12, Mana: 0, SkillPoints: 1, Level: 2, Experience: 45 } &&
            copy.ReadCompanions().Single(c => c.Number == cat.Number).Name == "毛球", "pet attributes");
        var helmet = copy.GearOf(cat)[0].Item!;
        Check(helmet.Key == item, "pet helm");
        Edit(new { number, key, action = "gear", slot = 0, item = 0, previous = helmet.Number.ToString(), source = "", bag = 2 });
        Check(doc.GearOf(cat)[0].Item == null && doc.Items.Any(i => i.Number == helmet.Number && i.Bag == 2), "pet helm returned");
        doc.Undo(); doc.Undo(); doc.Undo();
        Check(doc.BlobSha256 == before, "pet undo");
        Console.WriteLine("PASS simulated pet, first equipment, release to inventory, sparse attributes and name");
    }
}
