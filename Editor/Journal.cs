using System.Buffers.Binary;
using System.Text.Json.Nodes;
using CDSE.Core.Saves;

namespace Pywel;

/// <summary>Single journal rows. Checkpoint recovery and its dependent rows are separate actions.</summary>
internal static class Journal
{
    private const string Block = "QuestSaveData";
    private sealed record Table(string List, string Row, string Key, string KeyType);
    private static readonly Table Quest = new("_questStateList", "QuestStateData", "_questKey", "QuestKey");
    private static readonly Table Mission = new("_missionStateList", "MissionStateData", "_key", "MissionKey");
    private static readonly Table Stage = new("_stageStateData", "StageStateData", "_key", "StageKey");
    private static Table Select(string kind) => kind switch
    {
        "quest" => Quest, "mission" => Mission, "stage" => Stage,
        _ => throw new ArgumentException(Lang.Pick("请选择任务、目标或阶段。", "Select a quest, objective or stage."))
    };

    public sealed record Data(Dictionary<uint, byte> quests, Dictionary<uint, byte> missions,
        Dictionary<uint, byte> stages, uint? last, uint? trace);

    private static uint Id(byte[] raw, Table table, SaveField row) =>
        checked((uint)row.ChildFields.Named(table.Key).Scalar(raw, table.KeyType, 4));
    private static byte State(byte[] raw, SaveField row) =>
        row.ChildFields.Named("_state") is { Present: true } field ? (byte)field.Scalar(raw, "QuestStateType", 1) : (byte)0;

    private static Dictionary<uint, byte> States(byte[] raw, Table table, SaveField list)
    {
        var result = new Dictionary<uint, byte>(list.ListElements.Length);
        foreach (var row in list.Elements(table.Row))
        {
            uint key = Id(raw, table, row);
            if (!result.TryAdd(key, State(raw, row))) throw new InvalidDataException(Lang.Pick($"{table.Row} 存在重复编号 {key}。", $"Duplicate ID {key} in {table.Row}."));
        }
        return result;
    }

    public static Data Read(SaveDocument doc)
    {
        var raw = doc.blob;
        var fields = SaveRecords.Read(raw, doc.Layout, Block).Fields;
        uint? Optional(string name, string type) => fields.Named(name) is { Present: true } f ? (uint)f.Scalar(raw, type, 4) : null;
        // The checkpoint catalog covers only a fraction of saved stage IDs. Include all of them.
        return new(States(raw, Quest, fields.Named(Quest.List)), States(raw, Mission, fields.Named(Mission.List)),
            States(raw, Stage, fields.Named(Stage.List)), Optional("_lastCompletedMainQuestKey", Quest.KeyType),
            Optional("_savedTraceMissionKey", Mission.KeyType));
    }

    private static int Find(byte[] raw, Table table, SaveField list, uint key)
    {
        int found = -1;
        var rows = list.Elements(table.Row);
        for (int i = 0; i < rows.Length; i++)
        {
            if (Id(raw, table, rows[i]) != key) continue;
            if (found != -1) throw new InvalidDataException(Lang.Pick($"{table.Row} 存在重复编号 {key}。", $"Duplicate ID {key} in {table.Row}."));
            found = i;
        }
        return found;
    }

    public static string PathFor(SaveDocument doc, string kind, uint key)
    {
        var table = Select(kind);
        var list = SaveRecords.Read(doc.blob, doc.Layout, Block).Fields.Named(table.List);
        int i = Find(doc.blob, table, list, key);
        if (i < 0) throw new InvalidOperationException(Lang.Pick("当前存档中还没有这条记录。", "This record does not exist in the current save."));
        return $"b{doc.Layout.Blocks.Single(b => b.Name == Block).Index}/{list.FieldIndex}/{i}";
    }

