using System.Globalization;
using System.Text.Json;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// A journal group describes display order. Only the mission branches are actual
// graph edges. Do not infer prerequisites from quest numbers or nearby names.
internal static class QuestFlow
{
    const string Block = "QuestSaveData";
    static QuestCatalog Catalog => QuestCatalog.Shared;

    public sealed record Row(uint key, string kind, uint chapter, uint region, int section, uint faction, uint sectionKnowledge,
        uint[] missions, uint[][] edges, uint[] conditional, uint[] stages, uint[] keptStages,
        bool completed, string? blocked);

    sealed record LocalMission(uint quest, string code, uint[] children, uint[] stages);

    static IEnumerable<uint> Order() => Catalog.Chapters.SelectMany(c => c.Quests)
        .Concat(Catalog.Regions.SelectMany(r => r.Sections).SelectMany(s => s.Quests));

    public static Row[] List(SaveDocument doc, string home) => Rows(doc.ReadQuestJournal(), home);

    // Cross-check the pinned graph with this installation. An update may have
    // added a mission or an additional owner of a stage since the graph was built.
    static Row[] Rows(QuestJournalState saved, string home)
    {
        byte[] Load(string table) => File.ReadAllBytes(Path.Combine(home, "catalog", table + ".json"));
        using var quests = JsonDocument.Parse(Load("quests"));
        using var stages = JsonDocument.Parse(Load("stages"));
        var codes = quests.RootElement.EnumerateObject().ToDictionary(p => uint.Parse(p.Name, CultureInfo.InvariantCulture),
            p => p.Value.GetProperty("code").GetString());
        var installed = stages.RootElement.EnumerateObject().Select(p => uint.Parse(p.Name, CultureInfo.InvariantCulture)).ToHashSet();
        var live = JsonSerializer.Deserialize<Dictionary<uint, LocalMission>>(Load("missions"))
            ?? throw new InvalidDataException(Pick("缺少任务目标目录。", "Missing objective catalog."));
        var inQuest = live.ToLookup(p => p.Value.quest, p => p.Key);
        var owners = live.SelectMany(p => p.Value.stages.Select(stage => (stage, p.Key))).ToLookup(p => p.stage, p => p.Key);
        var dlc = DlcContent.Shared;
        var sections = Catalog.Regions.SelectMany(region => region.Sections.Select(section =>
            (region.Key, section.Index, section.Knowledge))).ToDictionary(p => (p.Key, p.Index), p => p.Knowledge);
        var rows = new List<Row>();
        foreach (uint key in Order())
        {
            var quest = Catalog.Quests[key];
            var tree = Catalog.Tree(key).ToArray();
            if (DlcContent.Hidden && (dlc.Quests.Contains(key) || tree.Any(dlc.Missions.Contains))) continue;
            if (!codes.TryGetValue(key, out string? code)) continue;
            var members = tree.ToHashSet();
            var missions = tree.Select(k => Catalog.Missions[k]).ToArray();
            var links = missions.SelectMany(m => m.Branches.Select(b => (m.Key, b.Target, b.Condition))).ToArray();
            var edges = links.Select(b => (b.Key, b.Target)).Distinct().Select(e => new[] { e.Key, e.Target }).ToArray();
            var conditional = links.Where(b => b.Condition != 0).Select(b => b.Target).Distinct().ToArray();
            bool complete = saved.Quest(key) == QuestStatus.Completed;
            string? blocked = null;
            if (saved.DamagedMissions.Count != 0)
                blocked = Pick("请先修复损坏的任务记录。", "Repair damaged mission records first.");
            else if (code != quest.InternalName || tree.Length == 0 || members.Count != tree.Length ||
                !members.SetEquals(inQuest[key]) || links.Any(b => !members.Contains(b.Target)) ||
                missions.Any(m => m.Quest != key || !live.TryGetValue(m.Key, out var local) ||
                    local.code != m.InternalName || !local.children.SequenceEqual(m.Children) || !local.stages.SequenceEqual(m.Stages)))
                blocked = Pick("游戏目录与任务流程不一致。", "This quest no longer matches the installed mission graph.");
            else if (!complete)
            {
                // Independent parallel goals are not alternatives. No condition
                // interpreter exists here, so never start an unchosen branch.
                if (saved.Quest(key) is QuestStatus.Closed or QuestStatus.Unknown ||
                    tree.Any(k => saved.Mission(k) is QuestStatus.Closed or QuestStatus.Unknown))
                    blocked = Pick("包含已关闭或状态未知的任务分支。", "This flow contains a closed or unknown branch.");
                else if (conditional.Any(k => saved.Mission(k) is QuestStatus.NotStarted or QuestStatus.Delayed &&
                    !links.Any(b => b.Target == k && b.Condition == 0)))
                    blocked = Pick("存在尚未触发的条件分支，请先在游戏中推进。", "Resolve the pending conditional branches in the game first.");
            }

            // Never claim stages belonging to other missions, including missions
            // outside the pinned graph. Preserve closed, unknown and linked rows.
            var related = missions.SelectMany(m => m.Stages).Distinct().ToArray();
            var safe = related.Where(k => installed.Contains(k) && !saved.ConnectedStages.Contains(k) &&
                saved.Stage(k) is not (QuestStatus.Closed or QuestStatus.Unknown) &&
                owners[k].All(members.Contains) &&
                (!Catalog.SharedStages.TryGetValue(k, out var others) || others.All(members.Contains))).ToArray();
            rows.Add(new(key, quest.Kind, quest.Chapter, quest.Region, quest.Section, quest.Faction,
                quest.IsMain ? 0 : sections.GetValueOrDefault((quest.Region, quest.Section)),
                tree, edges, conditional, safe, related.Except(safe).ToArray(), complete, blocked));
        }
        return rows.ToArray();
    }

