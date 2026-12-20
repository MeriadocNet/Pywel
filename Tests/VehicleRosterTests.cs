using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using Pywel;

internal static class VehicleRosterTests
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("Vehicle roster: " + reason);
    }

    public static void Run(string path, string home, string backupHome)
    {
        GameGuard.Running(path);
        var source = File.ReadAllBytes(path);
        var session = new Session(home, backupHome: backupHome);
        session.Open(path);
        SaveDocument Doc() => session.Active!.Main;
        var original = Doc().BlobSha256;
        var gear = GearCatalog.Shared;
        JsonElement Read(string op) => JsonSerializer.SerializeToElement(session.Read(op, JsonSerializer.SerializeToElement(new { })));
        JsonElement Group(string type) => Read("animalRoster").GetProperty("groups").EnumerateArray().Single(g => g.Str("group") == type);
        JsonElement Slots(Companion c) => Read("animals").EnumerateArray().Single(e => e.Str("number") == c.Number.ToString()).GetProperty("slots");
        void Change(object data, string op = "rosterAnimal")
        {
            var args = JsonSerializer.SerializeToNode(data)!.AsObject();
            args["revision"] = session.Revision;
            session.Change(op, JsonSerializer.SerializeToElement(args));
        }
        void Reject(object data, string op = "rosterAnimal")
        {
            var before = (session.Revision, Doc().BlobSha256);
            try { Change(data, op); }
            catch (Exception e) when (e is InvalidOperationException or InvalidDataException)
            {
                Check(before == (session.Revision, Doc().BlobSha256), "rejected change left partial state");
                return;
            }
            throw new InvalidOperationException("Invalid vehicle command succeeded.");
        }
        SaveDocument RoundTrip()
        {
            var bytes = SaveContainer.Encode(source, Doc().blob);
            var doc = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
            Check(doc.BlobSha256 == Doc().BlobSha256, "container round trip");
            return doc;
        }
        Companion Add(uint key)
        {
            Change(new { action = "add", key });
            var c = Doc().ReadCompanions().Last();
            Check(c.Key == key, "registered wrong vehicle");
            return c;
        }
        object Remove(Companion c) => new { action = "remove", key = c.Key, number = c.Number.ToString() };
        void Rename(Companion c)
        {
            const string name = "远航 · Voyager";
            Change(new { action = "stats", key = c.Key, number = c.Number.ToString(), name,
                stats = new { level = "3", exp = "7", hp = "420", mp = "5", skillPoints = "1" } }, "editAnimal");
            var doc = RoundTrip();
            Check(doc.ReadCompanions().Single(x => x.Number == c.Number).Name == name &&
                doc.ReadCompanionDetails()[c.Number] is { Level: 3, Experience: 7, Health: 420, Mana: 5, SkillPoints: 1 },
                "name and attributes");
        }
        void RemoveAndCheck(Companion c)
        {
            var before = Doc().BlobSha256;
            var items = Doc().GearOf(c).Where(g => g.Item != null).Select(g => g.Item!).ToArray();
            var (used, capacity) = Doc().BagSpace();
            if (used + items.Length > capacity)
            {
                Reject(Remove(c));
                return;
            }
            Change(Remove(c));
            var copy = RoundTrip();
            Check(copy.ReadCompanions().All(x => x.Number != c.Number) &&
                items.All(i => copy.Items.Any(j => j.Number == i.Number && j.Key == i.Key &&
                    j.Source == ItemSource.Inventory && j.Bag == SaveDocument.InventoryBag)), "removed vehicle without returning gear");
            Change(new { }, "undo");
            Check(Doc().BlobSha256 == before, "undo did not restore gear and vehicle together");
            Change(new { }, "redo");
            Check(Doc().BlobSha256 == copy.BlobSha256, "redo of removal");
        }

        const uint wagon = 1000288, story = 1004537;
        var wagons = Group("wagon");
        var ships = Group("ship");
        Check(wagons.Str("blocked") == "" && wagons.GetProperty("choices").EnumerateArray().Any(v => v.Key() == wagon), "wagon availability");
        Check(wagons.GetProperty("firstVehicle").GetBoolean() == !Doc().ReadCompanions().Any(c => c.Group == "wagon"), "first wagon marker");
        Reject(new { action = "add", key = story });
        var cart = Add(wagon);
        Check(!Group("wagon").GetProperty("firstVehicle").GetBoolean(), "wagon marker after registration");
        var second = Add(wagon);
        Check(cart.Number != second.Number, "repeated model needs a distinct ID");
        Change(Remove(cart));
        Check(RoundTrip().ReadCompanions().Contains(second), "deleted a different wagon of the same model");
        Reject(Remove(cart));
        Change(Remove(second));
        Check(Doc().BlobSha256 == original, "empty vehicle removal changed another record");
        session.Open(path);
        cart = Add(wagon);
        Rename(cart);
        var slots = Slots(cart).EnumerateArray().ToArray();
        Check(slots.Length == 4 && slots.All(s => s.GetProperty("choices").GetArrayLength() > 0), "missing wagon parts");
        object Part(int slot, uint item) => new { action = "gear", key = wagon, number = cart.Number.ToString(),
            slot, item, bag = 2, previous = "", source = "" };
        uint wheel = slots[0].GetProperty("choices")[0].GetUInt32();
        Reject(Part(1, wheel), "editAnimal");
        var invalid = new Dictionary<uint, string> { [wheel] = "charges" };
        Check(JsonSerializer.SerializeToElement(Animals.Read(Doc(), invalid.Keys, invalid)).EnumerateArray()
            .Single(e => e.Str("number") == cart.Number.ToString()).GetProperty("slots")[0].GetProperty("choices").GetArrayLength() == 0,
            "unsupported client layout offered");
        foreach (var s in slots) Change(Part(s.Int("slot"), s.GetProperty("choices")[0].GetUInt32()), "editAnimal");
        Check(RoundTrip().GearOf(cart).All(s => s.Item != null && gear.CanWear(wagon, s.Number, s.Item.Key)), "wagon equipment");
        RemoveAndCheck(cart);
        session.Open(path);

        var choices = ships.GetProperty("choices").EnumerateArray().ToArray();
        if (DlcContent.Hidden)
        {
            Check(choices.Length == 0 && ships.Str("blocked") != "", "ships exposed in base mode");
            Reject(new { action = "add", key = 1004538 });
        }
        else
        {
            Check(ships.Str("blocked") == "" && choices.Length > 0 && choices.All(x => x.Key() != story), "ship availability");
            var choice = choices.OrderByDescending(x => x.GetProperty("gear").GetArrayLength()).First();
            var key = choice.Key();
            var factory = choice.GetProperty("gear").EnumerateArray().Select(x => x.GetUInt32()).Order().ToArray();
            Check(factory.Length > 0 && factory.SequenceEqual(gear.Comes[key].Order()), "ship part preview");
            cart = Add(wagon);
            var boat = Add(key);
            var both = Doc().BlobSha256;
            if (choice.GetProperty("unique").GetBoolean()) Reject(new { action = "add", key });
            Change(new { index = 0, enabled = false }, "historyToggle");
            Check(!Doc().ReadCompanions().Contains(cart) && Doc().ReadCompanions().Contains(boat), "replay changed a vehicle ID");
            Change(new { index = 0, enabled = true }, "historyToggle");
            Check(RoundTrip().BlobSha256 == both, "replay changed the starting gear");
            var equipped = Doc().GearOf(boat).Where(g => g.Item != null).Select(g => g.Item!).ToArray();
            Check(equipped.Select(i => i.Key).Order().SequenceEqual(factory) &&
                equipped.All(i => gear.CanWear(key, i.Slot, i.Key)) &&
                equipped.Select(i => i.Number).Append(boat.Number).Distinct().Count() == factory.Length + 1, "ship and equipment identities");
            try
            {
                DlcContent.Hidden = true;
                Reject(Remove(boat));
            }
            finally { DlcContent.Hidden = false; }
            Rename(boat);
            var slot = Slots(boat).EnumerateArray().First(s => s.GetProperty("choices").GetArrayLength() > 0);
            var previous = slot.GetProperty("item");
            var part = slot.GetProperty("choices")[0].GetUInt32();
            Change(new { action = "gear", key, number = boat.Number.ToString(), slot = slot.Int("slot"), item = part, bag = 2,
                source = "", previous = previous.ValueKind == JsonValueKind.Object ? previous.Str("number") : "" }, "editAnimal");
            Check(RoundTrip().GearOf(boat)[slot.Int("slot")].Item!.Key == part, "ship equipment replacement");
            RemoveAndCheck(boat);
        }
        Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(source), "input was changed");
        Console.WriteLine($"PASS {(DlcContent.Hidden ? "base" : "DLC")} vehicle registration, attributes, parts, removal and replay");
    }
}
