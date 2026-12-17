using System.Globalization;
using System.Text.Json;
using CDSE.Core.Saves;

namespace Pywel;

internal static class RegionStats
{
    private const string Levels = "SubLevelSaveData", Row = "SubLevelElementSaveData";
    private const string Wanted = SaveDocument.WantedBlock;
    private const int MinLevel = -100, MaxLevel = 100, MaxXp = 99;
    private sealed record Region(uint Key, uint Currency, uint Faction, string Zh, string En)
    {
        internal string Name => Lang.Pick(Zh, En);
    }

    // SubLevelInfo links each contribution row to a currency and an owning faction.
    // Greymanes use the same progression but do not have a regional bounty.
    private static readonly Region[] Regions =
    [
        new(601, 1001754, 1000131, "埃尔南德", "Hernand"),
        new(604, 1001755, 1000048, "佩伦", "Pailune"),
        new(603, 1001753, 1000138, "德梅尼斯", "Demeniss"),
        new(605, 1001759, 1000061, "德雷西亚", "Delesyia"),
        new(606, 1003749, 1000162, "塔舒卡尔普", "Tashkalp"),
        new(600, 1000658, 1000000, "灰鬃", "Greymanes")
    ];
    // WantedInfo stores a base price for each crime in each of the five regions.
    private static readonly (string Zh, string En, int Price)[] Crimes =
    [
        ("威胁", "Threatening", 100), ("破坏公物", "Vandalism", 30), ("偷盗", "Theft", 50),
        ("偷窃", "Pickpocketing", 50), ("伤害家畜", "Harming Livestock", 100),
        ("暴力", "Assault", 500), ("杀人", "Murder", 1500)
    ];
    private sealed record Progress(int Level = 0, int Highest = 0, long Xp = 0);
    private sealed record Bounty(int Crime, ulong Price, ulong Start);

    private static InvalidDataException Invalid() => new(Lang.Pick("领地编号或数值无效。", "Invalid region ID or value."));
    private static InvalidDataException Failed() => new(Lang.Pick("领地数据校验失败，已取消修改。", "Region data failed verification. Changes were discarded."));
    private static ulong Scalar(byte[] raw, SaveField[] fields, string name, string type, int size)
        => fields.Named(name) is { Present: true } f ? f.Scalar(raw, type, size) : 0;

    private static Dictionary<uint, Progress> ReadLevels(byte[] raw, ParcLayout layout)
    {
        var result = new Dictionary<uint, Progress>();
        foreach (var row in SaveRecords.Read(raw, layout, Levels).Fields.Named("_list").Elements(Row))
        {
            var fields = row.ChildFields;
            uint key = (uint)fields.Named("_key").Scalar(raw, "SubLevelKey", 4);
            // TLevel is signed. In particular, regional penalties can lower it below zero.
            var progress = new Progress(unchecked((int)Scalar(raw, fields, "_level", "TLevel", 4)),
                unchecked((int)Scalar(raw, fields, "_maxAchievedLevel", "TLevel", 4)),
                unchecked((long)Scalar(raw, fields, "_experience", "TExperience", 8)));
            if (!result.TryAdd(key, progress)) throw Failed();
        }
        return result;
    }

    private static InventoryItem? Balance(IReadOnlyList<InventoryItem> items, Region region)
    {
        var found = items.Where(i => i.Source == ItemSource.Inventory && i.Bag == SaveDocument.CurrencyBag && i.Key == region.Currency).Take(2).ToArray();
        if (found.Length > 1) throw new InvalidDataException(Lang.Pick("存在重复的贡献度货币记录。", "Duplicate contribution currency records."));
        return found.FirstOrDefault();
    }

    private static readonly ParcType BountyType = new(Wanted,
    [
        new("_factionKey", "FactionKey", 0, 4, 0, 0),
        new("_crimeType", "WantedCrimeType", 2, 1, 0, 1),
        new("_price", "TStackCount", 0, 8, 0, 2),
        new("_startTime", "uint64", 0, 8, 0, 3)
    ]);

    private static Dictionary<uint, (ParcBlock Block, Bounty Value)> ReadBounties(byte[] raw, ParcLayout layout)
    {
        var result = new Dictionary<uint, (ParcBlock, Bounty)>();
        foreach (var block in layout.Blocks.Where(b => b.Name == Wanted))
        {
            var fields = ParcReader.Read(raw, layout, block).Fields;
            uint faction = (uint)fields.Named("_factionKey").Scalar(raw, "FactionKey", 4);
            var value = new Bounty((int)Scalar(raw, fields, "_crimeType", "WantedCrimeType", 1),
                Scalar(raw, fields, "_price", "TStackCount", 8), Scalar(raw, fields, "_startTime", "uint64", 8));
            if (faction == 0 || !result.TryAdd(faction, (block, value))) throw Failed();
        }
        return result;
    }

