using System.Globalization;
using System.Text.Json;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static class Estates
{
    const long MaxSafeInteger = 9_007_199_254_740_991; // WebView's Number.MAX_SAFE_INTEGER.

    internal sealed record Option(long value, string label);
    internal sealed record Row(string kind, uint key, string name, string detail, long value, long min, long max, Option[] options);
    internal sealed record Group(string id, string name, string note, Row[] rows);
    internal sealed record View(Group[] groups);

    // Localized management sites from house.paloc, indexed by FactionManagementKey.
    // A place's knowledge can name the surrounding village instead of its shop.
    static string Site(ushort key) => key switch
    {
        16960 => Pick("提博海姆锯木厂", "Timberham Sawmill"),
        16961 => Pick("佩伦餐馆", "Pailune Restaurant"),
        16963 => Pick("贝路亚餐馆", "Vellua Restaurant"),
        16964 => Pick("扎尔甘战车制造所铁匠铺", "Zargan Tankworks Smithy"),
        16966 => Pick("卡尔佩德伐木场", "Calphade Logging Camp"),
        16967 => Pick("贝根村锯木厂", "Beighen Sawmill"),
        16968 => Pick("卡尔佩德村餐馆", "Calphade Restaurant"),
        16969 => Pick("卡尔佩德兵器制造所铁匠铺", "Calphade Siege Armory Smithy"),
        16971 => Pick("艾利摩尔领地锯木厂", "Elemore Estate Sawmill"),
        16972 => Pick("马尔塞服装店", "Marshell Tailor's Shop"),
        16973 => Pick("隐林锯木厂", "Hidden Grove Sawmill"),
        16974 => Pick("黄金疾驰赛马场餐馆", "Golden Gallop Racecourse Restaurant"),
        16975 => Pick("杜黑文伐木场餐馆", "Dewhaven Logging Camp Restaurant"),
        16977 => Pick("星光村餐馆", "Tinkerton Restaurant"),
        16978 => Pick("塔舒卡尔普餐馆", "Tashkalp Restaurant"),
        16981 => Pick("德雷西亚染坊服装店", "Delesyia Dyehouse and Tailor's Shop"),
        16982 => Pick("布尔鸿村铁匠铺", "Burhum Smithy"),
        16983 => Pick("雷多拉村服装店", "Caledora Tailor's Shop"),
        _ => Pick($"经营设施 #{key}", $"Business #{key}")
    };

    static IEnumerable<Group> Businesses(SaveDocument d, SaveDocument.SharedReads shared)
    {
        if (DlcContent.Hidden) yield break;
        var businesses = d.ReadManagement(shared).Where(s => s.Editable).ToArray();
        if (businesses.Length == 0)
            yield return new("renown", Pick("经营设施 · 知名度", "Business renown"),
                Pick("当前存档没有可编辑的经营设施。在游戏中签约并开始营业后，可在这里修改知名度和客流量。",
                    "No editable businesses in this save. Sign a contract and open for business in the game to edit renown and customer counts here."), []);
        foreach (var state in businesses)
        {
            ushort key = state.Shop.Key;
            string site = Site(key);
            string title = string.IsNullOrWhiteSpace(state.CustomName) ? site : $"{state.CustomName} · {site}";
            List<Row> rows =
            [
                new("level", key, Pick("知名度等级", "Renown level"),
                    Pick($"历史最高 {state.HighLevel ?? 0} 级 · 已领奖至 {state.RewardedLevel ?? 0} 级",
                        $"Highest level {state.HighLevel ?? 0} · Rewards claimed through level {state.RewardedLevel ?? 0}"),
                    state.Level!.Value, 1, state.Shop.MaxLevel, [])
            ];
            if (state.Level < state.Shop.MaxLevel)
                rows.Add(new("score", key, Pick("当前知名度点数", "Current renown points"),
                    Pick("只修改当级进度，升级条件由游戏判定。", "Edits points within this level. The game checks promotion requirements."),
                    state.Score ?? 0, 0, uint.MaxValue, []));
            if (state.Customers is null or <= (ulong)MaxSafeInteger)
                rows.Add(new("customers", key, Pick("累计来客数", "Total customers"),
                    Pick($"已放置 {state.Decorations} 件装饰", $"{state.Decorations} decorations placed"),
                    (long)(state.Customers ?? 0), 0, MaxSafeInteger, []));
            yield return new($"shop-{key}", title,
                Pick("更改等级会重置当级点数和升级条件进度，保留已领取的奖励记录。",
                    "Changing level resets current points and promotion progress. Claimed rewards are preserved."), [.. rows]);
        }
    }

    static Group Houses(SaveDocument d, SaveDocument.SharedReads shared)
    {
        List<Row> rows = [];
        // The two Kliff plots share all three default prefabs. The Pailunese house
        // is only valid at the second plot. Never replace a custom build.
        foreach (var plot in d.ReadHousing(shared).Where(p => p.Owned && !p.FreeBuild && p.Key is 1000257 or 1000258))
        {
            List<Option> choices =
            [
                new(16967, Pick("基础住宅 · 小型", "Compact House")),
                new(16968, Pick("基础住宅 · 中型", "Standard House")),
                new(16969, Pick("基础住宅 · 大型", "Spacious House"))
            ];
            if (plot.Key == 1000258) choices.Add(new(16970, Pick("佩伦住宅 · 大型", "Spacious Pailunese House")));
            if (plot.HouseKey is not ushort house || choices.All(o => o.value != house)) continue;
            rows.Add(new("house", plot.Key, plot.Key == 1000257 ? Pick("埃尔南德住宅", "Hernand home") : Pick("佩伦住宅", "Pailune home"),
                Pick($"已摆放 {plot.Placed} 件物品", $"{plot.Placed} objects placed"), house, 16967, choices[^1].value, [.. choices]));
        }
        return new("houses", Pick("名下住宅", "Owned homes"), rows.Count == 0
            ? Pick("没有可切换房型的住宅。只支持已获得的基础住宅，不会覆盖自由建筑。",
                "No eligible homes. Only owned prefabricated houses are supported. Custom builds are preserved.")
            : Pick("切换房型会保留摆设的原坐标，家具可能与新墙体重叠。建议先收起家具。",
                "Furniture stays in place and may overlap the new walls. Consider storing it before changing house type."), [.. rows]);
    }

    static SaveField? RanchField(SaveDocument d) => d.Layout.Blocks.Any(b => b.Name == "MercenaryClanSaveData")
        ? SaveRecords.Read(d.blob, d.Layout, "MercenaryClanSaveData").Fields.FirstOrDefault(f =>
            f is { Name: "_expandedFarmSlotCount", TypeName: "TFarmSlotNo", MetaKind: 0, MetaSize: 1 }) : null;

    static Group? Ranch(SaveDocument d)
    {
        if (RanchField(d) is not { } field) return null;
        long extra = field.Present ? (long)field.Scalar(d.blob, "TFarmSlotNo", 1) : 0;
        // Limit new expansions to the +10 granted by FarmSlot_Expansion_3.
        return new("ranch", Pick("灰鬃牧场", "Greymane Ranch"),
            Pick("修改额外栏位不会建造牧场。缩减前请确认剩余栏位足够安置现有家畜。",
                "Extra slots do not build the ranch. Check that your livestock will still fit before reducing capacity."),
            [new("ranch", 0, Pick("额外家畜容量", "Extra livestock slots"),
                Pick("在基础容量上增加的数量", "Slots added to the base capacity"), extra, 0, Math.Max(10, extra), [])]);
    }

    public static View Read(SaveDocument d)
    {
        var shared = new SaveDocument.SharedReads();
        List<Group> groups = [.. Businesses(d, shared), Houses(d, shared)];
        if (Ranch(d) is { } ranch) groups.Add(ranch);
        return new([.. groups]);
    }

    // Only stable game IDs are accepted. Rebuild each path against the current
    // document so that a replay after an earlier list edit targets the same shop.
    static string Target(SaveDocument d, Row row)
    {
        string block = row.kind switch { "house" => "ContentsMiscSaveData", "ranch" => "MercenaryClanSaveData", _ => "FactionSaveData" };
        string root = $"b{d.Layout.Blocks.Single(b => b.Name == block).Index}";
        if (row.kind == "ranch") return $"{root}/{RanchField(d)!.FieldIndex}";
        var fields = SaveRecords.Read(d.blob, d.Layout, block).Fields;
        if (row.kind == "house")
        {
            var list = fields.Named("_playerHouseList");
            var houses = list.Elements("PlayerHouseSaveData");
            var house = houses.Single(h => h.ChildFields.Named("_gamePlayTriggerInfoKey").Scalar(d.blob, "GamePlayTriggerInfoKey", 4) == row.key);
            return $"{root}/{list.FieldIndex}/{Array.IndexOf(houses, house)}/{house.ChildFields.Named("_houseKey").FieldIndex}";
        }
        var factions = fields.Named("_factionElementSaveDataList");
        foreach (var faction in factions.Elements("FactionElementSaveData"))
        {
            var list = faction.ChildFields.Named("_factionManagementSaveDataList");
            foreach (var shop in list.Elements("FactionManagementSaveData"))
            {
                if (shop.ChildFields.Named("_managementKey").Scalar(d.blob, "FactionManagementKey", 2) != row.key) continue;
                var field = shop.ChildFields.Named(row.kind == "score" ? "_managementScore" : "_visitedCustomerCount");
                if (field.MetaKind != 0 || (row.kind == "score" ? field.MetaSize != 4 : field.MetaSize != 8 || field.TypeName != "TStackCount"))
                    throw new InvalidDataException(Pick("不支持该经营记录格式。", "Unsupported business record layout."));
                return $"{root}/{factions.FieldIndex}/{Array.IndexOf(factions.ListElements, faction)}/{list.FieldIndex}/{Array.IndexOf(list.ListElements, shop)}/{field.FieldIndex}";
            }
        }
        throw new InvalidDataException(Pick("找不到经营设施。", "Business not found."));
    }

    public static void Apply(SaveDocument d, JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object ||
            !a.TryGetProperty("kind", out var k) || k.ValueKind != JsonValueKind.String ||
            !a.TryGetProperty("key", out var id) || id.ValueKind != JsonValueKind.Number || !id.TryGetUInt32(out uint key) ||
            !a.TryGetProperty("value", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt64(out long value))
            throw new InvalidDataException(Pick("请输入有效的产业编号和整数。", "Enter a valid property ID and integer value."));
        string? kind = k.GetString();
        var row = Read(d).groups.SelectMany(g => g.rows).SingleOrDefault(r => r.key == key && r.kind == kind)
            ?? throw new InvalidDataException(Pick("存档中没有这项可编辑的产业记录。", "No matching editable property record in this save."));
        if (value < row.min || value > row.max || row.options.Length > 0 && row.options.All(o => o.value != value))
            throw new InvalidDataException(Pick($"请输入 {row.min} 到 {row.max} 之间的有效值。", $"Enter a valid value between {row.min} and {row.max}."));
        if (row.value == value) return;
        if (kind == "level") d.SetManagementLevel(checked((ushort)key), checked((uint)value));
        else Explorer.Set(d, Target(d, row), value.ToString(CultureInfo.InvariantCulture));
    }
}
