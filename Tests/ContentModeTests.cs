using System.Text.Json;
using CDSE.Core.Saves;
using CDSE.Core.Catalogs;
using Pywel;

internal static class ContentModeTests
{
    public static void Run(string path, string home, string expansion, string backup)
    {
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("DLC content test failed: " + detail);
        }
        static JsonElement Json(object data) => JsonSerializer.SerializeToElement(data);
        var dlc = DlcContent.Shared;
        var s = new Session(expansion, backupHome: backup);
        SaveDocument Doc() => s.Active!.Main;
        JsonElement Read(string op) => Json(s.Read(op, Json(new {})));
        void Change(string op, object? args = null)
        {
            var input = JsonSerializer.SerializeToNode(args ?? new {})!.AsObject();
            input["revision"] = s.Revision;
            s.Change(op, Json(input));
        }
        void Reject(string op, object args)
        {
            var before = (s.Revision,Doc().BlobSha256);
            try { Change(op, args); }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            {
                Check(before == (s.Revision,Doc().BlobSha256), "failed edit changed state");
                return;
            }
            throw new InvalidOperationException("Base mode accepted DLC edit " + op);
        }
        DlcContent.Hidden = false;
        s.Open(path);
        var cfg = Read("config");
        var add = cfg.GetProperty("addable").Deserialize<uint[]>()!.Where(dlc.Items.Contains).ToArray();
        var gear = cfg.GetProperty("customizable").Deserialize<uint[]>()!.Where(dlc.Items.Contains).ToArray();
        var levels = cfg.GetProperty("levels").Deserialize<Dictionary<uint,uint>>()!;
        var ids = levels.Keys.Where(dlc.Knowledge.Contains).ToArray();
        var groups = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(expansion, "catalog","knowledge-groups.json")));
        var paths = groups.RootElement.GetProperty("paths").Deserialize<Dictionary<uint,uint[]>>()!;
        Check(levels.Keys.ToHashSet().SetEquals(paths.Keys) && paths.All(p =>
            KnowledgeCatalog.Shared.ItemPaths[p.Key].SequenceEqual(p.Value)), "client journal paths");
        Check(cfg.GetProperty("dlc").GetBoolean() && add.Length > 700 && gear.Length > 0 && ids.Length >= 594, "merged contents");
        var diving = Enumerable.Range(1005282, 8).Select(x => (uint)x).ToArray();
        void CheckRewards(uint[] expected)
        {
            Check(cfg.GetProperty("preorderItems").Deserialize<uint[]>()!.Order().SequenceEqual(expected), "reward filter");
            foreach (var reward in expected)
            {
                Check(cfg.GetProperty("customizable").Deserialize<uint[]>()!.Contains(reward), "customizable reward");
                foreach (var bag in new[] { 2, 8 })
                {
                    var original = Doc().BlobSha256;
                    int Count(SaveDocument d) => d.Items.Count(i => i.Key == reward && i.Bag == bag);
                    int count = Count(Doc());
                    Change("add", new { key = reward, bag, value = 1 });
                    var bytes = SaveContainer.Encode(File.ReadAllBytes(path), Doc().blob);
                    Check(Count(new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob)) == count + 1, "reward roundtrip " + reward);
                    Change("undo");
                    Check(Doc().BlobSha256 == original, "reward undo");
                }
            }
            Console.WriteLine($"PASS {expected.Length} pre-order rewards, both bags, roundtrip and undo");
        }
        CheckRewards([1001422, .. diving]);
        s = new Session(expansion, backupHome: backup);
        s.Open(path);
        var stages = cfg.GetProperty("dlcStages").Deserialize<uint[]>()!;
        Check(stages.Length >= 1509, "stage index");
        var key = add.First(k => ItemRules.Stack(k) > 1 && Doc().Items.All(i => i.Key != k));
        var batch = new { group = "all", action = "max", total = ids.Length, dlcOnly = true };
        var before = Doc().ReadKnowledge();
        var hash = Doc().BlobSha256;
        Change("knowledgeBatch", batch);
        var after = Doc().ReadKnowledge();
        Check(ids.All(k => after.GetValueOrDefault(k) >= levels[k]) &&
            before.Keys.Union(after.Keys).Where(k => !dlc.Knowledge.Contains(k)).All(k =>
                before.GetValueOrDefault(k) == after.GetValueOrDefault(k)), "DLC-only batch");
        Check(Json(s.Summary()).GetProperty("history").GetArrayLength()==1, "one undo per batch");
        Change("undo");
        Check(Doc().BlobSha256 == hash, "undo batch");
        Change("redo");
        Change("add", new {key, bag = 2, value = 1});
        Change("add", new {key, bag = 8, value = 1});
        var quest = QuestCatalog.Shared.Quests.Keys.First(k => dlc.Quests.Contains(k) &&
            !Journal.Read(Doc()).quests.ContainsKey(k));
        var mission = QuestCatalog.Shared.Missions.Values.First(m => m.Quest == quest && dlc.Missions.Contains(m.Key) &&
            m.Stages.Any(stages.Contains));
        var stage = mission.Stages.First(stages.Contains);
        Change("quest", new { kind="quest", key=quest, value=2 });
        Change("quest", new { kind="mission", key=mission.Key, value=2 });
        Change("quest", new { kind="stage", key=stage, value=5 });
        var packed = SaveContainer.Encode(File.ReadAllBytes(path), Doc().blob);
        var read = new SaveDocument(path, packed, SaveContainer.Decode(packed).Blob);
        Check(read.BlobSha256 == Doc().BlobSha256 && read.Items.Any(i=>i.Bag==2 && i.Key==key) &&
            read.Items.Any(i=>i.Bag==8 && i.Key==key), "inventory and personal storage");
        var log = Journal.Read(read);
        Check(log.quests[quest]==2 && log.missions[mission.Key]==2 && log.stages[stage]==5, "quest, objective and stage");
        DlcContent.Hidden = true;
        s = new Session(home, backupHome: backup, dlcAvailable:true);
        s.Open(path);
        cfg = Read("config");
        Check(!cfg.GetProperty("dlc").GetBoolean() && cfg.GetProperty("dlcAvailable").GetBoolean() &&
            !cfg.GetProperty("addable").Deserialize<uint[]>()!.Any(dlc.Items.Contains) &&
            !cfg.GetProperty("levels").Deserialize<Dictionary<uint,uint>>()!.Keys.Any(dlc.Knowledge.Contains) &&
            !cfg.GetProperty("journal").Deserialize<uint[]>()!.Any(dlc.Missions.Contains), "isolated base catalogs");
        CheckRewards([1001422]);
        foreach (var reward in diving) Reject("add", new { key = reward, bag=2, value=1 });
        Reject("add", new { key, bag=2, value=1 });
        Reject("learn", new { key=1007031, action="learn", value=1 });
        Reject("knowledgeBatch", batch);
        Reject("quest", new { kind="quest", key=quest, value=2 });
        Reject("quest", new { kind="mission", key=mission.Key, value=2 });
        Reject("quest", new { kind="stage", key=stage, value=5 });
        DlcContent.Hidden = false;
        Console.WriteLine($"PASS mode isolation, {add.Length} DLC addable items ({gear.Length} customizable), {ids.Length} new journal entries, {stages.Length} extra stages, compressed readback");
    }
}
