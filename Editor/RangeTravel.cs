using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using CDSE.Core.Saves;

namespace Pywel;

internal static class RangeTravel
{
    const int TraceGroup = 21, StoneGroup = 22;
    const string Block = "KnowledgeSaveData";
    const string Discoveries = "DiscoveredLevelGimmickSceneObjectSaveData";
    const string SceneList = "_discoveredLevelGimmickSceneObjectSaveDataList";
    const string SceneType = "LevelGimmickSceneObjectElementSaveData";
    const string InfoKey = "_levelGimmickSceneObjectInfoKey", Uuid = "_sceneObjectUuid";

    static bool Coordinate(JsonElement value, out double number)
    {
        number = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out number) && double.IsFinite(number);
    }

    // Compute the selection from the local catalog, independently of marker filters and fog.
    static (HashSet<uint> Traces, HashSet<string> Stones) Covered(
        string home, double x, double z, int radius, bool traces, bool stones)
    {
        var actions = MapAction.All;
        if (actions.Length <= StoneGroup || actions[TraceGroup].Mode != "travel" || actions[StoneGroup].Mode != "icons")
            throw new InvalidDataException(Lang.Pick("地图目录中没有可用的传送点分组。", "No fast travel groups are available in the map catalog."));
        var scenes = actions[TraceGroup].Scenes.ToHashSet(StringComparer.Ordinal);
        var keys = actions[TraceGroup].Keys.ToHashSet();
        var traceKeys = new HashSet<uint>();
        var stoneIds = new HashSet<string>(StringComparer.Ordinal);
        string catalog = Path.Combine(home, "catalog");
        Dictionary<string, uint> nexus = !traces ? [] : JsonSerializer.Deserialize<Dictionary<string,uint>>(
            File.ReadAllBytes(Path.Combine(catalog, "nexus.json")))
            ?? throw new InvalidDataException(Lang.Pick("无法读取传送点知识编号。", "Cannot read the knowledge ID for this travel point."));
        using var points = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(catalog, "points.json")));
        if (points.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException(Lang.Pick("地图标记目录格式无效。", "Invalid map marker catalog format."));
        foreach (var entry in points.RootElement.EnumerateObject())
        {
            if (DlcContent.Hidden && DlcContent.Shared.Scenes.Contains(entry.Name)) continue;
            var row = entry.Value;
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() < 4 ||
                row[0].ValueKind != JsonValueKind.Number || !row[0].TryGetInt32(out int group))
                throw new InvalidDataException(Lang.Pick("地图标记目录格式无效。", "Invalid map marker catalog format."));
            if (!(group == TraceGroup && traces || group == StoneGroup && stones)) continue;
            if (!Coordinate(row[1], out double px) || !Coordinate(row[3], out double pz))
                throw new InvalidDataException(Lang.Pick("传送点的地图坐标无效。", "Invalid fast travel coordinates."));
            double dx = px - x, dz = pz - z;
            if (dx * dx + dz * dz > radius * radius) continue;
            if (group == StoneGroup)
            {
                stoneIds.Add(entry.Name);
                continue;
            }
            if (!nexus.TryGetValue(entry.Name, out uint key)) continue;
            if (!scenes.Contains(entry.Name) || !keys.Contains(key))
                throw new InvalidDataException(Lang.Pick("选区中的传送点与当前地图目录不匹配。", "The selected travel points do not match the current map catalog."));
            traceKeys.Add(key);
        }
        return (traceKeys, stoneIds);
    }

    static bool Option(JsonElement a, string name, bool fallback)
    {
        if (!a.TryGetProperty(name, out var value)) return fallback;
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException(Lang.Pick("传送点类别参数无效。", "Invalid fast travel type."));
        return value.GetBoolean();
    }

    public static string[] ActivateStones(SaveDocument staged, IReadOnlyCollection<string> scenes)
        => EditStones(staged, scenes, "enable");

    // A stone is a scene discovery. Its challenge lives in QuestSaveData, and
    // neither that challenge nor shared knowledge 1001032 is a per-stone flag.
    static string[] EditStones(SaveDocument staged, IReadOnlyCollection<string> scenes, string action)
    {
        if (scenes.Count == 0) return [];
        var actions = MapAction.All;
        if (actions.Length <= StoneGroup || actions[StoneGroup].Mode != "icons" ||
            actions[StoneGroup].Pivots is not { } pivots)
            throw new InvalidDataException(Lang.Pick("当前目录中没有可用的阿比斯标石。", "No Abyss Cressets are available in this catalog."));
        var allowed = actions[StoneGroup].Scenes.ToHashSet(StringComparer.Ordinal);
        if (scenes.Count > allowed.Count || scenes.Any(s => !allowed.Remove(s)))
            throw new InvalidDataException(Lang.Pick("阿比斯标石编号无效或重复。", "Invalid or duplicate Abyss Cresset ID."));

        var list = SaveRecords.Read(staged.blob, staged.Layout, Discoveries).Fields.Named(SceneList);
        int index = staged.Layout.TypeIndex(SceneType);
        var type = staged.Layout.Types[index];
        if (!list.Present || list.MetaKind != 6 || !type.Is(
            (InfoKey, "LevelGimmickSceneObjectInfoKey", 0, 4), (Uuid, "uint4", 0, 16),
            ("_fogPivotPosition", "float3", 0, 12), ("_isCompleted", "bool", 0, 1), ("_isDiscoverd", "bool", 0, 1)))
            throw new InvalidDataException(Lang.Pick("存档中的标石数据结构不受支持。", "This save uses an unsupported Cresset format."));

        var rows = new Dictionary<string, Dictionary<string, ReadOnlyMemory<byte>>>(StringComparer.Ordinal);
        foreach (var item in list.Elements(SceneType))
        {
            var values = RecordLists.Fields(staged.blob, type, item)
                ?? throw new InvalidDataException(Lang.Pick("无法读取场景发现记录。", "Cannot read discovery records."));
            if (!values.TryGetValue(InfoKey, out var key) || !values.TryGetValue(Uuid, out var uuid) ||
                !rows.TryAdd($"{BinaryPrimitives.ReadUInt32LittleEndian(key.Span)}:{Convert.ToHexStringLower(uuid.Span)}", values))
                throw new InvalidDataException(Lang.Pick("存在无效或重复的场景发现记录。", "Invalid or duplicate discovery record."));
        }
        var add = scenes.Where(s => action != "disable" && !rows.ContainsKey(s)).Order(StringComparer.Ordinal).ToArray();
        var remove = scenes.Where(s => action != "enable" && rows.ContainsKey(s)).ToArray();
        if (add.Length + remove.Length == 0) return [];
        byte[] Encode(int start) => RecordLists.ListBytes(start, type, index, rows.Values);
        if (!Encode(list.StartOffset).AsSpan().SequenceEqual(staged.blob.AsSpan(list.StartOffset, list.EndOffset - list.StartOffset)))
            throw new InvalidDataException(Lang.Pick("无法无损重建场景发现记录。", "Discovery records cannot be rebuilt without data loss."));

        foreach (string id in remove)
        {
            // A completed *quest* has no such flag. Preserve unusual rows that
            // independently record an object completion, as for opened chests.
            if (rows[id].TryGetValue("_isCompleted", out var done) && done.Span[0] != 0)
                throw new InvalidDataException(Lang.Pick("标石含独立的场景完成记录，无法安全移除。", "This Cresset has an independent completion record and cannot be safely removed."));
            rows.Remove(id);
        }
        foreach (string id in add)
        {
            var parts = id.Split(':');
            if (parts.Length != 2 || !uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var key) ||
                parts[1].Length != 32 || !pivots.TryGetValue(id, out string? pivot) || pivot.Length != 24)
                throw new InvalidDataException(Lang.Pick("阿比斯标石缺少有效的场景定位数据。", "Missing or invalid location data for the Abyss Cresset."));
            rows.Add(id, new()
            {
                [InfoKey] = BitConverter.GetBytes(key), [Uuid] = Convert.FromHexString(parts[1]),
                ["_fogPivotPosition"] = Convert.FromHexString(pivot)
            });
        }
        var candidate = RecordLists.RewriteRegions(staged.blob, n => new byte[n],
            [(list.StartOffset, list.EndOffset, Encode)]);
        staged.Transact(candidate, [Discoveries], (layout, _) =>
        {
            var after = SaveRecords.Read(candidate, layout, Discoveries).Fields.Named(SceneList);
            if (after.ListElements.Length != rows.Count || !Encode(after.StartOffset).AsSpan()
                .SequenceEqual(candidate.AsSpan(after.StartOffset, after.EndOffset - after.StartOffset)))
                throw new InvalidDataException(Lang.Pick("标石发现记录未通过回读校验。", "Cresset discovery failed verification."));
        });
        return [Discoveries];
    }

    public static void Apply(SaveDocument d, JsonElement a, string home)
    {
        var extent = new MapExtent(!DlcContent.Hidden);
        if (a.ValueKind != JsonValueKind.Object ||
            !a.TryGetProperty("x", out var vx) || !Coordinate(vx, out double x) || x < extent.West || x > extent.East ||
            !a.TryGetProperty("z", out var vz) || !Coordinate(vz, out double z) || z < extent.South || z > extent.North)
            throw new InvalidDataException(Lang.Pick("请选择地图范围内的位置。", "Select a location within the map."));
        if (!a.TryGetProperty("radius", out var size) || size.ValueKind != JsonValueKind.Number ||
            !size.TryGetInt32(out int radius) || radius is not (50 or 100 or 250 or 500))
            throw new InvalidDataException(Lang.Pick("传送点范围半径应为 50、100、250 或 500。", "Choose a fast travel radius of 50, 100, 250 or 500."));
        if (!a.TryGetProperty("action", out var command) || command.ValueKind != JsonValueKind.String ||
            command.GetString() is not ("enable" or "disable" or "invert"))
            throw new InvalidDataException(Lang.Pick("请选择启用、禁用或反向操作。", "Choose Enable, Disable or Invert."));

        bool traces = Option(a, "traces", true), stones = Option(a, "stones", false);
        if (!traces && !stones) throw new InvalidDataException(Lang.Pick("请至少选择一种传送点。", "Select at least one fast travel type."));
        var (covered, stoneIds) = Covered(home, x, z, radius, traces, stones);
        if (covered.Count == 0 && stoneIds.Count == 0) return;
        var expected = new Dictionary<uint, uint>(d.ReadKnowledge());
        string action = command.GetString()!;
        var enable = covered.Where(k => action != "disable" && expected.GetValueOrDefault(k) == 0).Order().ToArray();
        var disable = covered.Where(k => action != "enable" && expected.GetValueOrDefault(k) > 0).Order().ToArray();
        if (enable.Length + disable.Length + stoneIds.Count == 0) return;

        // Stage both groups against the same initial state, including pending
        // edits. A partially failed inversion must not reach the live history.
        var staged = new SaveDocument("travel-preview", [], (byte[])d.blob.Clone());
        if (enable.Length != 0) staged.EditKnowledgeKeys(enable, KnowledgeAction.Learn, 1);
        if (disable.Length != 0) staged.EditKnowledgeKeys(disable, KnowledgeAction.Unlearn, 1);
        foreach (uint key in enable) expected[key] = 1;
        foreach (uint key in disable) expected[key] = 0;
        var changed = new List<string>(2);
        if (enable.Length + disable.Length != 0) changed.Add(Block);
        changed.AddRange(EditStones(staged, stoneIds, action));
        if (changed.Count == 0) return;
        d.Transact(staged.blob, changed.ToArray(), (layout, _) =>
        {
            var block = SaveRecords.Read(staged.blob, layout, Block);
            var actual = SaveDocument.KnowledgeLevels(staged.blob, block);
            if (actual.Count != expected.Count ||
                expected.Any(p => !actual.TryGetValue(p.Key, out uint value) || value != p.Value))
                throw new InvalidDataException(Lang.Pick("传送点范围操作未通过回读校验。", "The area edit for fast travel failed verification."));
        });
    }
}
