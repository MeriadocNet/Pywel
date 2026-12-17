using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

internal static class KukuCatalog
{
    internal sealed record Blueprint(uint parent, uint item, uint group, string description, string descriptionEn);
    private sealed record Recipe(uint item, uint group, string zh, string en, (uint item, ulong count)[] inputs);
    private const uint Kuku = 145;

    // The journal category includes entries such as Abyssal Fusion and A.T.A.G.
    // that do not mention Kuku in their names. Preserve the game's six groups.
    private static IEnumerable<(uint group, uint key)> Members(Dictionary<uint, ClientRecord> groups)
    {
        foreach (var (id, row) in groups)
        {
            var r = new ClientReader(row.Bytes, row.Prefix);
            var flags = r.Take(4);
            r.Take(8);
            if (r.U32() != Kuku || flags[1] != 1) continue;
            r.Take(8);
            r.Reference(9, 0x92, id);
            r.Reference(9, 0x94, id, true);
            r.Reference(9, 0x93, id, true);
            foreach (uint key in r.Array32()) yield return (id, key);
        }
    }

    private static string DescriptionId(ClientRecord row)
    {
        // The localized owner is a hash, not the knowledge key.
        ReadOnlySpan<byte> member = [9, 0x91, 4, 0, 0];
        int i = row.Bytes.Span.IndexOf(member);
        if (i < row.Prefix || i + 13 > row.Bytes.Length) throw new InvalidDataException("Missing Kuku manual.");
        uint owner = BinaryPrimitives.ReadUInt32LittleEndian(row.Bytes.Span[(i + 5)..]);
        return new ClientReader(row.Bytes, i).Reference(9, 0x491, owner);
    }

    private static (uint item, ulong count)[] Ingredients(ClientRecord recipe, uint key)
    {
        var r = new ClientReader(recipe.Bytes, recipe.Prefix);
        r.Take(22);
        if (r.U32() != key || r.U16() != 205) throw new InvalidDataException("Unexpected Kuku crafting key or tool.");
        r.Take(4);
        // The two pilotable machines have an additional condition and label.
        int conditions = r.Count(1);
        if (conditions == 1)
        {
            r.Take(16);
            r.Reference(0x0d, 0x400d0, BinaryPrimitives.ReadUInt32LittleEndian(recipe.Bytes.Span));
        }
        var ingredients = new (uint item, ulong count)[r.Count(100)];
        for (int i = 0; i < ingredients.Length; i++)
        {
            uint item = r.U32();
            r.Take(8);
            ulong quantity = r.U64();
            r.Take(10);
            if (item == 0 || quantity == 0) throw new InvalidDataException("Invalid Kuku ingredient.");
            ingredients[i] = (item, quantity);
        }
        return ingredients;
    }

    public static Dictionary<uint, Blueprint> Read(GameFiles game)
    {
        Dictionary<uint, ClientRecord> Table(string name) => ClientTables.Records(game.Tables(name).Take(1));
        Dictionary<string, string> Labels(string name, bool english) => ClientTables.Strings(game.Read(
            english ? "0020" : "0032", $"gamedata/stringtable/binary__/{(english ? "eng" : "zho-cn")}/{name}.paloc"));
        var groups = Table("knowledgegroupinfo");
        if (groups[Kuku].Name != "KnowledgeGroup_CraftingRecipe_Kuku")
            throw new InvalidDataException("Unknown Kuku journal group.");
        var knowledge = Table("knowledgeinfo");
        var recipes = Table("multichangeinfo").Values.ToDictionary(r => r.Name, StringComparer.OrdinalIgnoreCase);
        var items = Table("iteminfo").ToDictionary(p => p.Value.Name, p => p.Key, StringComparer.OrdinalIgnoreCase);
        var zh = Labels("knowledge", false);
        var en = Labels("knowledge", true);
        var itemZh = Labels("item", false);
        var itemEn = Labels("item", true);
        var references = new Regex(@"\{StaticInfo:MultiChange:([A-Za-z0-9_]+)(?::1)?\}");
        var rows = new Dictionary<uint, Recipe>();
        foreach (var (group, key) in Members(groups))
        {
            var row = knowledge[key];
            if (row.Bytes.Span[row.Prefix] != 1) continue;
            string label = DescriptionId(row);
            string code = references.Match(zh[label]).Groups[1].Value;
            if (code == "" || references.Match(en[label]).Groups[1].Value != code)
                throw new InvalidDataException($"Missing or mismatched Kuku recipe {key}.");
            var recipe = recipes.GetValueOrDefault(code + "_0") ?? recipes[code];
            var inputs = Ingredients(recipe, key);
            string Describe(string text, Dictionary<string, string> names, string separator)
            {
                string Name(uint item) => names[(((ulong)item << 32) | 0x70).ToString(CultureInfo.InvariantCulture)];
                string materials = string.Join(separator, inputs.Select(i => $"{Name(i.item)} × {i.count}"));
                text = references.Replace(text, _ => materials);
                text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, @"\{[^{}]*#([^{}]*)\}", "$1");
                text = Regex.Replace(text, @"\{StaticInfo:Item:([A-Za-z0-9_]+)\}",
                    match => Name(items[match.Groups[1].Value]), RegexOptions.IgnoreCase);
                return Regex.Replace(text, "<[^>]+>", "").Trim();
            }
            // A mount is not an inventory item. Leave its item key unset.
            rows.Add(key, new(items.GetValueOrDefault(code), group,
                Describe(zh[label], itemZh, "、"), Describe(en[label], itemEn, ", "), inputs));
        }

        // Edges represent consumed Kuku products, not timed faction research.
        var sources = rows.Where(p => p.Value.item != 0).ToDictionary(p => p.Value.item, p => p.Key);
        var result = new Dictionary<uint, Blueprint>();
        foreach (var (key, recipe) in rows)
        {
            uint parent = recipe.inputs.Where(i => sources.ContainsKey(i.item))
                .Select(i => sources[i.item]).Distinct().SingleOrDefault();
            result.Add(key, new(parent, recipe.item, recipe.group, recipe.zh, recipe.en));
        }
        if (result.Values.Where(b => b.parent == 0).SingleOrDefault()?.item != items["Item_Kuku_Pot"])
            throw new InvalidDataException("Invalid Kuku Pot recipe root.");
        return result;
    }
}
