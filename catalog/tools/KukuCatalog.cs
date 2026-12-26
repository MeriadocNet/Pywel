using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

internal static class KukuCatalog
{
    internal sealed record Blueprint(uint parent, uint item, uint group, string description, string descriptionEn);
    private sealed record Recipe(uint item, uint group, string zh, string en, Ingredient[] inputs);
    private sealed record Ingredient(uint key, ulong quantity, bool group);
    private const uint Kuku = 145, Crafting = 14;

    // A crafting manual has a chapter and a subgroup. Both must be visible in the journal.
    private static IEnumerable<(uint chapter, uint group, uint key)> Members(Dictionary<uint, ClientRecord> groups)
    {
        var chapters = groups.Where(p => p.Value.Bytes.Span[p.Value.Prefix + 1] == 1 &&
            BinaryPrimitives.ReadUInt32LittleEndian(p.Value.Bytes.Span[(p.Value.Prefix + 12)..]) == Crafting)
            .Select(p => p.Key).ToHashSet();
        foreach (var (id, row) in groups)
        {
            var r = new ClientReader(row.Bytes, row.Prefix);
            var flags = r.Take(4);
            r.Take(8);
            uint parent = r.U32();
            if (!chapters.Contains(parent) || flags[1] != 1) continue;
            r.Take(8);
            r.Reference(9, 0x92, id);
            r.Reference(9, 0x94, id, true);
            r.Reference(9, 0x93, id, true);
            foreach (uint key in r.Array32()) yield return (parent, id, key);
        }
    }

    private static string DescriptionId(ClientRecord row)
    {
        // The localized owner is a hash, not the knowledge key.
        ReadOnlySpan<byte> member = [9, 0x91, 4, 0, 0];
        int i = row.Bytes.Span.IndexOf(member);
        if (i < row.Prefix || i + 13 > row.Bytes.Length) throw new InvalidDataException("Missing crafting manual.");
        uint owner = BinaryPrimitives.ReadUInt32LittleEndian(row.Bytes.Span[(i + 5)..]);
        return new ClientReader(row.Bytes, i).Reference(9, 0x491, owner);
    }

    private static Ingredient[] Ingredients(ClientRecord recipe, uint key, bool kuku)
    {
        var r = new ClientReader(recipe.Bytes, recipe.Prefix);
        r.Take(22);
        if (r.U32() != key || (r.U16() == 205) != kuku) throw new InvalidDataException("Unexpected crafting key or tool.");
        r.SkipText(); // Optional cooking tag.
        // The two pilotable machines have an additional condition and label.
        if (r.Count(1) == 1)
        {
            r.Take(16);
            r.Reference(0x0d, 0x400d0, BinaryPrimitives.ReadUInt32LittleEndian(recipe.Bytes.Span));
        }
        List<Ingredient> inputs = [];
        for (int i = r.Count(100); i > 0; i--)
        {
            uint item = r.U32();
            r.Take(8);
            inputs.Add(new(item, r.U64(), false));
            r.Take(10);
        }
        // Some DLC recipes accept any item from a group (grain, shells, etc.).
        for (int i = r.Count(100); i > 0; i--)
        {
            inputs.Add(new(r.U16(), r.U64(), true));
            r.Take(2);
        }
        if (inputs.Count == 0 || inputs.Any(i => i.key == 0 || i.quantity == 0))
            throw new InvalidDataException($"Invalid ingredient in manual {key}.");
        return inputs.ToArray();
    }