    private static void CheckNew(Table table, uint key, byte state)
    {
        var catalog = QuestCatalog.Shared;
        if (!(table == Quest ? catalog.Quests.ContainsKey(key) :
              table == Mission ? catalog.Missions.ContainsKey(key) : catalog.Stages.Contains(key)))
            throw new InvalidOperationException(Lang.Pick("此编号不在任务目录中，无法凭空添加记录。", "The ID is not in the quest catalog. Cannot create a record for it."));
        if (state is not (2 or 5)) throw new InvalidOperationException(Lang.Pick("新增记录仅支持进行中或已完成。", "New records must be in progress or completed."));
        if (!DlcContent.Hidden) return;
        var dlc = DlcContent.Shared;
        DlcContent.Refuse(table == Quest ? dlc.Quests.Contains(key) : table == Mission ?
            dlc.Missions.Contains(key) || dlc.Quests.Contains(catalog.Missions[key].Quest) :
            catalog.Missions.Values.Where(m => m.Stages.Contains(key)).All(m => dlc.Missions.Contains(m.Key) || dlc.Quests.Contains(m.Quest)));
    }

    // Match the clock used by the game's journal, never the machine's wall clock.
    internal static ulong Timestamp(byte[] raw, SaveObject block)
    {
        var saved = ChallengeState.Read(raw, block);
        ulong time = saved.Quest.Values.Concat(saved.Mission.Values)
            .Select(r => Math.Max(r.Branched ?? 0, r.Completed ?? 0)).DefaultIfEmpty().Max();
        return time is > 0 and < (1UL << 63) ? time : throw new InvalidDataException(Lang.Pick("找不到可用的任务时间戳。", "No valid quest timestamp was found."));
    }