    static InvalidOperationException InvalidSelection() => new(Pick(
        "请选择同一章或同一小节中连续的任务。", "Select consecutive quests in a single chapter or section."));

    static Row[] Select(JsonElement args, Row[] rows)
    {
        if (!args.TryGetProperty("keys", out var selected) || selected.ValueKind != JsonValueKind.Array ||
            selected.GetArrayLength() == 0 || selected.GetArrayLength() > rows.Length) throw InvalidSelection();
        var keys = new HashSet<uint>();
        foreach (var value in selected.EnumerateArray())
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetUInt32(out uint key) || !keys.Add(key))
                throw InvalidSelection();
        var start = Array.FindIndex(rows, r => keys.Contains(r.key));
        if (start < 0 || start + keys.Count > rows.Length) throw InvalidSelection();
        var first = rows[start];
        var batch = rows[start..(start + keys.Count)];
        if (batch.Any(r => !keys.Contains(r.key) || r.kind != first.kind || r.chapter != first.chapter ||
            r.region != first.region || r.section != first.section || r.faction != first.faction)) throw InvalidSelection();
        // A completed quest may contain legitimately closed alternatives. A
        // selection spanning it must not rewrite them or its original timestamps.
        var pending = batch.Where(r => !r.completed).ToArray();
        foreach (var row in pending)
            if (row.blocked != null) throw new InvalidOperationException($"#{row.key} {row.blocked}");
        return pending;
    }

    public static void Complete(SaveDocument doc, JsonElement args, string home)
    {
        if (doc.DamagedRows != 0)
            throw new InvalidDataException(Pick("请先修复损坏的任务记录。", "Repair damaged mission records first."));
        var raw = doc.blob;
        var block = SaveRecords.Read(raw, doc.Layout, Block);
        var before = QuestJournalState.Read(raw, doc.Layout, block);
        var batch = Select(args, Rows(before, home));
        if (batch.Length == 0) return;
        var quests = batch.Select(r => r.key).ToArray();
        var missions = batch.SelectMany(r => r.missions).Distinct().Where(k => before.Mission(k) != QuestStatus.Completed).ToArray();
        var stages = batch.SelectMany(r => r.stages).Distinct().Where(k => before.Stage(k) != QuestStatus.Completed).ToArray();
        var timestamp = Journal.Timestamp(raw, block);
        var edits = new List<ListEdit> { Journal.CompleteRows(raw, block, "quest", quests, timestamp) };
        if (missions.Length > 0) edits.Add(Journal.CompleteRows(raw, block, "mission", missions, timestamp));
        var regions = RecordLists.Regions(raw, doc.Layout, edits).ToList();
        var stageList = block.Fields.Named("_stageStateData");
        var added = stages.Where(k => !before.Stages.ContainsKey(k)).ToArray();
        if (stages.Length > 0)
        {
            var plan = new CheckpointPlan(CheckpointAction.Skip, quests[0], 0, [], missions, [], [], added,
                stages.Except(added).ToArray(), [], [], [], false);
            regions.AddRange(QuestRecovery.StageRegions(raw, doc.Layout, stageList, plan, timestamp, completeAdded: true));
        }
        byte[] candidate = RecordLists.RewriteRegions(raw, size => new byte[size], regions);
        doc.Transact(candidate, [Block], (layout, _) =>
        {
            var written = SaveRecords.Read(candidate, layout, Block);
            var after = QuestJournalState.Read(candidate, layout, written);
            if (!Verified(before.Quests, after.Quests, quests, timestamp) ||
                !Verified(before.Missions, after.Missions, missions, timestamp) ||
                !Verified(before.Stages, after.Stages, stages, timestamp) ||
                written.Fields.Named("_stageStateData").ListElements.Length != stageList.ListElements.Length + added.Length ||
                !after.ConnectedStages.SetEquals(before.ConnectedStages) || after.DamagedMissions.Count != 0 ||
                after.TraceMission != before.TraceMission || after.LastCompletedMainQuest != before.LastCompletedMainQuest)
                throw new InvalidDataException(Pick("任务流程写入校验失败，改动已取消。", "Quest flow verification failed. Changes canceled."));
        });
    }

    static bool Verified(IReadOnlyDictionary<uint, JournalRecord> before, IReadOnlyDictionary<uint, JournalRecord> after,
        uint[] pending, ulong timestamp)
    {
        var changed = pending.ToHashSet();
        return after.Count == before.Count + changed.Count(k => !before.ContainsKey(k)) &&
            changed.All(k => after.TryGetValue(k, out var row) && row.State == 5 && row.Completed == timestamp) &&
            before.All(p => changed.Contains(p.Key) || after.TryGetValue(p.Key, out var row) && p.Value == row);
    }
}