    // Bounty timestamps, like several other world events, count in-game seconds.
    private static ulong WorldTime(SaveDocument d) => d.ReadFieldTime().Raw / 875;

    public static object Read(SaveDocument d)
    {
        var progress = ReadLevels(d.blob, d.Layout);
        var active = ReadBounties(d.blob, d.Layout);
        var territories = Regions.Where(r => r.Key != 600).ToDictionary(r => r.Faction, r => r.Name);
        ulong now = WorldTime(d);
        return new
        {
            regions = Regions.Select(r =>
            {
                var p = progress.GetValueOrDefault(r.Key) ?? new Progress();
                return new
                {
                    key = r.Key, name = r.Name, exists = progress.ContainsKey(r.Key), level = p.Level, highest = p.Highest,
                    xp = p.Xp, available = Balance(d.Items, r)?.Quantity ?? 0, minLevel = MinLevel, maxLevel = MaxLevel,
                    maxXp = MaxXp, maxAvailable = SaveDocument.MaxQuantity
                };
            }).ToArray(),
            wanted = territories.Keys.Union(active.Keys).Select(faction =>
            {
                var bounty = active.GetValueOrDefault(faction).Value ?? new Bounty(3, (ulong)Crimes[3].Price, now);
                return new
                {
                    faction, name = territories.GetValueOrDefault(faction) ?? $"#{faction}", active = active.ContainsKey(faction),
                    crime = bounty.Crime, price = bounty.Price, startTime = bounty.Start.ToString(CultureInfo.InvariantCulture)
                };
            }).ToArray(),
            crimes = Crimes.Select((c, id) => new { id, name = Lang.Pick(c.Zh, c.En), price = c.Price }).ToArray(),
            maxPrice = SaveDocument.MaxQuantity
        };
    }

