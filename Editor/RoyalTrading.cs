using System.Buffers.Binary;
using System.Text.Json;
using CDSE.Core.Saves;

namespace Pywel;

internal static class RoyalTrading
{
    private const string Block = "RoyalSupplySaveData", Row = "RoyalSupplyElementSaveData";
    private const string Id = "_royalSupplyKey", Quest = "_activeQuestKey", Mission = "_activeMissionKey";
    private const string Item = "_supplyItemKey", Count = "_remainSupplyCount", Open = "_isOpen";

    private sealed record Good(uint key, string name, string en, uint[] amounts);
    private sealed record Order(uint mission, uint item, uint max);
    private sealed record Post(string name, string en, Good[] goods, Order[] orders);
    private sealed record State(uint Key, bool Open, uint Item, ulong Count, uint Quest, uint Mission);

    private static InvalidDataException Unsupported() => new(Lang.Pick("不支持此存档的王室供货结构。",
        "Unsupported royal trading records."));
    private static InvalidDataException Invalid() => new(Lang.Pick("请选择该地点的商品，并填写有效的剩余供货数量。",
        "Select goods for this trading post and enter a valid remaining quantity."));

    private static Dictionary<uint, Post> Catalog(string home)
    {
        var file = Path.Combine(home, "catalog", "royal.json");
        if (!File.Exists(file)) throw new FileNotFoundException(Lang.Pick("缺少王室供货目录。", "Royal trading catalog missing."), file);
        return JsonSerializer.Deserialize<Dictionary<uint, Post>>(File.ReadAllBytes(file)) ?? throw Invalid();
    }

    private static SaveField? List(byte[] raw, ParcLayout layout)
    {
        if (!layout.Blocks.Any(b => b.Name == Block)) return null;
        var list = SaveRecords.Read(raw, layout, Block).Fields.Named("_royalSupplyElementSaveDataList");
        if (!list.Present || list.ListElements.Length == 0) return null;
        if (list.MetaKind != 6 || !layout.Types[layout.TypeIndex(Row)].Is(
            (Id, "RoyalSupplyKey", 0, 2), (Quest, "QuestKey", 0, 4), (Item, "ItemKey", 0, 4),
            (Count, "TStackCount", 0, 8), (Open, "bool", 0, 1), (Mission, "MissionKey", 0, 4))) throw Unsupported();
        return list;
    }

    private static State[] States(byte[] raw, SaveField list)
    {
        var ids = new HashSet<uint>();
        return list.Elements(Row).Select(row =>
        {
            ulong Value(string name)
            {
                var f = row.ChildFields.Named(name);
                return f.Present ? f.Scalar(raw, f.TypeName, f.MetaSize) : 0;
            }
            uint key = (uint)Value(Id);
            if (key == 0 || !ids.Add(key) || Value(Open) > 1) throw Unsupported();
            return new State(key, Value(Open) == 1, (uint)Value(Item), Value(Count), (uint)Value(Quest), (uint)Value(Mission));
        }).ToArray();
    }

    // A scripted order can have a different quota from regular sales (e.g. the
    // Hernand honey delivery). Never change its goods or either quest identifier.
    private static Good[] Choices(Post post, State state)
    {
        if (state.Item == 0 ? state.Count != 0 : !post.goods.Any(g => g.key == state.Item)) return [];
        if (state.Mission == 0 && state.Quest == 0) return post.goods;
        var order = post.orders.SingleOrDefault(x => x.mission == state.Mission && x.item == state.Item);
        var good = post.goods.SingleOrDefault(x => x.key == state.Item);
        return order is null || good is null ? [] : [good with { amounts = [order.max] }];
    }

    public static object Read(SaveDocument d, string home)
    {
        var list = List(d.blob, d.Layout);
        if (list is null) return Array.Empty<object>();
        var catalog = Catalog(home);
        return States(d.blob, list).Select(s =>
        {
            var post = catalog.GetValueOrDefault(s.Key);
            var stock = post is null ? [] : Choices(post, s);
            return new
            {
                key = s.Key, name = post is null ? $"#{s.Key}" : Lang.Pick(post.name, post.en),
                open = s.Open, item = s.Item, count = s.Count, quest = s.Quest, mission = s.Mission,
                editable = stock.Length != 0,
                goods = stock.Select(g => new
                {
                    key = g.key, name = Lang.Pick(g.name, g.en), max = g.amounts.Max(), amounts = g.amounts
                }).ToArray()
            };
        }).ToArray();
    }

    public static void Apply(SaveDocument d, JsonElement a, string home)
    {
        uint Number(string name) => a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number &&
            v.TryGetUInt32(out uint value) ? value : throw Invalid();
        if (a.ValueKind != JsonValueKind.Object || !a.TryGetProperty("open", out var active) ||
            active.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw Invalid();
        bool open = active.GetBoolean();
        uint key = Number("key"), item = Number("item"), count = Number("count");
        var list = List(d.blob, d.Layout) ?? throw Unsupported();
        var expected = States(d.blob, list);
        int index = Array.FindIndex(expected, r => r.Key == key);
        if (index < 0 || !Catalog(home).TryGetValue(key, out var post)) throw Invalid();
        var state = expected[index];
        var choices = Choices(post, state);
        if (choices.Length == 0 || (item == 0
            ? open || count != 0 || state.Quest != 0 || state.Mission != 0
            : choices.SingleOrDefault(g => g.key == item) is not { } good || count > good.amounts.Max())) throw Invalid();
        expected[index] = state with { Open = open, Item = item, Count = count };
        if (expected[index] == state) return;

        // ListEdit identifies records by a u32, but RoyalSupplyKey is a u16.
        // Rebuild only the selected row, after checking a byte-exact round trip.
        var row = list.ListElements[index];
        int typeIndex = d.Layout.TypeIndex(Row);
        var type = d.Layout.Types[typeIndex];
        var fields = RecordLists.Fields(d.blob, type, row) ?? throw Unsupported();
        byte[] Encode(int start) => RecordLists.RowBytes(start, type, typeIndex, fields);
        if (!d.blob.AsSpan(row.StartOffset, row.EndOffset - row.StartOffset).SequenceEqual(Encode(row.StartOffset)))
            throw Unsupported();
        if (open != state.Open)
        {
            if (open) fields[Open] = new byte[] { 1 };
            else fields.Remove(Open);
        }
        if (item != state.Item)
        {
            if (item == 0) fields.Remove(Item);
            else
            {
                byte[] bytes = new byte[4];
                BinaryPrimitives.WriteUInt32LittleEndian(bytes, item);
                fields[Item] = bytes;
            }
        }
        if (count != state.Count)
        {
            if (count == 0) fields.Remove(Count);
            else
            {
                byte[] bytes = new byte[8];
                BinaryPrimitives.WriteUInt64LittleEndian(bytes, count);
                fields[Count] = bytes;
            }
        }
        var candidate = RecordLists.RewriteRegions(d.blob, n => new byte[n], [(row.StartOffset, row.EndOffset, Encode)]);
        d.Transact(candidate, [Block], (layout, _) =>
        {
            if (List(candidate, layout) is not { } after || !States(candidate, after).SequenceEqual(expected))
                throw new InvalidDataException(Lang.Pick("王室供货回读校验失败。", "Royal trading verification failed."));
        });
    }
}
