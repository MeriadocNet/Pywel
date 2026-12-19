using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class AnimalSkillTests
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("Animal skills: " + reason);
    }

    public static void Run(string path, string home, string backupHome)
    {
        GameGuard.Running(path);
        var source = File.ReadAllBytes(path);
        var session = new Session(home, backupHome: backupHome);
        session.Open(path);
        SaveDocument Doc() => session.Active!.Main;
        string original = Doc().BlobSha256;
        void Change(string op, object data)
        {
            var a = JsonSerializer.SerializeToNode(data)!.AsObject();
            a["revision"] = session.Revision;
            session.Change(op, JsonSerializer.SerializeToElement(a));
        }
        void Reject(string op, object data)
        {
            var before = (Doc().BlobSha256, session.Revision, Doc().Position);
            try { Change(op, data); }
            catch (Exception e) when (e is InvalidOperationException or InvalidDataException)
            {
                Check(before == (Doc().BlobSha256, session.Revision, Doc().Position), "rejected command changed save or history");
                return;
            }
            throw new InvalidOperationException("Accepted invalid animal skill command: " + op);
        }
        void Undo() => Change("undo", new { });
        Companion Register(uint key)
        {
            Change("rosterAnimal", new { action = "add", key });
            return Doc().ReadCompanions().Last(c => c.Key == key);
        }
        JsonElement Read(Companion c, bool roundTrip = false)
        {
            object data;
            if (roundTrip)
            {
                var bytes = SaveContainer.Encode(source, Doc().blob);
                var copy = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
                Check(copy.BlobSha256 == Doc().BlobSha256, "container round trip");
                data = AnimalSkills.Read(copy, home);
            }
            else data = session.Read("animalSkills", JsonSerializer.SerializeToElement(new { }))!;
            return JsonSerializer.SerializeToElement(data).EnumerateArray().Single(r => r.Str("number") == c.Number.ToString());
        }
        JsonElement Skill(JsonElement row, uint skill) => row.GetProperty("skills").EnumerateArray().Single(s => s.Key("skill") == skill);
        object Level(Companion c, uint level) => new { key = c.Key, number = c.Number.ToString(), action = "level", level };
        object Flag(Companion c, bool blocked) => new { key = c.Key, number = c.Number.ToString(), action = "block", blocked };

        var horse = Register(31357);
        var fresh = Read(horse);
        Check(fresh.Key("level") == 1 && fresh.Key("max") == 5 &&
            Skill(fresh, 12007).Key("level") == 3 && !Skill(fresh, 12007).GetProperty("active").GetBoolean(), "horse unlock schedule");
        Reject("animalSkill", Level(horse, 6));
        Reject("animalSkill", Level(horse, 0));
        Reject("animalSkill", Flag(horse with { Key = 30007 }, true));
        Change("editAnimal", new { key = horse.Key, number = horse.Number.ToString(), action = "stats", stats = new { exp = "2" } });
        var trained = Doc().BlobSha256;
        Change("animalSkill", Level(horse, 3));
        var learned = Read(horse, true);
        Check(Skill(learned, 12007).GetProperty("active").GetBoolean() && !Skill(learned, 12022).GetProperty("active").GetBoolean() &&
            Doc().ReadCompanionDetails()[horse.Number] is { Level: 3, Experience: null }, "level change, XP and ability thresholds");
        Change("animalSkill", Level(horse, 5));
        Check(Read(horse).GetProperty("skills").EnumerateArray().All(s => s.GetProperty("active").GetBoolean()), "maximum riding skills");
        Change("animalSkill", Level(horse, 1));
        Check(Doc().ReadCompanionDetails()[horse.Number].Level == null, "default riding level");
        Undo(); Undo(); Undo();
        Check(Doc().BlobSha256 == trained, "undo restores level and partial XP together");
        Undo(); Undo();
        Check(Doc().BlobSha256 == original, "horse skill undo");

        if (SaveDocument.CompanionChoices("pet", Doc().ReadCompanions()).Contains(1004045u))
        {
            var hatchling = Register(1004045);
            var innate = Read(hatchling);
            Check(innate.Key("max") == 3 && Skill(innate, 11851).GetProperty("passive").GetBoolean(),
                "juvenile wyvern growth and flight");
            Reject("animalSkill", Level(hatchling, 4));
            Change("animalSkill", Level(hatchling, 3));
            Check(Read(hatchling, true).Key("level") == 3, "pet growth stage");
            Undo(); Undo();
            Check(Doc().BlobSha256 == original, "pet growth undo");
        }
        var cat = Register(30007);
        var pet = Read(cat);
        Check(Skill(pet, 11840).GetProperty("passive").GetBoolean() && pet.GetProperty("canBlock").GetBoolean(), "pet passive and flag");
        Reject("animalSkill", Level(cat, 2));
        var clean = Doc().BlobSha256;
        Change("animalSkill", Flag(cat, true));
        Check(Read(cat, true).GetProperty("blocked").GetBoolean(), "pet ability flag");
        Change("animalSkill", Flag(cat, false));
        Check(Doc().BlobSha256 == clean, "flag reset restores sparse record");

        object Part(int slot, uint item, string previous = "", string sourceId = "") =>
            new { slot, previous, item, source = sourceId, bag = 8 };
        object Gear(uint skill, bool enable, params object[] parts) =>
            new { key = cat.Key, number = cat.Number.ToString(), skill, enable, parts };
        var charm = AnimalSkills.GearFor(home, cat.Key, 9136);
        Check(charm is [(2, 1003929)] && AnimalSkills.GearFor(home, cat.Key, 9137).Length == 0, "cat-compatible abilities only");
        Reject("animalSkillGear", Gear(9137, true, Part(2, 1004287)));
        Change("animalSkillGear", Gear(9136, true, Part(2, 1003929)));
        var serial = Doc().GearOf(cat)[2].Item!.Number;
        Check(Read(cat, true).GetProperty("gear").EnumerateArray().Any(g => g.Key("skill") == 9136 &&
            g.GetProperty("active").GetBoolean()), "equipped sigil");
        Change("animalSkillGear", Gear(9136, false, Part(2, 0, serial.ToString())));
        Check(Doc().GearOf(cat)[2].Item == null && Doc().Items.Any(i => i.Number == serial && i.Bag == 8), "sigil returned to storage");
        Change("animalSkillGear", Gear(9136, true, Part(2, 1003929, sourceId: serial.ToString())));
        Check(Doc().GearOf(cat)[2].Item?.Number == serial, "reuse stored sigil");
        Undo(); Undo(); Undo();
        Check(Doc().BlobSha256 == clean, "sigil undo");

        var suit = AnimalSkills.GearFor(home, cat.Key, 11860);
        var marine = AnimalSkills.GearFor(home, 1001467, 9139);
        if (DlcContent.Hidden)
        {
            Check(suit.Length == 0 && marine.Length == 0, "DLC skills hidden");
            Reject("animalSkillGear", Gear(11860, true, Part(0, 1005359), Part(1, 1005360)));
        }
        else
        {
            Check(suit is [(0, 1005359), (1, 1005360)] &&
                marine is [(2, 1005566), (3, 1005567), (4, 1005568)], "DLC set parts");
            Reject("animalSkillGear", Gear(11860, true, Part(0, 1005359)));
            Reject("animalSkillGear", Gear(11860, true, Part(0, 1005359), Part(1, 1005360, sourceId: "18446744073709551614")));
            Check(Doc().GearOf(cat)[0].Item == null && Doc().BlobSha256 == clean, "bad second part must not commit first part");
            Change("animalSkillGear", Gear(11860, true, Part(0, 1005359), Part(1, 1005360)));
            var equipped = Doc().BlobSha256;
            Check(Read(cat, true).GetProperty("gear").EnumerateArray().Count(g => g.Key("skill") == 11860 &&
                g.GetProperty("active").GetBoolean()) == 2, "complete diving suit");
            Undo();
            Check(Doc().BlobSha256 == clean, "single undo for entire set");
            Change("redo", new { });
            Check(Doc().BlobSha256 == equipped, "single redo for entire set");
            Undo();
        }
        Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(source), "input save changed");
        Console.WriteLine($"PASS {(DlcContent.Hidden ? "base" : "DLC")} mount skill unlocks, XP, pet abilities, compatible gear, atomic undo and readback");
    }
}
