using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using Pywel;
using System.Text.Json;

internal static class ExperimentalMountTests
{
    static void Check(bool ok, string text)
    {
        if (!ok) throw new InvalidOperationException("Experimental mounts: " + text);
    }

    public static void Run(string path, string home, string backupHome)
    {
        GameGuard.Running(path);
        var session = new Session(home, backupHome: backupHome);
        session.Open(path);
        SaveDocument Main() => session.Active!.Main;
        JsonElement Read(string op) => JsonSerializer.SerializeToElement(session.Read(op, JsonSerializer.SerializeToElement(new { })));
        uint[] Choices() => Read("animalRoster").GetProperty("groups").EnumerateArray()
            .Single(g => g.Str("group") == "experimental").GetProperty("choices").EnumerateArray().Select(c => c.Key()).ToArray();
        void Change(string op, object data)
        {
            var args = JsonSerializer.SerializeToNode(data)!.AsObject();
            args["revision"] = session.Revision;
            session.Change(op, JsonSerializer.SerializeToElement(args));
        }
        void Reject(uint key, bool experimental)
        {
            var before = (session.Revision, Main().BlobSha256);
            try { Change("rosterAnimal", new { action = "add", key, experimental }); }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException)
            {
                Check(before == (session.Revision, Main().BlobSha256), "failed edit changed data");
                return;
            }
            throw new InvalidOperationException("Unexpected registration of " + key);
        }

        var original = Main().BlobSha256;
        var catalog = JsonSerializer.Deserialize<Dictionary<uint, JsonElement>>(
            File.ReadAllBytes(Path.Combine(home, "catalog", "characters.json")))!.Keys.ToHashSet();
        var all = SaveDocument.ExperimentalMountChoices([], catalog);
        var regular = new[] { "horse", "special" }.SelectMany(g => SaveDocument.CompanionChoices(g, [])).ToHashSet();
        Check(!all.Any(regular.Contains) && all.Distinct().Count() == all.Length, "duplicate candidates");
        Check(all.All(key => catalog.Contains(key) && (!DlcContent.Hidden || !DlcContent.Shared.Characters.Contains(key))), "mode isolation");
        Check(!SaveDocument.ExperimentalMountChoices([], new HashSet<uint>()).Any(), "absent client entries");
        const uint star = 60007;
        Check(all.Contains(star) && all.Contains(2000u) && all.Contains(1004011u), "missing candidates");
        Reject(star, false);
        Reject(2000, false);
        Reject(1000799, true); // Story dragon.
        Reject(1000640, true); // Cinematic part.
        Reject(regular.First(), true);
        foreach (uint key in new uint[] { star, 2000, 1004011, 1002041 })
        {
            var choices = Choices();
            if (!choices.Contains(key)) { Reject(key, true); continue; }
            var before = Main().ReadCompanions();
            Change("rosterAnimal", new { action = "add", key, experimental = true });
            var after = Main().ReadCompanions();
            var trial = after.Last();
            Check(trial.Key == key && before.SequenceEqual(after.SkipLast(1)), "existing roster changed");
            var edit = Main().BlobSha256;
            var animal = Read("animals").EnumerateArray().Single(a => a.Str("number") == trial.Number.ToString());
            Check(animal.GetProperty("experimental").GetBoolean(), "missing trial label");
            if (key == star)
            {
                Check(animal.GetProperty("slots").GetArrayLength() == 0, "invented equipment slots");
                Check(!Read("animalSkills").EnumerateArray().Any(a => a.Key() == key), "invented riding abilities");
            }
            if (SaveDocument.UniqueMount(key))
            {
                Check(!Choices().Contains(key), "unique entry still offered");
                Reject(key, true);
            }
            Change("undo", new { });
            Check(Main().BlobSha256 == original, "undo");
            Change("redo", new { });
            Check(Main().BlobSha256 == edit, "redo");
            var folder = (string)session.Export(backupHome);
            var fresh = new Slot(Path.Combine(folder, "save.save"), backupHome);
            Check(fresh.Main.ReadCompanions().SequenceEqual(after) && fresh.Main.BlobSha256 == edit, "export readback");
            Change("rosterAnimal", new { action = "remove", key, number = trial.Number.ToString() });
            Check(Main().BlobSha256 == original, "remove did not restore original roster");
            session.Open(path);
        }
        Console.WriteLine($"PASS {all.Length} experimental entries, registration, duplicate guards, undo/redo, export and removal");
    }
}
