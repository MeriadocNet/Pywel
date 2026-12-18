using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class TechDlcTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("FAILED DLC technology: " + message);
    }

    public static void Run(string folder, string tempHome, string dlcHome)
    {
        var session = new Session(dlcHome, backupHome: tempHome);
        string path = Path.Combine(folder, "save.save");
        session.Open(path);
        SaveDocument Doc() => session.Active!.Main;
        JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        JsonElement Read(string op) => Json(session.Read(op, Json(new { })));
        void Change(string op, object? args = null)
        {
            var input = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
            input["revision"] = session.Revision;
            session.Change(op, Json(input));
        }
        void Reject(string op, object args)
        {
            var original = (Doc().BlobSha256, session.Revision);
            try { Change(op, args); }
            catch (InvalidDataException)
            {
                Check(original == (Doc().BlobSha256, session.Revision), "invalid operation changed data");
                return;
            }
            throw new InvalidOperationException("Invalid DLC technology operation accepted.");
        }

        var manuals = Read("research").EnumerateArray().Single(t => t.GetProperty("manuals").GetBoolean());
        var projects = manuals.GetProperty("projects").EnumerateArray().ToArray();
        uint[] All(Func<JsonElement, bool> where) => projects.Where(where).Select(p => p.Key()).ToArray();
        uint[] all = All(_ => true), ships = All(p => p.Key("group") == 1571), mounts = All(p => p.Key("parent") == 157);
        Check(all.Length == 210 && ships.Length == 40 && mounts.Length == 43 && all.All(DlcContent.Shared.Knowledge.Contains) &&
            projects.All(p => KnowledgeCatalog.Shared.ItemPaths[p.Key()].SequenceEqual([14u, p.Key("parent"), p.Key("group")]) &&
                !string.IsNullOrWhiteSpace(p.Str("description")) && !p.Str("description").Contains('{')), "manual coverage");
        HashSet<uint> Learned() => Doc().ReadKnowledge().Where(p => all.Contains(p.Key) && p.Value > 0).Select(p => p.Key).ToHashSet();
        var before = Doc().ReadKnowledge().Where(p => !all.Contains(p.Key)).OrderBy(p => p.Key).ToArray();
        void Manual(string action, uint key, int total) => Change("editResearch", new { action, node = 14, key, total });
        Reject("editResearch", new { node = 14, key = 145, action = "learnBranch", total = 31 });
        Reject("editResearch", new { node = 14, key = 157, action = "learnBranch", total = 40 });
        Reject("editResearch", new { node = 14, key = 1000083, action = "learnOne", total = 1 });
        Manual("reset", 0, all.Length);
        Manual("learnOne", ships[0], 1);
        Check(Learned().SetEquals([ships[0]]), "single DLC manual");
        Manual("forgetOne", ships[0], 1);
        Manual("learnBranch", 157, mounts.Length);
        Check(Learned().SetEquals(mounts), "chapter isolation");
        Manual("resetBranch", 1571, ships.Length);
        Check(Learned().SetEquals(mounts.Except(ships)), "subgroup isolation");
        string partial = Doc().BlobSha256;
        Manual("learn", 0, all.Length);
        Check(Learned().SetEquals(all) && Doc().ReadKnowledge().Where(p => !all.Contains(p.Key)).OrderBy(p => p.Key).SequenceEqual(before),
            "batch affects only DLC crafting manuals");
        string full = Doc().BlobSha256;
        Change("undo");
        Check(Doc().BlobSha256 == partial, "manual batch undo");
        Change("redo");
        Check(Doc().BlobSha256 == full, "manual batch redo");

        using var catalog = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dlcHome, "catalog", "skill-tree.json")));
        var root = catalog.RootElement;
        var skills = root.GetProperty("skills").EnumerateObject().Select(p => p.Value).Where(s => s.GetProperty("dlc").GetBoolean()).ToArray();
        var gates = root.GetProperty("ascend").EnumerateArray().Select(g => g.GetUInt32()).ToHashSet();
        Check(skills.Length == 33 && gates.Count == 10 && Read("skills").GetArrayLength() == 311, "DLC skill coverage");
        void Gates(string action, uint key = 0) => Change("skill", new { action, key, total = key == 0 ? gates.Count : 1 });
        Reject("skill", new { action = "ascendLearn", key = 1005988, total = 1 });
        Gates("ascendForget");
        Gates("ascendLearn", gates.First());
        var initial = Doc().ReadKnowledge();
        Check(gates.Count(k => initial.GetValueOrDefault(k) == 1) == 1, "individual shared requirement");
        Gates("ascendLearn");
        var state = Doc().ReadKnowledge();
        Check(gates.All(k => state.GetValueOrDefault(k) == 1), "all shared requirements");
        for (int owner = 0; owner < 3; owner++)
        {
            var tree = skills.Where(s => s.Int("owner") == owner).ToArray();
            Check(tree.Length == 11 && gates.SetEquals(tree.SelectMany(s => s.GetProperty("gates").EnumerateArray().Select(v => v.GetUInt32()))),
                "shared requirements for owner " + owner);
            uint key = tree.Single(s => s.GetProperty("direct").GetBoolean()).Key();
            var other = Doc().ReadSkills();
            Change("skill", new { key, owner, value = 1 });
            var after = Doc().ReadSkills();
            Check(tree.All(t => after.Level(t.Key()) == 1) && skills.Where(s => s.Int("owner") != owner)
                .All(s => other.Level(s.Key()) == after.Level(s.Key())), "character isolation");
            Change("skillBatch", new { owner, action = "reset" });
            Change("skillBatch", new { owner, action = "max" });
            var leveled = Doc().ReadSkills();
            Check(tree.All(t => leveled.Level(t.Key()) == 1), "character batch with DLC skills");
        }
        byte[] encoded = SaveContainer.Encode(File.ReadAllBytes(path), Doc().blob);
        var saved = new SaveDocument(path, encoded, SaveContainer.Decode(encoded).Blob);
        var stored = saved.ReadKnowledge();
        var storedSkills = saved.ReadSkills();
        Check(all.Concat(gates).All(k => stored.GetValueOrDefault(k) == 1) &&
            skills.All(s => storedSkills.Level(s.Key()) == 1), "DLC skills and manuals roundtrip");

        // Supply the DLC catalog intentionally. Hidden mode must refuse even
        // removals and must not touch pre-existing DLC entries during a batch.
        try
        {
            DlcContent.Hidden = true;
            Check(Read("skills").GetArrayLength() == 278 && !Read("research").EnumerateArray()
                .Any(t => t.GetProperty("manuals").GetBoolean()), "base game exposure");
            Reject("skill", new { action = "ascendForget", key = 0, total = gates.Count });
            Reject("skill", new { owner = 0, key = 1005988, value = 0 });
            Reject("editResearch", new { node = 14, key = 0, action = "reset", total = all.Length });
            Change("skillBatch", new { owner = 0, action = "reset" });
            var remaining = Doc().ReadKnowledge();
            Check(all.Concat(gates).Concat(skills.Select(s => s.Key())).All(k =>
                remaining.GetValueOrDefault(k) == stored.GetValueOrDefault(k)), "DLC entries preserved in base game");
        }
        finally { DlcContent.Hidden = false; }
        Console.WriteLine("PASS DLC technology: 210 manuals, 33 skills, 10 shared requirements, ownership and base isolation.");
    }
}
