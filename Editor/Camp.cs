using System.Buffers.Binary;
using System.Text.Json;
using CDSE.Core.Saves;

namespace Pywel;

internal static class Camp
{
    private const string Variables = "GamePlayVariableSaveData", Row = "GamePlayVariableElementSaveData";
    private const string KeyField = "_gamePlayVariableKey", StateField = "_currentVariable";

    // ItemInfo Money_Camp_* stacks live in bag 1. Ignore copies in other inventories.
    private static readonly (uint Key, string Zh, string En)[] Supplies =
    [
        (11, "营地资金", "Camp Funds"), (12, "营地口粮", "Camp Food"), (13, "营地木材", "Camp Timber"),
        (14, "营地石材", "Camp Stone"), (15, "营地兵器", "Camp Weapons")
    ];

    // Node_Her_GreymaneCamp (1000003) has four successive expansions after BaseCamp_Lv1.
    // All four other builds require BaseCamp_Lv3. Leave the original camp, relocation,
    // mission states, worker assignments and Farm/Ranch_Lv2 variables alone.
    private const uint InitialCamp = 1000005;
    private sealed record Building(string Key, string Zh, string En, uint[] Flags)
    {
        public int Level(Dictionary<uint, bool> flags) => Flags.Count(k => flags.GetValueOrDefault(k));
    }
    private static readonly Building[] Buildings =
    [
        new("camp", "狼丘营地扩建次数", "Howling Hill expansions", [1000006, 1000007, 1000008, 1000009]),
        new("farm", "农场", "Farm", [1000002]), new("ranch", "牧场", "Ranch", [1000001]),
        new("pond", "池塘", "Pond", [1000045]), new("insects", "昆虫采集箱", "Insect storage", [1000058])
    ];

    private static InventoryItem[] Stacks(IEnumerable<InventoryItem> items, uint key) =>
        items.Where(i => i.Source == ItemSource.Inventory && i.Bag == 1 && i.Key == key).ToArray();

    private static SaveField? ReadFlags(byte[] raw, ParcLayout layout, out Dictionary<uint, bool> flags)
    {
        flags = [];
        var type = layout.Types.FirstOrDefault(t => t.Name == Row);
        if (type is null || !type.Is((KeyField, "GamePlayVariableKey", 0, 4), (StateField, "bool", 0, 1)) ||
            !layout.Blocks.Any(b => b.Name == Variables)) return null;
        var list = SaveRecords.Read(raw, layout, Variables).Fields.Named("_gamePlayVariableElementSaveData");
        if (!list.Present || list.MetaKind != 6) return null;
        foreach (var row in list.Elements(Row))
        {
            uint key = (uint)row.ChildFields.Named(KeyField).Scalar(raw, "GamePlayVariableKey", 4);
            var state = row.ChildFields.Named(StateField);
            ulong value = state.Present ? state.Scalar(raw, "bool", 1) : 0;
            if (value > 1 || !flags.TryAdd(key, value == 1))
                throw new InvalidDataException(Lang.Pick("游戏变量重复或无效。", "Duplicate or invalid gameplay variable."));
        }
        return list;
    }

    private static bool CanBuild(Dictionary<uint, bool> flags)
    {
        var camp = Buildings[0];
        return flags.GetValueOrDefault(InitialCamp) &&
            camp.Flags.Take(camp.Level(flags)).All(k => flags.GetValueOrDefault(k));
    }

    public static object Read(SaveDocument d)
    {
        ReadFlags(d.blob, d.Layout, out var flags);
        bool built = CanBuild(flags);
        var resources = Supplies.Select(s =>
        {
            var stacks = Stacks(d.Items, s.Key);
            return new
            {
                key = s.Key, name = Lang.Pick(s.Zh, s.En), value = stacks.Length == 1 ? stacks[0].Quantity : 0,
                min = 1, max = SaveDocument.MaxQuantity, present = stacks.Length > 0, editable = stacks.Length == 1
            };
        }).ToArray();
        var facilities = Buildings.Select(b => new
        {
            key = b.Key, name = Lang.Pick(b.Zh, b.En), value = b.Level(flags),
            min = 0, max = b.Flags.Length, editable = built
        }).ToArray();
        return new { resources, facilities };
    }

    private static InvalidDataException Invalid() => new(Lang.Pick("营地修改项重复、无效或超出范围。",
        "Duplicate, invalid or out-of-range camp edit."));

