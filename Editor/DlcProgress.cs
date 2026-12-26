using System.Text.Json;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static class DlcProgress
{
    static void RequireDlc()
    {
        if (DlcContent.Hidden)
            throw new InvalidOperationException(Pick("请先切换到未知征途模式。", "Switch to Charting the Unknown first."));
    }

    static InvalidDataException Invalid() => new(Pick("所选项目无效，或当前存档不支持这项修改。",
        "Invalid selection or unsupported change for this save."));

    static string Section(JsonElement a) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.String
            ? kind.GetString()! : throw Invalid();

    static uint Number(JsonElement a, string property) =>
        a.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetUInt32(out var n) ? n : throw Invalid();

    // Store exact IDs in history. Reapplying a search or a "missing" filter on
    // replay could select different rows after an earlier action is disabled.
    static uint[] Selection(JsonElement a, IEnumerable<uint> allowed)
    {
        var remaining = allowed.ToHashSet();
        if (!a.TryGetProperty("keys", out var values) || values.ValueKind != JsonValueKind.Array ||
            values.GetArrayLength() == 0 || values.GetArrayLength() > remaining.Count) throw Invalid();
        var result = new List<uint>();
        foreach (var v in values.EnumerateArray())
        {
            if (v.ValueKind != JsonValueKind.Number || !v.TryGetUInt32(out var key) || !remaining.Remove(key)) throw Invalid();
            result.Add(key);
        }
        return result.ToArray();
    }

    static string Region(string code) => English ? ManagementCatalog.Shared.RegionName(code, "en") : code switch
    {
        "Her" => "埃尔南德", "Dem" => "德梅尼斯", "Del" => "德雷西亚",
        "Cal" => "卡尔佩德", "Kwe" => "佩伦", "Crim" => "红色沙漠", _ => code
    };

    static string GroupName(ushort key)
    {
        string fallback = FurnitureCatalog.Shared.Group(key)?.Names.GetValueOrDefault("en") ?? $"#{key}";
        return English ? fallback : key switch
        {
            16960 => "家具", 16961 => "衣柜", 16962 => "床", 16963 => "椅子", 16964 => "收纳柜", 16965 => "桌子与边柜",
            16966 => "地毯", 16967 => "装饰", 16968 => "画作", 16969 => "花盆", 16970 => "箱子", 16971 => "工艺品", 16972 => "杂物", 16973 => "生活用品", 16974 => "照明",
            16975 => "蜡烛", 16976 => "灯笼", 16977 => "路灯", 16978 => "火炉", 16979 => "室外", 16980 => "小径", 16982 => "庭院",
            16981 => "室外装饰", 16983 => "帐篷与遮阳棚", 16984 => "哨岗", 16985 => "训练与战斗设施",
            16986 => "特殊", 16987 => "仓储", 16990 => "宠物家具", 16988 => "生活设施", 16989 => "经营设施", 16991 => "其他设施", _ => fallback
        };
    }

    static IEnumerable<HousingPlot> Plots(SaveDocument d) =>
        d.ReadHousing().Where(p => p.Info.Variable != 0 && DlcContent.Shared.Knowledge.Contains(p.Info.Knowledge));

    static IEnumerable<FurnitureState> Furniture(SaveDocument d, bool shared) =>
        d.ReadFurniture().Where(f => shared || !f.Entry.Base && DlcContent.Shared.Items.Contains(f.Entry.Item));

    static IEnumerable<CollectionState> Collection(SaveDocument d, bool shared) =>
        d.ReadCollection().Where(c => shared || !c.Entry.Base && DlcContent.Shared.Items.Contains(c.Entry.Key));

    // FillCollection also releases pre-existing important documents. Never
    // silently change an unrelated document (which might belong to the base game).
    internal static string? CollectionBlock(SaveDocument d)
    {
        var bags = SaveRecords.Read(d.blob, d.Layout, "InventorySaveData").Fields.Named("_inventorylist");
        if (!bags.Elements("InventoryElementSaveData").Any(b =>
            b.ChildFields.Named("_inventoryKey").Scalar(d.blob, "InventoryKey", 2) == 18))
            return Pick("请在游戏中开启收藏箱并保存。", "Unlock the collection box in the game and save first.");
        if (d.ImportantCollectionItems().Length != 0)
            return Pick("收藏箱中有仍标记为重要的文件。请先在游戏中取出并阅读，避免误改这些标记。",
                "Take out and read the important documents in the box in game first, so their flags stay untouched.");
        return null;
    }

    static NpcFriendship[] Friends(SaveDocument d) =>
        d.Layout.Blocks.Any(b => b.Name == "FriendlySaveData") ? d.ReadFriendship().Where(f => !DlcContent.Hidden || !DlcContent.Shared.Characters.Contains(f.Key)).ToArray() : [];

    public static object Read(SaveDocument d, JsonElement a, bool shared = false)
    {
        if (!shared || Section(a) == "plots") RequireDlc();
        switch (Section(a))
        {
            case "plots":
                var plots = Plots(d).ToArray();
                return new
                {
                    note = plots.Length == 0 ? Pick("请先在游戏中取得第一处住宅并保存。", "Obtain your first house in game and save first.") : null,
                    rows = plots.Select(p => new
                    {
                        key = p.Key, knowledge = p.Info.Knowledge, group = Region(p.Info.Region), number = p.Info.Number,
                        done = p.Active, house = p.Kind.ToString(), placed = p.Counts.Placed + p.Placed
                    }).ToArray()
                };
            case "furniture":
                return new
                {
                    note = d.HasFurnitureBook ? null : Pick("存档中没有家具图鉴，请先在 2.06 或更高版本中保存。",
                        "This save has no housing book. Save in version 2.06 or later first."),
                    rows = Furniture(d, shared).Select(f => new
                    {
                        key = f.Entry.Key, item = f.Entry.Item, done = f.Registered,
                        group = GroupName(FurnitureCatalog.Shared.Group(f.Entry.Group)?.Parent ?? f.Entry.Group),
                        category = GroupName(f.Entry.Group)
                    }).ToArray()
                };
            case "collection":
                bool canMove = d.CanReleaseImportantItems;
                return new
                {
                    note = CollectionBlock(d), canMove,
                    rows = Collection(d, shared).Select(c => new
                    {
                        key = c.Entry.Key, item = c.Entry.Key, done = c.Status == CollectionStatus.Collected,
                        elsewhere = c.Status == CollectionStatus.Elsewhere, quest = c.Entry.Quest,
                        group = c.Entry.Quest ? Pick("任务文件", "Quest documents") : Pick("其他收藏", "Other collectibles"),
                        learned = c.Learned, knowledge = c.Entry.Knowledge.Select(k => k.Key).ToArray()
                    }).ToArray()
                };
            case "friends":
                return new
                {
                    rows = Friends(d).SelectMany(f => f.Affinity.Cast<NpcGauge>().Where(_ => !DlcContent.Hidden).Prepend(f)
                        .Select(g => new
                        {
                            key = f.Key, playable = (g as NpcAffinity)?.Playable ?? 0u, value = g.Value,
                            editable = g.Editable, sync = g.NeedsSync
                        })).ToArray()
                };
            default: throw Invalid();
        }
    }

    public static void Apply(SaveDocument d, JsonElement a, bool shared = false)
    {
        if (!shared || Section(a) == "plots") RequireDlc();
        switch (Section(a))
        {
            case "plots":
                d.ActivatePlots(Selection(a, Plots(d).Select(p => p.Key)));
                break;
            case "furniture":
                if (!d.HasFurnitureBook) throw Invalid();
                var parts = Selection(a, Furniture(d, shared).Select(f => (uint)f.Entry.Key));
                d.RegisterFurniture(parts.Select(k => checked((ushort)k)));
                break;
            case "collection":
                if (CollectionBlock(d) is { } note) throw new InvalidOperationException(note);
                if (!a.TryGetProperty("learn", out var learn) || learn.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw Invalid();
                bool canMove = d.CanReleaseImportantItems;
                var eligible = Collection(d, shared).Where(c => c.Status != CollectionStatus.Elsewhere && (!c.Entry.Quest || canMove));
                d.FillCollection(Selection(a, eligible.Select(c => c.Entry.Key)), learn.GetBoolean());
                break;
            case "friends":
                uint key = Number(a, "key"), playable = Number(a, "playable"), value = Number(a, "value");
                var npc = Friends(d).SingleOrDefault(f => f.Key == key) ?? throw Invalid();
                NpcGauge? gauge = playable == 0 ? npc : npc.Affinity.SingleOrDefault(g => g.Playable == playable);
                if (playable != 0 && DlcContent.Hidden || gauge is not { Editable: true, Value: ulong current } || value > 100 || playable != 0 && value < current) throw Invalid();
                if (playable == 0) d.SetFriendship(key, current, (int)value);
                else d.SetAffinity(key, playable, current, (int)value);
                break;
            default: throw Invalid();
        }
    }
}
