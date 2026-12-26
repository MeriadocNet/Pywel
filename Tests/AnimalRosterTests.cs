using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using Pywel;

internal static class AnimalRosterTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("Animal roster: " + message);
    }

    public static void Run(string path, string home, string backupHome)
    {
        GameGuard.Running(path);
        var session = new Session(home, backupHome: backupHome);
        session.Open(path);
        var original = File.ReadAllBytes(path);
        SaveDocument Doc() => session.Active!.Main;
        var originalHash = Doc().BlobSha256;
        JsonElement Read(string op = "animalRoster") =>
            JsonSerializer.SerializeToElement(session.Read(op, JsonSerializer.SerializeToElement(new { })));
        JsonElement Group(string group) => Read().GetProperty("groups").EnumerateArray().Single(g => g.Str("group") == group);
        void Change(object data, string op = "rosterAnimal")
        {
            var args = JsonSerializer.SerializeToNode(data)!.AsObject();
            args["revision"] = session.Revision;
            session.Change(op, JsonSerializer.SerializeToElement(args));
        }
        void Reject(object data)
        {
            var before = (Doc().BlobSha256, session.Revision);
            try { Change(data); }
            catch (Exception e) when (e is InvalidOperationException or InvalidDataException)
            {
                Check(before == (Doc().BlobSha256, session.Revision), "rejected command changed the save");
                return;
            }
            throw new InvalidOperationException("Unexpectedly accepted " + data);
        }
        SaveDocument Copy()
        {
            var bytes = SaveContainer.Encode(original, Doc().blob);
            var copy = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
            Check(copy.BlobSha256 == Doc().BlobSha256, "container round trip");
            return copy;
        }
        Companion Add(uint key)
        {
            Change(new { action = "add", key });
            var animal = Doc().ReadCompanions().Last();
            Check(animal.Key == key, "added wrong animal");
            return animal;
        }
        object Remove(Companion c) => new { action = "remove", key = c.Key, number = c.Number.ToString() };
        SaveField Row(SaveDocument doc, Companion c) => SaveRecords.Read(doc.blob, doc.Layout, "MercenaryClanSaveData")
            .Fields.Named("_mercenaryDataList").Elements("MercenarySaveData")
            .Single(r => r.ChildFields.Named("_mercenaryNo").Scalar(doc.blob, "MercenaryNo", 8) == c.Number);

        if (Read().GetProperty("groups").GetArrayLength() == 0 || Group("horse").Str("blocked") != "")
        {
            Console.WriteLine("SKIP animal roster: no supported companion list.");
            return;
        }
        ExperimentalMountTests.Run(path, home, backupHome);
        Reject(new { action = "add", key = 4 });
        Reject(new { action = "add", key = 1001467 });
        foreach (var row in Read().GetProperty("owned").EnumerateArray().Where(o => o.Str("blocked") != ""))
            Reject(new { action = "remove", key = row.Key(), number = row.Str("number") });
        if (DlcContent.Hidden)
        {
            uint dlc = SaveDocument.CompanionChoices("pet", Doc().ReadCompanions()).FirstOrDefault(DlcContent.Shared.Characters.Contains);
            Check(dlc == 0, "DLC pet exposed");
            var hidden = DlcContent.Shared.Characters.FirstOrDefault(k => CompanionTypes.Shared.Group(k) == "pet");
            if (hidden != 0) Reject(new { action = "add", key = hidden });
        }
        var horse = Add(Group("horse").GetProperty("choices")[0].Key());
        var special = Add(Group("special").GetProperty("choices")[0].Key());
        var twoMounts = Doc().BlobSha256;
        Change(new { index = 0, enabled = false }, "historyToggle");
        Check(!Doc().ReadCompanions().Contains(horse) && Doc().ReadCompanions().Contains(special), "selective undo changed a later serial");
        Change(new { index = 0, enabled = true }, "historyToggle");
        Check(Doc().BlobSha256 == twoMounts, "mount replay");
        Change(Remove(special));
        Change(Remove(horse));
        Check(Copy().BlobSha256 == originalHash, "clean mount removal");

        var pets = Group("pet");
        Check(pets.Str("blocked") == "", "pet registration disabled");
        bool first = pets.GetProperty("firstPet").GetBoolean();
        Check(first == !Doc().ReadCompanions().Any(c => c.Group == "pet"), "first pet flag");
        var choices = pets.GetProperty("choices").EnumerateArray().ToArray();
        if (first)
        {
            // A retained main-world transform must not be used from another scene.
            var bytes = Doc().blob.ToArray();
            var last = SaveRecords.Read(bytes, Doc().Layout, "TransformSaveData").Fields.Named("_lastfieldInfoKey");
            BitConverter.GetBytes(2u).CopyTo(bytes, last.StartOffset);
            var instance = new SaveDocument(path, original, bytes);
            bool refused = false;
            try { AnimalRoster.Edit(instance, JsonSerializer.SerializeToElement(new { action = "add", key = 30007 })); }
            catch (InvalidOperationException) { refused = true; }
            Check(refused && !instance.CanSpawnFirstPet && instance.Position == 0, "wrong scene allowed first pet");
        }
        var cat = Add(choices.First(c => c.Key() == 30007).Key());
        var registered = Copy();
        var spawn = Row(registered, cat).ChildFields;
        if (first)
        {
            var field = SaveRecords.Read(registered.blob, registered.Layout, "TransformSaveData").Fields.Named("_fieldSaveDataList")
                .Elements("TransformFieldSaveData").Single(r => r.ChildFields.Named("_fieldInfoKey").Scalar(registered.blob, "FieldInfoKey", 4) == 1);
            var position = field.ChildFields.Named("_position");
            Check(registered.blob.AsSpan(position.StartOffset, 12).SequenceEqual(registered.blob.AsSpan(spawn.Named("_spawnPosition").StartOffset, 12))
                && spawn.Named("_spawnFieldInfoKey").Scalar(registered.blob, "FieldInfoKey", 4) == 1
                && float.IsFinite(BitConverter.ToSingle(registered.blob, spawn.Named("_spawnYaw").StartOffset)), "first pet spawn");
        }
        Check(!Group("pet").GetProperty("firstPet").GetBoolean(), "first pet flag not cleared");
        var unique = choices.FirstOrDefault(c => c.GetProperty("unique").GetBoolean());
        if (unique.ValueKind == JsonValueKind.Object)
        {
            var pet = Add(unique.Key());
            Reject(new { action = "add", key = pet.Key });
            Check(!Group("pet").GetProperty("choices").EnumerateArray().Any(c => c.Key() == pet.Key), "unique pet offered twice");
            Change(Remove(pet));
        }
        if (!DlcContent.Hidden)
        {
            var expansion = choices.FirstOrDefault(c => DlcContent.Shared.Characters.Contains(c.Key()));
            if (expansion.ValueKind == JsonValueKind.Object)
            {
                var pet = Add(expansion.Key());
                try
                {
                    DlcContent.Hidden = true;
                    Reject(Remove(pet));
                    Check(Read().GetProperty("owned").EnumerateArray().Single(r => r.Str("number") == pet.Number.ToString()).Str("blocked") != "",
                        "expansion pet not protected in base mode");
                }
                finally { DlcContent.Hidden = false; }
                Change(Remove(pet));
            }
        }
        var number = cat.Number.ToString();
        Reject(new { action = "remove", key = horse.Key, number });
        var slot = Read("animals").EnumerateArray().Single(r => r.Str("number") == number).GetProperty("slots")[0];
        uint helm = slot.GetProperty("choices")[0].GetUInt32();
        Change(new { action = "gear", number, key = cat.Key, slot = 0, item = helm, previous = "", source = "", bag = 2 }, "editAnimal");
        var worn = Doc().GearOf(cat)[0].Item!;
        var geared = Doc().BlobSha256;
        var full = Copy();
        var (used, total) = full.BagSpace();
        if (used < total && ItemRules.CanAdd(helm))
        {
            full.AddItems([helm], (ulong)(total - used));
            var before = full.BlobSha256;
            bool blocked = false;
            try { AnimalRoster.Edit(full, JsonSerializer.SerializeToElement(Remove(cat))); }
            catch (InvalidOperationException) { blocked = true; }
            Check(blocked && before == full.BlobSha256, "returned gear overflow");
        }
        Change(Remove(cat));
        var released = Copy();
        Check(!released.ReadCompanions().Contains(cat) && released.Items.Single(i => i.Number == worn.Number) is
            { Source: ItemSource.Inventory, Bag: SaveDocument.InventoryBag } item && item.Key == helm, "returned equipment");
        Reject(Remove(cat));
        Change(new { }, "undo");
        Check(Doc().BlobSha256 == geared, "one undo must restore pet and equipment");
        Change(new { }, "redo");
        Check(Doc().BlobSha256 == released.BlobSha256, "redo release");
        if (Doc().BagSpace().Used < Doc().BagSpace().Total)
        {
            var steed = Add(horse.Key);
            var saddle = Read("animals").EnumerateArray().Single(r => r.Str("number") == steed.Number.ToString())
                .GetProperty("slots").EnumerateArray().Single(s => s.Int("slot") == 2);
            Change(new { action = "gear", number = steed.Number.ToString(), key = steed.Key, slot = 2,
                item = saddle.GetProperty("choices")[0].GetUInt32(), previous = "", source = "", bag = 2 }, "editAnimal");
            var id = Doc().GearOf(steed)[2].Item!.Number;
            Change(Remove(steed));
            Check(Copy().Items.Single(i => i.Number == id).Bag == SaveDocument.InventoryBag, "required saddle lost");
        }
        Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(original), "original save changed");
        Console.WriteLine("PASS horse and special mount roster, pet spawn, unique and protected entries, gear return, undo and replay");
    }
}
