using System.Text.Json;
using CDSE.Core.Saves;

namespace Pywel;

internal static class RangeTravel
{
    const int TraceGroup = 21, StoneGroup = 22;
    sealed record Point(string Id, uint Key, string Pivot, double X, double Z, bool Stone);

    static InvalidDataException Invalid() => new(Lang.Pick("传送点编号重复、无效或与当前地图目录不匹配。",
        "Invalid or duplicate fast travel ID, or a mismatch with the active map catalog."));

    static bool Coordinate(JsonElement value, out double number)
    {
        number = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out number) && double.IsFinite(number);
    }

    static bool Located(MapState map, string scene) => map.Discoveries.TryGetValue(scene, out var row) &&
        row.Pivot is { Length: 24 } and not "000000000000000000000000";

    static bool Unlocked(MapState map, string scene, uint key) =>
        Located(map, scene) && map.Knowledge.GetValueOrDefault(key) > 0;

    static bool Lit(MapState map, string scene, uint mission) =>
        Located(map, scene) && map.Progress.Mission.GetValueOrDefault(mission)?.State == 5;

    // The two arrays in MapAction aren't paired by index. The installed scene
    // table (nexus.json) is the only source of the scene-to-knowledge mapping.
    static Dictionary<uint, string> Nexus(string home, bool required)
    {
        var file = Path.Combine(home, "catalog", "nexus.json");
        if (!required && !File.Exists(file)) return [];
        var action = MapAction.All[TraceGroup];
        var keys = action.Keys.ToHashSet();
        var ids = action.Scenes.ToHashSet(StringComparer.Ordinal);
        var result = new Dictionary<uint, string>();
        using var data = JsonDocument.Parse(File.ReadAllBytes(file));
        foreach (var entry in data.RootElement.EnumerateObject())
        {
            if (DlcContent.Hidden && DlcContent.Shared.Scenes.Contains(entry.Name)) continue;
            if (entry.Value.ValueKind != JsonValueKind.Number || !entry.Value.TryGetUInt32(out uint key) ||
                !ids.Remove(entry.Name) || !keys.Contains(key) || !result.TryAdd(key, entry.Name)) throw Invalid();
        }
        return result;
    }

    public static uint[] ActiveTraces(MapState map, string home) =>
        Nexus(home, false).Where(p => Unlocked(map, p.Value, p.Key)).Select(p => p.Key).ToArray();

    public static string[] ActiveStones(MapState map) =>
        (MapAction.All[StoneGroup].SceneRoots ?? throw Invalid())
            .Where(p => Lit(map, p.Key, p.Value)).Select(p => p.Key).ToArray();

    // _fogPivotPosition is a horizontal displacement in metres, varying even
    // for the same scene across natural saves. Supply a small local offset only
    // where none exists. Never use absolute world coordinates in this field.
    const string NexusPivot = "0000803f0000000000000000"; // float3(1,0,0)
    static IEnumerable<Point> Points(string home, bool traces, bool stones)
    {
        var nexus = !traces ? new Dictionary<string, uint>() :
            Nexus(home, true).ToDictionary(p => p.Value, p => p.Key, StringComparer.Ordinal);
        var cressets = MapAction.All[StoneGroup];
        var allowed = cressets.Scenes.ToHashSet(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(home, "catalog", "points.json")));
        foreach (var entry in doc.RootElement.EnumerateObject())
        {
            string id = entry.Name;
            if (DlcContent.Hidden && DlcContent.Shared.Scenes.Contains(id)) continue;
            var row = entry.Value;
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() < 4 ||
                row[0].ValueKind != JsonValueKind.Number || !row[0].TryGetInt32(out int group)) throw Invalid();
            if (!(group == TraceGroup && traces || group == StoneGroup && stones)) continue;
            if (!Coordinate(row[1], out double x) || !Coordinate(row[2], out _) || !Coordinate(row[3], out double z))
                throw Invalid();
            if (group == StoneGroup)
            {
                if (!allowed.Remove(id) || cressets.SceneRoots?.TryGetValue(id, out uint mission) != true ||
                    cressets.ChallengeRoots?.Contains(mission) != true || cressets.Pivots?.TryGetValue(id, out string? pivot) != true ||
                    pivot is not { Length: 24 } || pivot == "000000000000000000000000") throw Invalid();
                yield return new(id, mission, pivot.ToLowerInvariant(), x, z, true);
            }
            else if (nexus.Remove(id, out uint key))
            {
                yield return new(id, key, NexusPivot, x, z, false);
            }
        }
        if (nexus.Count > 0 || stones && allowed.Count > 0) throw Invalid();
    }

    public static void SetAll(SaveDocument d, string home, int group, string action)
    {
        if (group is not (TraceGroup or StoneGroup)) throw Invalid();
        Change(d, Points(home, group == TraceGroup, group == StoneGroup).ToArray(), action);
    }

    public static void Set(SaveDocument d, string home, IReadOnlyCollection<uint> traces,
        IReadOnlyCollection<string> stones, string action)
    {
        var keys = traces.ToHashSet();
        var ids = stones.ToHashSet(StringComparer.Ordinal);
        if (keys.Count != traces.Count || ids.Count != stones.Count) throw Invalid();
        if (keys.Count == 0 && ids.Count == 0) return;
        var selected = Points(home, keys.Count != 0, ids.Count != 0)
            .Where(p => p.Stone ? ids.Contains(p.Id) : keys.Contains(p.Key)).ToArray();
        if (selected.Length != keys.Count + ids.Count ||
            selected.Any(p => p.Stone ? !ids.Remove(p.Id) : !keys.Remove(p.Key))) throw Invalid();
        Change(d, selected, action);
    }

    static void Change(SaveDocument d, Point[] selected, string action)
    {
        if (action is not ("enable" or "disable" or "invert")) throw Invalid();
        if (selected.Length == 0) return;
        var before = d.ReadMap();
        var levels = new Dictionary<uint, uint>();
        var add = new HashSet<string>();
        var pivots = new Dictionary<string, string>();
        var remove = new HashSet<string>();
        var roots = new HashSet<uint>();
        foreach (var p in selected)
        {
            bool active = p.Stone ? Lit(before, p.Id, p.Key) : Unlocked(before, p.Id, p.Key);
            bool enable = action == "enable" || action == "invert" && !active;
            if (!p.Stone) levels.Add(p.Key, enable ? 1u : 0u);
            if (enable)
            {
                add.Add(p.Id);
                pivots.Add(p.Id, p.Pivot);
                if (p.Stone && before.Progress.Mission.GetValueOrDefault(p.Key)?.State != 5) roots.Add(p.Key);
            }
            else remove.Add(p.Id);
        }
        // Hide the stone without resetting its challenge. The shared knowledge
        // entry is not a per-stone flag and is absent in naturally lit saves.
        d.EditMapState(levels, add, pivots, roots, remove);
    }

    static bool Option(JsonElement a, string name, bool fallback)
    {
        if (!a.TryGetProperty(name, out var value)) return fallback;
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException(Lang.Pick("传送点类别参数无效。", "Invalid fast travel type."));
        return value.GetBoolean();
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
        // Restrict by the actual footprint, independently of icon filters or fog.
        var selected = Points(home, traces, stones).Where(p =>
        {
            double dx = p.X - x, dz = p.Z - z;
            return dx * dx + dz * dz <= radius * radius;
        }).ToArray();
        Change(d, selected, command.GetString()!);
    }
}
