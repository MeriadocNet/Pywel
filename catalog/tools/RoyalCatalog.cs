using System.Globalization;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

internal static class RoyalCatalog
{
    internal sealed record Good(uint key, string name, string en, uint[] amounts);
    internal sealed record Order(uint mission, uint item, uint max);
    internal sealed record Post(string name, string en, Good[] goods, Order[] orders);

    // RoyalSupply uses 16-bit keys. Each post has a separate list of scripted
    // deliveries, followed by repeatable orders with several quantities per item.
    public static Dictionary<uint, Post> Read(GameFiles game)
    {
        var posts = new Dictionary<uint, Post>();
        var tables = ClientTables.Records16(game.Tables("royalsupply"));
        var zh = Labels(game, "0032", "zho-cn");
        var en = Labels(game, "0020", "eng");
        foreach (var (key, (code, r)) in tables)
        {
            var (name, english) = code switch
            {
                "RoyalSupply_Hernand" => ("埃尔南德", "Hernand"),
                "RoyalSupply_Demeniss" => ("德梅尼斯", "Demeniss"),
                "RoyalSupply_Varnia" => ("巴尔尼亚", "Varnia"),
                "RoyalSupply_Delesyia" => ("德雷西亚", "Delesyia"),
                _ => throw new InvalidDataException($"Unknown RoyalSupply post {code}.")
            };
            if (r.U32() == 0 || r.U32() != 0) throw Invalid();
            var orders = new List<Order>();
            int scripted = r.Count();
            for (int i = 0; i < scripted; i++)
            {
                uint mission = r.U32();
                if (mission == 0 || r.U32() != 1 || r.U32() != 0 || r.U32() != mission) throw Invalid();
                orders.Add(new(mission, r.U32(), Quantity(r)));
            }
            int count = r.Count();
            var amounts = new Dictionary<uint, SortedSet<uint>>();
            for (int i = 0; i < count; i++)
            {
                if (r.U64() != 0) throw Invalid();
                uint item = r.U32();
                if (!amounts.TryGetValue(item, out var values)) amounts.Add(item, values = []);
                values.Add(Quantity(r));
            }
            if (r.Remaining != 0 || count == 0 || orders.Any(x => !amounts.ContainsKey(x.item))) throw Invalid();
            var goods = amounts.Select(p =>
            {
                // ItemInfo name references use the item key and member 0x70.
                string id = (((ulong)p.Key << 32) | 0x70).ToString(CultureInfo.InvariantCulture);
                if (!zh.TryGetValue(id, out string? label) || !en.TryGetValue(id, out string? translation)) throw Invalid();
                return new Good(p.Key, label, translation, p.Value.ToArray());
            }).ToArray();
            posts.Add(key, new(name, english, goods, orders.ToArray()));
        }
        return posts;
    }

    private static Dictionary<string, string> Labels(GameFiles game, string archive, string language)
    {
        var labels = new Dictionary<string, string>();
        foreach (var (_, layer) in game.ReadLayers(archive, $"gamedata/stringtable/binary__/{language}/item.paloc"))
            foreach (var (key, value) in ClientTables.Strings(layer)) labels[key] = value;
        return labels;
    }

    private static uint Quantity(ClientReader r) => r.U64() is > 0 and <= int.MaxValue and var n ? (uint)n : throw Invalid();
    private static InvalidDataException Invalid() => new("Unsupported RoyalSupply layout or missing item.");
}