    private static Dictionary<uint, Recipe> Recipes(GameFiles game, bool kuku)
    {
        Dictionary<uint, ClientRecord> Table(string name) =>
            ClientTables.Records(kuku ? game.Tables(name).Take(1) : game.Tables(name));
        Dictionary<string, string> Labels(string name, bool english)
        {
            var result = new Dictionary<string, string>();
            var layers = game.ReadLayers(english ? "0020" : "0032",
                $"gamedata/stringtable/binary__/{(english ? "eng" : "zho-cn")}/{name}.paloc");
            foreach (var (_, layer) in kuku ? layers.Take(1) : layers)
                foreach (var pair in ClientTables.Strings(layer)) result[pair.Key] = pair.Value;
            return result;
        }
        var groups = Table("knowledgegroupinfo");
        if (groups[Kuku].Name != "KnowledgeGroup_CraftingRecipe_Kuku" || groups[Crafting].Name != "KnowledgeGroup_CraftingRecipe")
            throw new InvalidDataException("Unknown crafting journal group.");
        var knowledge = Table("knowledgeinfo");
        // A DLC chapter may contain many base manuals. Only take newly introduced keys.
        var baseKeys = kuku ? null : ClientTables.Records(game.Tables("knowledgeinfo").Take(1)).Keys.ToHashSet();
        var recipes = Table("multichangeinfo").Values.ToDictionary(r => r.Name, StringComparer.OrdinalIgnoreCase);
        var items = Table("iteminfo").ToDictionary(p => p.Value.Name, p => p.Key, StringComparer.OrdinalIgnoreCase);
        var zh = Labels("knowledge", false);
        var en = Labels("knowledge", true);
        var itemZh = Labels("item", false);
        var itemEn = Labels("item", true);
        var groupZh = Labels("itemgroup", false);
        var groupEn = Labels("itemgroup", true);
        var references = new Regex(@"\{StaticInfo:MultiChange:([A-Za-z0-9_]+)(?::1)?\}", RegexOptions.IgnoreCase);
        var rows = new Dictionary<uint, Recipe>();
        foreach (var (chapter, group, key) in Members(groups))
        {
            if (kuku ? chapter != Kuku : baseKeys!.Contains(key)) continue;
            var row = knowledge[key];
            if (row.Bytes.Span[row.Prefix] != 1) continue;
            string label = DescriptionId(row);
            string code = references.Match(zh[label]).Groups[1].Value;
            if ((kuku && code == "") || references.Match(en[label]).Groups[1].Value != code)
                throw new InvalidDataException($"Missing or mismatched crafting reference {key}.");
            // Building guides and quest blueprints can have prose but no crafting recipe.
            Ingredient[] inputs = code == "" ? [] : Ingredients(recipes.GetValueOrDefault(code + "_0") ?? recipes[code], key, kuku);
            string Describe(string text, Dictionary<string, string> names, Dictionary<string, string> categories, string separator)
            {
                static string Id(uint key, uint field) => (((ulong)key << 32) | field).ToString(CultureInfo.InvariantCulture);
                string Name(Ingredient i) => i.group ? categories[Id(i.key, 0x80)] : names[Id(i.key, 0x70)];
                string materials = string.Join(separator, inputs.Select(i => $"{Name(i)} × {i.quantity}"));
                text = references.Replace(text, _ => materials);
                text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, @"\{[^{}]*#([^{}]*)\}", "$1");
                text = Regex.Replace(text, @"\{StaticInfo:Item:([A-Za-z0-9_]+)\}",
                    match => names[Id(items[match.Groups[1].Value], 0x70)], RegexOptions.IgnoreCase);
                return Regex.Replace(text, "<[^>]+>", "").Trim();
            }
            rows.Add(key, new(items.GetValueOrDefault(code), group,
                Describe(zh[label], itemZh, groupZh, "、"), Describe(en[label], itemEn, groupEn, ", "), inputs));
        }
        if (kuku && rows[1000083].item != items["Item_Kuku_Pot"])
            throw new InvalidDataException("Invalid Kuku Pot item.");
        return rows;
    }

    // A manual can list several different products. Resolve each localized
    // MultiChange reference separately and verify its knowledge link. Some
    // manuals (e.g. construction plans) are pure prose without ingredients.
    public static Dictionary<uint, object> Library(GameFiles game, Dictionary<uint, ClientRecord> items)
    {
        Dictionary<uint, ClientRecord> Table(string name) => ClientTables.Records(game.Tables(name));
        Dictionary<string, string> Text(string name, bool english)
        {
            var labels = new Dictionary<string, string>();
            foreach (var (_, layer) in game.ReadLayers(english ? "0020" : "0032",
                $"gamedata/stringtable/binary__/{(english ? "eng" : "zho-cn")}/{name}.paloc"))
                foreach (var (id, text) in ClientTables.Strings(layer)) labels[id] = text;
            return labels;
        }
        var groups = Table("knowledgegroupinfo");
        var knowledge = Table("knowledgeinfo");
        var zh = Text("knowledge",false);
        var en = Text("knowledge",true);
        var groupZh = Text("itemgroup",false);
        var groupEn = Text("itemgroup",true);
        var codes = items.ToDictionary(p => p.Value.Name, p => p.Key, StringComparer.OrdinalIgnoreCase);
        var recipes = Table("multichangeinfo").ToLookup(p => p.Value.Name, StringComparer.OrdinalIgnoreCase);
        var references = new Regex(@"\{StaticInfo:MultiChange:([A-Za-z0-9_]+)(?::1)?\}", RegexOptions.IgnoreCase);
        var itemRef = new Regex(@"\{StaticInfo:Item:([A-Za-z0-9_]+)\}", RegexOptions.IgnoreCase);
        var itemZh = Text("item",false);
        var itemEn = Text("item",true);
        var allowed = new Dictionary<uint,uint[]>();
        foreach (var (key, (_, reader)) in ClientTables.Records16(game.Tables("itemgroupinfo")))
        {
            // ItemGroupInfo lists subgroups followed by the concrete item keys
            // the client accepts. Do not expand subgroups heuristically.
            try
            {
                reader.Take(11);
                reader.Reference(8,0x80,key);
                reader.Take(2*reader.Count(4096));
                var keys=reader.Array32();
                if (keys.All(items.ContainsKey)) allowed[key]=keys.Distinct().ToArray();
            }
            catch (InvalidDataException) { /* Some non-crafting categories omit their display label. */ }
        }
        static string Id(uint key,uint member) => (((ulong)key<<32)|member).ToString(CultureInfo.InvariantCulture);
        var result = new Dictionary<uint,object>();
        int variants=0;
        foreach(var (_,_,key) in Members(groups))
        {
            if(!knowledge.TryGetValue(key,out var manual) || manual.Bytes.Span[manual.Prefix]!=1 || result.ContainsKey(key)) continue;
            string id=DescriptionId(manual);
            var texts=new[]{zh.GetValueOrDefault(id,""),en.GetValueOrDefault(id,"")};
            var options=new List<object>();
            var lists=new Dictionary<string,Ingredient[]>(StringComparer.OrdinalIgnoreCase);
            var seen=new HashSet<uint>();
            foreach(string code in texts.SelectMany(text=>references.Matches(text).Select(m=>m.Groups[1].Value)).Distinct(StringComparer.OrdinalIgnoreCase))
                foreach(var (recipeId,row) in recipes[code+"_0"].Concat(recipes[code]))
                {
                    if(row.Bytes.Length<row.Prefix+28 || !seen.Add(recipeId)) continue;
                    var reader=new ClientReader(row.Bytes,row.Prefix+22);
                    if(reader.U32()!=key) continue;
                    ushort tool=reader.U16();
                    var inputs=Ingredients(row,key,tool==205);
                    lists.TryAdd(code,inputs);
                    options.Add(new
                    {
                        recipeId,code=row.Name,tool,item=codes.GetValueOrDefault(code),
                        inputs=inputs.Select(i=>new
                        {
                            i.key,i.quantity,i.group,
                            choices=i.group?allowed.GetValueOrDefault(i.key,[]):items.ContainsKey(i.key)?[i.key]:Array.Empty<uint>(),
                            name=i.group?groupZh.GetValueOrDefault(Id(i.key,0x80)):"",
                            en=i.group?groupEn.GetValueOrDefault(Id(i.key,0x80)):""
                        }).ToArray()
                    });
                }
            string Describe(string text,Dictionary<string,string> names,Dictionary<string,string> categories,string separator)
            {
                string Name(Ingredient i)=>(i.group?categories:names).GetValueOrDefault(Id(i.key,i.group?0x80u:0x70u),"#"+i.key);
                text=references.Replace(text,m=>lists.TryGetValue(m.Groups[1].Value,out var inputs)?
                    string.Join(separator,inputs.Select(i=>$"{Name(i)} × {i.quantity}")):m.Groups[1].Value);
                text=itemRef.Replace(text,m=>codes.TryGetValue(m.Groups[1].Value,out uint item)?
                    names.GetValueOrDefault(Id(item,0x70),m.Groups[1].Value):m.Groups[1].Value);
                text=Regex.Replace(text,@"<br\s*/?>","\n",RegexOptions.IgnoreCase);
                text=Regex.Replace(text,@"\{[^{}]*#([^{}]*)\}","$1");
                return Regex.Replace(text,"<[^>]+>","").Trim();
            }
            variants+=options.Count;
            result.Add(key,new {description=Describe(texts[0],itemZh,groupZh,"、"),
                descriptionEn=Describe(texts[1],itemEn,groupEn,", "),options});
        }
        Console.WriteLine($"Crafting variants: {variants}");
        return result;
    }

    public static Dictionary<uint, Blueprint> Manuals(GameFiles game)
    {
        if (game.Dlcs.Length == 0) return [];
        // Classify by the journal rather than inventing timed research dependencies.
        return Recipes(game, false).ToDictionary(p => p.Key, p =>
            new Blueprint(0, p.Value.item, p.Value.group, p.Value.zh, p.Value.en));
    }

    public static Dictionary<uint, Blueprint> Read(GameFiles game)
    {
        var rows = Recipes(game, true);
        // Edges represent consumed Kuku products, not timed faction research.
        var sources = rows.Where(p => p.Value.item != 0).ToDictionary(p => p.Value.item, p => p.Key);
        var result = new Dictionary<uint, Blueprint>();
        foreach (var (key, recipe) in rows)
        {
            uint parent = recipe.inputs.Where(i => !i.group && sources.ContainsKey(i.key))
                .Select(i => sources[i.key]).Distinct().SingleOrDefault();
            result.Add(key, new(parent, recipe.item, recipe.group, recipe.zh, recipe.en));
        }
        if (result.Where(p => p.Value.parent == 0).SingleOrDefault().Key != 1000083)
            throw new InvalidDataException("Invalid Kuku Pot recipe root.");
        return result;
    }
}
