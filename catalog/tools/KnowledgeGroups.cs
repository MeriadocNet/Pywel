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
        // The editor exposes base-game journal entries only, irrespective of
        // which expansion files are installed or which keys a save has learned.
        Dictionary<uint, ClientRecord> Base(string name) =>
            ClientTables.Records(game.Tables(name).Where(layer => layer.Tag == ""));
        var records = Base("knowledgeinfo");
        var nodes = new Dictionary<uint, Node>();
        foreach (var (id, row) in Base("knowledgegroupinfo"))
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
        string target = Path.Combine(output, "knowledge-groups.json");
        File.WriteAllBytes(target + ".tmp", JsonSerializer.SerializeToUtf8Bytes(new { roots, groups, paths }, json));
        File.Move(target + ".tmp", target, true);
        Console.WriteLine($"knowledge-groups: {roots.Length} roots, {groups.Count} groups, {paths.Count} entries");
    }
}