    private static IEnumerable<(JsonElement Key, int Value)> Edits(JsonElement args, string name)
    {
        if (args.ValueKind != JsonValueKind.Object) throw Invalid();
        if (!args.TryGetProperty(name, out var rows)) yield break;
        if (rows.ValueKind != JsonValueKind.Array) throw Invalid();
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("key", out var key) ||
                !row.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Number ||
                !value.TryGetInt32(out int number)) throw Invalid();
            yield return (key, number);
        }
    }

    public static void Apply(SaveDocument d, JsonElement a)
    {
        var regions = new List<(int Start, int End, Func<int, byte[]> Encode)>();
        var blocks = new List<string>();
        var expected = new Dictionary<uint, ulong>();
        foreach (var (id, value) in Edits(a, "resources"))
        {
            if (id.ValueKind != JsonValueKind.Number || !id.TryGetUInt32(out uint key) ||
                !Supplies.Any(s => s.Key == key) || value < 1 || (ulong)value > SaveDocument.MaxQuantity ||
                !expected.TryAdd(key, (ulong)value)) throw Invalid();
            var stacks = Stacks(d.Items, key);
            if (stacks.Length != 1)
                throw new InvalidOperationException(Lang.Pick("未找到唯一的营地物资记录。", "No unique stack for this camp resource."));
            if (stacks[0].Quantity == (ulong)value) continue;
            int start = stacks[0].QuantityOffset;
            byte[] bytes = new byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, (ulong)value);
            regions.Add((start, start + 8, _ => bytes));
        }
        if (regions.Count > 0) blocks.Add("InventorySaveData");

        var targets = new Dictionary<Building, int>();
        foreach (var (id, value) in Edits(a, "facilities"))
        {
            if (id.ValueKind != JsonValueKind.String || Buildings.FirstOrDefault(b => b.Key == id.GetString()) is not { } b ||
                value < 0 || value > b.Flags.Length || !targets.TryAdd(b, value)) throw Invalid();
        }
        Dictionary<uint, bool> flags = [];
        if (targets.Count > 0)
        {
            var list = ReadFlags(d.blob, d.Layout, out flags);
            if (list is null || !CanBuild(flags))
                throw new InvalidOperationException(Lang.Pick("需要已建立且扩建记录连续的营地。",
                    "An established camp with consecutive expansion records is required."));
            var changes = new Dictionary<uint, Dictionary<string, ScalarValue>>();
            foreach (var (building, value) in targets)
                for (int i = 0; i < building.Flags.Length; i++)
                {
                    uint key = building.Flags[i];
                    if (flags.GetValueOrDefault(key) == (i < value)) continue;
                    if (i < value)
                    {
                        flags[key] = true;
                        changes[key] = new() { [KeyField] = new("GamePlayVariableKey", 4, key), [StateField] = new("bool", 1, 1) };
                    }
                    else
                    {
                        flags.Remove(key);
                        changes[key] = ListRow.Delete;
                    }
                }
            if (changes.Count > 0)
            {
                if (Buildings[0].Level(flags) < 2 && Buildings.Skip(1).Any(b => b.Level(flags) > 0))
                    throw new InvalidOperationException(Lang.Pick("启用营地设施时，扩建次数至少为 2。",
                        "Camp facilities require at least two expansions."));
                regions.AddRange(RecordLists.Regions(d.blob, d.Layout, [new(list, Row, KeyField, changes)]));
                blocks.Add(Variables);
            }
        }
        if (expected.Count == 0 && targets.Count == 0) throw Invalid();
        if (regions.Count == 0) return;
        byte[] candidate = RecordLists.RewriteRegions(d.blob, n => new byte[n], regions);
        d.Transact(candidate, blocks.ToArray(), (layout, items) =>
        {
            if (expected.Any(p => Stacks(items, p.Key) is not [var stack] || stack.Quantity != p.Value))
                throw new InvalidDataException(Lang.Pick("营地物资回读校验失败。", "Camp resource verification failed."));
            if (!blocks.Contains(Variables)) return;
            ReadFlags(candidate, layout, out var actual);
            if (flags.Count != actual.Count || flags.Any(p => !actual.TryGetValue(p.Key, out var v) || v != p.Value))
                throw new InvalidDataException(Lang.Pick("营地建设标记回读校验失败。", "Camp construction verification failed."));
        });
    }
}
