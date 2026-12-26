using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class QuestFlowTests
{
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Quest flow: " + detail);
    }

    public static void Run(string folder, string home, string dlcHome)
    {
        string path = Path.Combine(folder, "save.save");
        GameGuard.Running(path);
        var original = File.ReadAllBytes(path);
        var hidden = DlcContent.Hidden;
        try
        {
            TestMode(path, original, home, false);
            if (LocalAssets.Installed(home)?.HasDlc == true) TestMode(path, original, dlcHome, true);
        }
        finally { DlcContent.Hidden = hidden; }
        Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "test changed the save copy on disk");
    }

    static void TestMode(string path, byte[] original, string home, bool dlc)
    {
        DlcContent.Hidden = !dlc;
        var s = new Session(home, backupHome: GameGuard.TestDirectory);
        s.Open(path);
        SaveDocument Doc() => s.Active!.Main;
        QuestFlow.Row[] Rows() => JsonSerializer.SerializeToElement(s.Read("questFlows",
            JsonSerializer.SerializeToElement(new { }))).Deserialize<QuestFlow.Row[]>()!;
        void Change(string op, object? args = null)
        {
            var data = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
            data["revision"] = s.Revision;
            s.Change(op, JsonSerializer.SerializeToElement(data));
        }
        void Reject(params uint[] keys)
        {
            var before = (s.Revision, Doc().BlobSha256);
            try { Change("questFlow", new { keys }); }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or ArgumentOutOfRangeException)
            {
                Check(before == (s.Revision, Doc().BlobSha256), "invalid flow changed save or history");
                return;
            }
            throw new InvalidOperationException("Quest flow accepted " + string.Join(',', keys));
        }
        var catalog = QuestCatalog.Shared;
        var expansion = DlcContent.Shared;
        var rows = Rows();
        bool Visible(uint k) => dlc || !expansion.Quests.Contains(k) && !catalog.Tree(k).Any(expansion.Missions.Contains);
        var order = catalog.Chapters.SelectMany(c => c.Quests)
            .Concat(catalog.Regions.SelectMany(r => r.Sections).SelectMany(section => section.Quests)).Where(Visible);
        Check(order.SequenceEqual(rows.Select(r => r.key)), "chapter/section order or DLC visibility");
        var saved = Doc().ReadQuestJournal();
        foreach (var r in rows)
        {
            var missions = catalog.Tree(r.key).ToArray();
            var links = missions.SelectMany(k => catalog.Missions[k].Branches.Select(b => (k, b.Target))).ToHashSet();
            var stages = missions.SelectMany(k => catalog.Missions[k].Stages).ToHashSet();
            Check(missions.SequenceEqual(r.missions) && links.SetEquals(r.edges.Select(e => (e[0], e[1]))) &&
                stages.SetEquals(r.stages.Concat(r.keptStages)) && !r.stages.Intersect(r.keptStages).Any() &&
                !r.stages.Any(k => saved.ConnectedStages.Contains(k) || saved.Stage(k) is QuestStatus.Closed or QuestStatus.Unknown ||
                    catalog.SharedStages.TryGetValue(k, out var owners) && owners.Except(missions).Any()), "objective links and stage ownership");
        }
        Reject();
        Reject(uint.MaxValue);
        Reject(rows[0].key, rows[0].key);
        Reject(rows.First(r => r.kind == "main").key, rows.First(r => r.kind == "faction").key);
        if (!dlc)
        {
            Reject(catalog.Quests.Keys.First(expansion.Quests.Contains));
            Reject(catalog.Quests.Keys.First(k => !expansion.Quests.Contains(k) && !Visible(k)));
        }
        var groups = rows.GroupBy(r => (r.kind, r.chapter, r.region, r.section, r.faction)).Select(g => g.ToArray()).ToArray();
        var gap = groups.First(g => g.Length >= 3);
        Reject(gap[0].key, gap[2].key);
        var unresolved = rows.FirstOrDefault(r => !r.completed && r.conditional.Any(k => saved.Mission(k) == QuestStatus.NotStarted));
        if (unresolved != null)
        {
            Check(unresolved.blocked != null, "unresolved conditional branch");
            Reject(unresolved.key);
        }

        // Work with a real contiguous group, including its completed entries.
        var group = groups.Where(g => g.Length >= 2 && g.All(r => r.blocked == null))
            .OrderByDescending(g => g.Count(r => !r.completed && r.stages.Length != 0)).First();
        Check(group.Any(r => !r.completed), "no pending flow in test save");
        var keys = group.Select(r => r.key).ToArray();
        var pending = group.Where(r => !r.completed).ToArray();
        var before = Doc().BlobSha256;
        var lobby = s.Active!.Lobby?.BlobSha256;
        var journal = Journal.Read(Doc());
        var tags = Doc().ReadUsedTags();
        var summary = JsonSerializer.SerializeToElement(s.Summary());
        Check(summary.GetProperty("history").GetArrayLength() == 0, "dirty test session");
        Change("questFlow", new { keys });
        string changed = Doc().BlobSha256;
        Check(changed != before && JsonSerializer.SerializeToElement(s.Summary()).GetProperty("history").GetArrayLength() == 1,
            "one operation per batch");
        var bytes = SaveContainer.Encode(original, Doc().blob);
        var round = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
        var after = round.ReadQuestJournal();
        var data = Journal.Read(round);
        var newTags = round.ReadUsedTags();
        static bool Only(Dictionary<uint, byte> prior, Dictionary<uint, byte> next, IEnumerable<uint> changed)
        {
            var expected = new Dictionary<uint, byte>(prior);
            foreach (uint key in changed) expected[key] = 5;
            return expected.OrderBy(p => p.Key).SequenceEqual(next.OrderBy(p => p.Key));
        }
        Check(round.BlobSha256 == changed && Only(journal.quests, data.quests, keys) &&
            Only(journal.missions, data.missions, pending.SelectMany(r => r.missions)) &&
            Only(journal.stages, data.stages, pending.SelectMany(r => r.stages)) &&
            tags.All(p => !p.Value.Except(newTags[p.Key]).Any()) && journal.last == data.last && journal.trace == data.trace &&
            after.ConnectedStages.SetEquals(saved.ConnectedStages) && s.Active!.Lobby?.BlobSha256 == lobby,
            "round-trip, unrelated journal rows, tags, links or lobby");
        foreach (uint k in pending.SelectMany(r => r.stages).Where(k => !saved.Stages.ContainsKey(k)))
            Check(after.Stages[k] is { State: 5, Count: 1, Completed: > 0, Branched: > 0 }, "new stage fields");
        Change("questFlow", new { keys });
        Check(Doc().BlobSha256 == changed && JsonSerializer.SerializeToElement(s.Summary()).GetProperty("history").GetArrayLength() == 1,
            "completed batch was not idempotent");
        Change("historyToggle", new { index = 0, enabled = false });
        Check(Doc().BlobSha256 == before, "disable complete batch");
        Change("historyToggle", new { index = 0, enabled = true });
        Check(Doc().BlobSha256 == changed, "restore complete batch");
        Change("undo");
        Check(Doc().BlobSha256 == before, "one-step undo");
        Change("redo");
        Check(Doc().BlobSha256 == changed, "one-step redo");

        s.Open(path);
        var single = rows.FirstOrDefault(r => !r.completed && r.blocked == null && expansion.Quests.Contains(r.key) == dlc) ?? pending[0];
        Change("questFlow", new { keys = new[] { single.key } });
        Check(Doc().ReadQuestJournal().Quest(single.key) == QuestStatus.Completed, "single flow");
        Change("undo");
        Check(Doc().BlobSha256 == before, "single undo");
        // Closing an otherwise valid branch must prevent the entire group, even
        // if an earlier quest in the submitted range would have been editable.
        uint mission = pending.Last().missions.First();
        if (!saved.Missions.ContainsKey(mission)) Change("quest", new { kind = "mission", key = mission, value = 2 });
        Change("quest", new { kind = "mission", key = mission, value = 4 });
        Reject(keys);
        Console.WriteLine($"PASS quest flows: {rows.Length} quests, {keys.Length} selected, DLC={dlc}");
    }
}