    public static void Apply(SaveDocument d, JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object || !a.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String) throw Invalid();
        switch (kind.GetString())
        {
            case "contribution": Contribution(d, a); break;
            case "wanted": EditWanted(d, a); break;
            default: throw Invalid();
        }
    }

    private static int Number(JsonElement a, string name, int min, int max, int? fallback = null)
    {
        if (!a.TryGetProperty(name, out var input)) return fallback ?? throw Invalid();
        if (input.ValueKind != JsonValueKind.Number || !input.TryGetInt32(out int n) || n < min || n > max) throw Invalid();
        return n;
    }

    private static void Contribution(SaveDocument d, JsonElement a)
    {
        uint key = (uint)Number(a, "key", 1, int.MaxValue);
        var region = Regions.SingleOrDefault(r => r.Key == key) ?? throw Invalid();
        var levels = ReadLevels(d.blob, d.Layout);
        var current = levels.GetValueOrDefault(key) ?? new Progress();
        var held = Balance(d.Items, region);
        int level = Number(a, "level", MinLevel, MaxLevel, current.Level);
        int highest = Number(a, "highest", 0, MaxLevel, Math.Max(level, current.Highest));
        if (highest < level) throw new InvalidDataException(Lang.Pick("历史最高等级不能低于当前等级。", "Highest level cannot be lower than the current level."));
        int xp = Number(a, "xp", 0, MaxXp, checked((int)current.Xp));
        ulong available = a.TryGetProperty("available", out _) ? (ulong)Number(a, "available", 0, (int)SaveDocument.MaxQuantity) : held?.Quantity ?? 0;
        var desired = new Progress(level, highest, xp);
        bool balanceChanged = available != (held?.Quantity ?? 0);
        if (desired == current && !balanceChanged) return;
        var changes = new List<(int Start, int End, Func<int, byte[]> Encode)>();
        var blocks = new List<string>();
        if (desired != current)
        {
            if (!d.Layout.Types.Any(t => t.Name == Row && t.Is(("_key", "SubLevelKey", 0, 4), ("_maxAchievedLevel", "TLevel", 0, 4),
                    ("_level", "TLevel", 0, 4), ("_experience", "TExperience", 0, 8)))) throw Failed();
            var list = SaveRecords.Read(d.blob, d.Layout, Levels).Fields.Named("_list");
            if (!list.Present) throw new InvalidDataException(Lang.Pick("尚未建立等级记录。", "No level list has been created yet."));
            static ScalarValue Level(int n) => n == 0 ? ScalarValue.Remove : new("TLevel", 4, unchecked((uint)n));
            var values = new Dictionary<string, ScalarValue>
            {
                ["_key"] = new("SubLevelKey", 4, key), ["_level"] = Level(level), ["_maxAchievedLevel"] = Level(highest),
                ["_experience"] = xp == 0 ? ScalarValue.Remove : new("TExperience", 8, (ulong)xp)
            };
            changes.AddRange(RecordLists.Regions(d.blob, d.Layout, [new ListEdit(list, Row, "_key", new() { [key] = values })]));
            levels[key] = desired;
            blocks.Add(Levels);
        }
        if (balanceChanged)
        {
            changes.AddRange(d.ContributionBalance(region.Currency, held, available));
            blocks.Add("InventorySaveData");
        }
        var candidate = RecordLists.RewriteRegions(d.blob, n => new byte[n], changes);
        d.Transact(candidate, blocks.ToArray(), (layout, items) =>
        {
            var after = ReadLevels(candidate, layout);
            if (!levels.SequenceEqual(after) || (Balance(items, region)?.Quantity ?? 0) != available) throw Failed();
            if (!balanceChanged) return;
            static IEnumerable<(ulong, uint, ulong, ushort, ushort)> Other(IReadOnlyList<InventoryItem> source, uint key)
                => source.Where(i => i.Source == ItemSource.Inventory && (i.Bag != SaveDocument.CurrencyBag || i.Key != key))
                    .Select(i => (i.Number, i.Key, i.Quantity, i.Bag, i.Slot));
            if (!Other(d.Items, region.Currency).SequenceEqual(Other(items, region.Currency))) throw Failed();
            if (Balance(items, region) is { } updated &&
                (items.Count(i => i.Source == ItemSource.Inventory && i.Bag == SaveDocument.CurrencyBag && i.Slot == updated.Slot) != 1 ||
                 items.Count(i => i.Source == ItemSource.Inventory && i.Number == updated.Number) != 1)) throw Failed();
        });
    }

    private static byte[] BountyBytes(uint faction, Bounty bounty)
    {
        // As in the native serializer, zero scalar values do not occupy a field.
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write((ushort)1);
        writer.Write((byte)(5 | (bounty.Crime != 0 ? 2 : 0) | (bounty.Start != 0 ? 8 : 0)));
        writer.Write(0);
        writer.Write(faction);
        if (bounty.Crime != 0) writer.Write((byte)bounty.Crime);
        writer.Write(bounty.Price);
        if (bounty.Start != 0) writer.Write(bounty.Start);
        return output.ToArray();
    }

    private static void EditWanted(SaveDocument d, JsonElement a)
    {
        uint faction = (uint)Number(a, "faction", 1, int.MaxValue);
        var all = ReadBounties(d.blob, d.Layout);
        var (block, current) = all.GetValueOrDefault(faction);
        if (block == null && !Regions.Any(r => r.Key != 600 && r.Faction == faction)) throw Invalid();
        if (!a.TryGetProperty("active", out var flag) || flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw Invalid();
        if (d.Layout.Types.Any(t => t.Name == Wanted && !t.Fields.SequenceEqual(BountyType.Fields))) throw Failed();
        var expected = all.ToDictionary(p => p.Key, p => p.Value.Value);
        int? index = null;
        bool addType = false;
        byte[] candidate;
        if (!flag.GetBoolean())
        {
            if (block == null) return;
            index = block.Index;
            candidate = SaveDocument.ResizeBountyTable(d.blob, index.Value, null);
            expected.Remove(faction);
        }
        else
        {
            int crime = Number(a, "crime", 0, Crimes.Length - 1, current?.Crime);
            ulong price = a.TryGetProperty("price", out _) ? (ulong)Number(a, "price", 1, (int)SaveDocument.MaxQuantity)
                : current?.Price ?? (ulong)Crimes[crime].Price;
            ulong start = current?.Start ?? WorldTime(d);
            if (a.TryGetProperty("startTime", out var time) && (time.ValueKind != JsonValueKind.String ||
                !ulong.TryParse(time.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out start))) throw Invalid();
            if (start != current?.Start && start > WorldTime(d)) throw Invalid();
            var next = new Bounty(crime, price, start);
            if (next == current) return;
            expected[faction] = next;
            var bytes = BountyBytes(faction, next);
            if (block != null)
                candidate = RecordLists.Relocate(d.blob, [(block.Offset, block.Offset + block.Size, bytes)], n => new byte[n]);
            else
            {
                index = d.Layout.Blocks.SingleOrDefault(b => b.Name == "QuestSaveData")?.Index ?? throw Failed();
                addType = !d.Layout.Types.Any(t => t.Name == Wanted);
                var raw = addType ? RecordLists.AddTypes(d.blob, [BountyType]) : d.blob;
                candidate = SaveDocument.ResizeBountyTable(raw, index.Value, bytes);
            }
        }
        d.Transact(candidate, [Wanted], (layout, _) =>
        {
            var after = ReadBounties(candidate, layout);
            if (expected.Count != after.Count || expected.Any(p => after.GetValueOrDefault(p.Key).Value != p.Value)) throw Failed();
        }, addsTypes: addType, wantedIndex: index);
    }
}
