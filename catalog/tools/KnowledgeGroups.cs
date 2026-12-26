using System.Text.Json;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

internal static class KnowledgeGroups
{
    private sealed record Node(bool Visible, string Label, uint Parent, uint[] Keys, uint[] Children);
    private sealed record Category(string name, string en, uint parent, uint[] children, uint[] keys, uint[] members);

    public static void Export(GameFiles game, Dictionary<string, string> texts, Dictionary<string, string> english,
        Dictionary<uint, string> names, string output, JsonSerializerOptions json)
    {
        // DLC groups can replace an existing parent as well as add new leaves.
        var records = ClientTables.Records(game.Tables("knowledgeinfo"));
        var nodes = new Dictionary<uint, Node>();
        foreach (var (id, row) in ClientTables.Records(game.Tables("knowledgegroupinfo")))
        {
            var r = new ClientReader(row.Bytes, row.Prefix);
            var flags = r.Take(4);
            r.Take(8);
            uint parent = r.U32();
            r.Take(8);
            var label = r.Reference(9, 0x92, id);
            r.Reference(9, 0x94, id, true);
            r.Reference(9, 0x93, id, true);
            nodes.Add(id, new(flags[1] == 1, label, parent, r.Array32(), r.Array32()));
            if (r.Remaining != 0 || flags[1] > 1)
                throw new InvalidDataException($"Unknown knowledge group layout {id}.");
        }

        var groups = new Dictionary<uint, Category>();
        var paths = new Dictionary<uint, uint[]>();
        var seen = new HashSet<uint>();
        bool Visit(uint id, uint parent, uint[] ancestors)
        {
            if (!seen.Add(id) || !nodes.TryGetValue(id, out var node) || node.Parent != parent)
                throw new InvalidDataException($"Invalid knowledge group {id}.");
            if (!node.Visible) return false;
            uint[] path = [.. ancestors, id];
            var keys = node.Keys.Where(key =>
            {
                var row = records[key];
                return row.Bytes.Span[row.Prefix] == 1;
            }).ToArray();
            foreach (var key in keys)
                if (!paths.TryAdd(key, path) || string.IsNullOrWhiteSpace(names.GetValueOrDefault(key)))
                    throw new InvalidDataException($"Duplicate or unnamed journal entry {key}.");
            var children = node.Children.Where(child => Visit(child, id, path)).ToArray();
            uint[] members = [.. keys, .. children.SelectMany(child => groups[child].members)];
            if (members.Length == 0) return false;
            if (string.IsNullOrWhiteSpace(texts.GetValueOrDefault(node.Label)))
                throw new InvalidDataException($"Missing knowledge group name {id}.");
            groups.Add(id, new(texts[node.Label].Trim(), english.GetValueOrDefault(node.Label, $"Group {id}").Trim(), parent, children, keys, members));
            return true;
        }
        var roots = nodes.Keys.Where(id => nodes[id].Parent == 0 && Visit(id, 0, [])).ToArray();
        if (roots.Length == 0) throw new InvalidDataException("No journal categories found.");
        // Journal visibility is independent of the existence of a KnowledgeKey.
        // Keep omitted rows and entirely hidden roots in their own tree. Keep
        // normal group counts and bulk operations unchanged.
        var hidden = new Dictionary<uint,Category>();
        var hiddenPaths = new Dictionary<uint,uint[]>();
        var codes = new Dictionary<uint,string>();
        var traversed = new HashSet<uint>();
        bool Extra(uint id,uint parent,uint[] ancestors)
        {
            if (!traversed.Add(id) || !nodes.TryGetValue(id,out var node) || node.Parent != parent)
                throw new InvalidDataException($"Unknown hidden knowledge group {id}.");
            uint[] branch = [..ancestors,id];
            var keys=node.Keys.Where(key=>records.ContainsKey(key) && !paths.ContainsKey(key)).ToArray();
            foreach(uint key in keys)
            {
                if(!hiddenPaths.TryAdd(key,branch))
                    throw new InvalidDataException($"Duplicate knowledge {key}.");
                codes[key]=records[key].Name;
            }
            var children=node.Children.Where(c=>Extra(c,id,branch)).ToArray();
            uint[] members=[..keys,..children.SelectMany(c=>hidden[c].members)];
            if(members.Length==0)return false;
            string Fallback(bool en)=>id switch
            {
                1=>en?"Skills":"技能",3=>en?"Abyss gates":"阿比斯之门",10=>en?"Game systems":"系统与交互",
                18=>en?"Challenges":"挑战",20=>en?"Music":"音乐",60=>en?"Equipment":"装备",
                770=>en?"Other quest flags":"其他任务标记",1117=>en?"Other creatures":"其他生物",
                1852=>en?"Wanted notices":"通缉公告",999999=>en?"Stats":"属性",
                _=>en?$"Group #{id}":$"分组 #{id}"
            };
            string Name(Dictionary<string,string> catalog,bool en)
            {
                string label=catalog.GetValueOrDefault(node.Label,"").Trim();
                return string.IsNullOrEmpty(label) || label=="-" ? Fallback(en) : label;
            }
            hidden[id]=new(Name(texts,false),Name(english,true),parent,children,keys,members);
            return true;
        }
        var extraRoots=nodes.Keys.Where(k=>nodes[k].Parent==0 && Extra(k,0,[]))
            .OrderBy(k=>Array.IndexOf(roots,k)<0?int.MaxValue:Array.IndexOf(roots,k)).ToArray();
        string separate=Path.Combine(output,"knowledge-hidden.json");
        File.WriteAllBytes(separate+".tmp",JsonSerializer.SerializeToUtf8Bytes(
            new{roots=extraRoots,groups=hidden,paths=hiddenPaths,codes},json));
        File.Move(separate+".tmp",separate,true);
        Console.WriteLine($"knowledge-hidden: {extraRoots.Length} roots, {hidden.Count} groups, {hiddenPaths.Count} entries");
        string target = Path.Combine(output, "knowledge-groups.json");
        File.WriteAllBytes(target + ".tmp", JsonSerializer.SerializeToUtf8Bytes(new { roots, groups, paths }, json));
        File.Move(target + ".tmp", target, true);
        Console.WriteLine($"knowledge-groups: {roots.Length} roots, {groups.Count} groups, {paths.Count} entries");
    }
}