    private static Dictionary<string, ScalarValue> RecordChanges(byte[] raw, Table table,
        SaveField? row, uint key, byte state, ulong timestamp)
    {
        var changes = new Dictionary<string, ScalarValue>
        {
            [table.Key] = new(table.KeyType, 4, key),
            ["_state"] = new("QuestStateType", 1, state),
            ["_completedTime"] = state == 5 ? new("uint64", 8, timestamp) : ScalarValue.Remove
        };
        if (table == Mission && state is 2 or 5)
        {
            var start = QuestRecovery.StartedMission(key, null, timestamp, branch: true);
            var finish = QuestRecovery.ClosedMission(key, null, timestamp);
            // The game also writes placeholders containing only the ID and alarm flag.
            if (row == null || (!row.ChildFields.Named("_state").Present && !row.ChildFields.Named("_usedTagList").Present))
                changes = state == 2 ? start : finish;
            else
            {
                // Retain custom tags, progress counters, UI state and other fields. Adjust only
                // the two lifecycle tags and fill the branch time when the row lacks it.
                var tags = row.ChildFields.Named("_usedTagList");
                if (tags.Present && (tags.MetaKind != 3 || tags.MetaSize != 4 || tags.TypeName != "StringInfoKey"))
                    throw new InvalidDataException(Lang.Pick("无法识别此任务的触发标记。", "Unknown quest trigger flag."));
                var old = new List<uint>();
                if (tags.Present)
                    for (int pos = tags.StartOffset + 5; pos < tags.EndOffset; pos += 4)
                        old.Add(BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(pos)));
                var started = start["_usedTagList"].Elements!;
                var completed = finish["_usedTagList"].Elements!;
                uint[] next = state == 5 ? old.Union(completed).ToArray() :
                    old.Except(completed.Except(started)).Union(started).ToArray();
                if (!old.SequenceEqual(next)) changes["_usedTagList"] = new("StringInfoKey", 4, 0, next);
                if (!row.ChildFields.Named("_branchedTime").Present) changes["_branchedTime"] = new("uint64", 8, timestamp);
                changes["_delayedTime"] = changes["_delayedFromMissionKey"] = ScalarValue.Remove;
            }
        }
        return changes;
    }

    // The batch writer shares the single-row mission tag and placeholder rules, but
    // emits one list edit for each table so no intermediate journal is ever adopted.
    internal static ListEdit CompleteRows(byte[] raw, SaveObject block, string kind, uint[] keys, ulong timestamp)
    {
        var table = Select(kind);
        var list = block.Fields.Named(table.List);
        var rows = list.Elements(table.Row).ToDictionary(r => Id(raw, table, r));
        var edits = new Dictionary<uint, Dictionary<string, ScalarValue>>();
        foreach (uint key in keys)
        {
            var row = rows.GetValueOrDefault(key);
            var changes = RecordChanges(raw, table, row, key, 5, timestamp);
            if (table == Quest)
            {
                if (row == null || !row.ChildFields.Named("_branchedTime").Present)
                    changes["_branchedTime"] = new("uint64", 8, timestamp);
                changes["_delayTime"] = ScalarValue.Remove;
            }
            edits.Add(key, changes);
        }
        return new(list, table.Row, table.Key, edits);
    }

    // Stages may contain names and nested character lists. Re-encode the selected
    // object alone, after requiring an unchanged round trip with all links intact.
    private static byte[] UpdateStage(byte[] raw, ParcLayout layout, SaveField list, SaveField? row,
        uint key, byte state, ulong timestamp)
    {
        int start = row?.StartOffset ?? list.EndOffset;
        var json = row == null ? QuestRecovery.NewStage(key, timestamp) : SaveDocument.ObjectJson(raw, row, "stage", texts: true);
        byte[] Pack() => SaveDocument.ObjectBytes(layout, json, start, "stage", texts: true);
        if (row != null && !raw.AsSpan(start, row.EndOffset - start).SequenceEqual(Pack()))
            throw new InvalidDataException(Lang.Pick("阶段中存在无法无损写回的数据，已取消修改。", "The stage contains data that cannot be preserved. The edit was canceled."));
        if (state == 5) QuestRecovery.CloseStage(json, timestamp);
        else
        {
            json["_state"] = JsonValue.Create(state);
            json.Remove("_completedTime");
            if (state == 2 && !json.ContainsKey("_branchedTime")) json["_branchedTime"] = JsonValue.Create(timestamp);
        }
        var regions = new List<(int Start, int End, byte[] Value)>();
        if (row == null)
            regions.Add((list.StartOffset + 1, list.StartOffset + 5, BitConverter.GetBytes(list.ListElements.Length + 1)));
        regions.Add((start, row?.EndOffset ?? start, Pack()));
        return RecordLists.Relocate(raw, regions, size => new byte[size]);
    }

    public static void Set(SaveDocument doc, string kind, uint key, byte state)
    {
        if (DlcContent.Hidden)
        {
            var dlc = DlcContent.Shared;
            DlcContent.Refuse(kind == "quest" && dlc.Quests.Contains(key) || kind == "mission" &&
                (dlc.Missions.Contains(key) || QuestCatalog.Shared.Missions.TryGetValue(key, out var m) && dlc.Quests.Contains(m.Quest)));
        }
        if (state > 5) throw new ArgumentOutOfRangeException(nameof(state), Lang.Pick("状态值应在 0 到 5 之间。", "Status must be between 0 and 5."));
        if (doc.DamagedRows > 0) throw new InvalidDataException(Lang.Pick("存档中有损坏的任务记录，请先修复后再修改任务。", "Repair the damaged quest records before editing quests."));
        var table = Select(kind);
        var raw = doc.blob;
        var block = SaveRecords.Read(raw, doc.Layout, Block);
        var list = block.Fields.Named(table.List);
        if (!list.Present || list.MetaKind != 6) throw new InvalidDataException(Lang.Pick("此存档的任务表结构不受支持。", "Unsupported quest table structure."));
        var expected = States(raw, table, list);
        if (expected.GetValueOrDefault(key) == state) return;
        int index = Find(raw, table, list, key);
        SaveField? row = index < 0 ? null : list.ListElements[index];
        if (row == null) CheckNew(table, key, state);
        ulong time = state is 2 or 5 ? Timestamp(raw, block) : 0;
        var candidate = table == Stage ? UpdateStage(raw, doc.Layout, list, row, key, state, time) :
            RecordLists.Rewrite(raw, doc.Layout, size => new byte[size],
                new ListEdit(list, table.Row, table.Key, new() { [key] = RecordChanges(raw, table, row, key, state, time) }));
        expected[key] = state;
        doc.Transact(candidate, [Block], (layout, _) =>
        {
            var written = SaveRecords.Read(candidate, layout, Block);
            var actual = States(candidate, table, written.Fields.Named(table.List));
            if (!expected.SequenceEqual(actual))
                throw new InvalidDataException(Lang.Pick("任务表的写入校验失败，改动已取消。", "The quest table failed verification. The edit was canceled."));
        });
    }
}
