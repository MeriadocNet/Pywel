using System.Globalization;
using System.Text.Json;
using CDSE.Core.Saves;

namespace Pywel;

internal static class Research
{
    const string Block = "FactionSaveData";
    // The Kuku crafting tree is the journal's recipe group, not a faction node.
    const uint Kuku = 145, Pot = 1000083, Manuals = 14;
    sealed record Recipe(uint parent, uint item, uint group, string description, string descriptionEn);
    sealed record Project(uint Key, uint Id, uint Parent, uint[] Clues, string Description, string DescriptionEn,
        uint Item = 0, uint Group = 0);
    sealed record Tree(uint Location, Project[] Projects);
    sealed record Active(uint Id, uint Progress, bool Stopped, string Path, SaveField[] Fields);

    static InvalidDataException Invalid() => new(Lang.Pick("研究项目或前置关系不匹配，请重新生成游戏数据。",
        "Research data or prerequisites do not match. Rebuild the game catalog."));

    static Dictionary<uint, Tree> Trees(string home)
    {
        var trees = JsonSerializer.Deserialize<Dictionary<uint, Tree>>(
            File.ReadAllBytes(Path.Combine(home, "catalog", "research.json"))) ?? throw Invalid();
        var known = KnowledgeCatalog.Shared.ItemPaths;
        var recipes = JsonSerializer.Deserialize<Dictionary<uint, Recipe>>(
            File.ReadAllBytes(Path.Combine(home, "catalog", "kuku.json"))) ?? throw Invalid();
        var members = KnowledgeCatalog.Shared.Groups.Single(g => g.Key == Kuku).Members;
        if (!recipes.Keys.ToHashSet().SetEquals(members) || recipes[Pot].parent != 0 ||
            trees.ContainsKey(Kuku) || trees.ContainsKey(Manuals))
            throw Invalid();
        // Sort by material depth, keeping the game's branch order. A recipe can
        // be learned on its own, even if the component came from another source.
        List<Project> ordered = [];
        HashSet<uint> added = [];
        foreach (uint key in new[] { Pot, 1003037u, 1003035u, 1003034u, 1002246u, 1004148u }.Concat(members))
        {
            if (!added.Add(key)) continue;
            if (!recipes.TryGetValue(key, out var r) || !known.TryGetValue(key, out var path) ||
                path is not [14, Kuku, _] || path[^1] != r.group || DlcContent.Shared.Knowledge.Contains(key))
                throw Invalid();
            ordered.Add(new(key, key, r.parent, [], r.description, r.descriptionEn, r.item, r.group));
        }
        trees.Add(Kuku, new(Pot, ordered.ToArray()));
        foreach (var tree in trees.Values)
        {
            HashSet<uint> earlier = [], ids = [];
            bool Valid(uint key) => known.ContainsKey(key) &&
                (!DlcContent.Hidden || !DlcContent.Shared.Knowledge.Contains(key));
            if (!Valid(tree.Location) || tree.Projects.Length == 0) throw Invalid();
            foreach (var p in tree.Projects)
                if ((earlier.Count == 0 ? p.Parent != 0 : !earlier.Contains(p.Parent)) ||
                    !earlier.Add(p.Key) || !ids.Add(p.Id) || p.Id == 0 || !Valid(p.Key) ||
                    p.Clues.Any(c => !Valid(c))) throw Invalid();
        }
        if (!DlcContent.Hidden)
        {
            // Manuals are a journal hierarchy, never a timed research queue. The root,
            // chapter and group numbers are navigation keys, not learnable knowledge.
            var manuals = JsonSerializer.Deserialize<Dictionary<uint, Recipe>>(
                File.ReadAllBytes(Path.Combine(home, "catalog", "dlc-manuals.json"))) ?? throw Invalid();
            var expected = known.Where(p => p.Value is [Manuals, _, _] &&
                DlcContent.Shared.Knowledge.Contains(p.Key)).Select(p => p.Key);
            if (manuals.Count == 0 || !manuals.Keys.ToHashSet().SetEquals(expected) ||
                manuals.Any(p => p.Value.group != known[p.Key][2] || p.Value.parent != 0)) throw Invalid();
            trees.Add(Manuals, new(0, manuals.Select(p => new Project(p.Key, p.Key, known[p.Key][1], [],
                p.Value.description, p.Value.descriptionEn, p.Value.item, p.Value.group)).ToArray()));
        }
        return trees;
    }

    static Dictionary<uint, Active> ActiveProjects(SaveDocument d, Dictionary<uint, Tree> trees)
    {
        var block = d.Layout.Blocks.Single(b => b.Name == Block);
        var list = SaveRecords.Read(d.blob, d.Layout, Block).Fields.Named("_factionNodeElementSaveDataList");
        var rows = list.Elements("FactionNodeElementSaveData");
        Dictionary<uint, Active> active = [];
        for (int i = 0; i < rows.Length; i++)
        {
            var fields = rows[i].ChildFields;
            uint Read(string name, string type, int size)
            {
                var f = fields.Named(name);
                return f.Present ? checked((uint)f.Scalar(d.blob, type, size)) : 0;
            }
            uint node = Read("_ownerFactionKey", "FactionNodeKey", 4);
            if (node is Kuku or Manuals || !trees.ContainsKey(node)) continue;
            uint id = Read("_researchDataKey", "FactionResearchKey", 4);
            if (id != 0)
                active.Add(node, new(id, Read("_researchProgress", "uint32", 4),
                    Read("_isResearchAlreadyStop", "bool", 1) == 1, $"b{block.Index}/{list.FieldIndex}/{i}", fields));
        }
        return active;
    }

    public static object Read(SaveDocument d, string home)
    {
        var trees = Trees(home);
        var active = ActiveProjects(d, trees);
        var learned = d.ReadKnowledge();
        return trees.OrderBy(t => t.Key == Manuals ? 2 : t.Key == Kuku ? 1 : 0).ThenBy(t => t.Value.Location).Select(t =>
        {
            var running = active.GetValueOrDefault(t.Key);
            return new {
                node = t.Key, kuku = t.Key == Kuku, manuals = t.Key == Manuals,
                location = t.Value.Location, discovered = learned.GetValueOrDefault(t.Value.Location) > 0,
                active = running?.Id ?? 0, progress = running?.Progress ?? 0, stopped = running?.Stopped ?? false,
                projects = t.Value.Projects.Select(p => new {
                    key = p.Key, id = p.Id, parent = p.Parent, clues = p.Clues, item = p.Item, group = p.Group,
                    missing = p.Clues.Where(k => learned.GetValueOrDefault(k) == 0).ToArray(),
                    learned = learned.GetValueOrDefault(p.Key) > 0,
                    description = Lang.Pick(p.Description, p.DescriptionEn)
                }).ToArray()
            };
        }).ToArray();
    }

    public static void Apply(SaveDocument d, JsonElement a, string home)
    {
        var trees = Trees(home);
        uint node = a.Key("node"), key = a.Key();
        var tree = trees.GetValueOrDefault(node) ?? throw Invalid();
        var projects = tree.Projects.ToDictionary(p => p.Key);
        string action = a.Str("action");
        if (node == Manuals)
        {
            // Resolve the selection here, not from an arbitrary list supplied by the UI.
            uint[] selected = action switch
            {
                "learnOne" or "forgetOne" when projects.ContainsKey(key) => [key],
                "learnBranch" or "resetBranch" when key != 0 =>
                    tree.Projects.Where(p => p.Parent == key || p.Group == key).Select(p => p.Key).ToArray(),
                "learn" or "reset" when key == 0 => projects.Keys.ToArray(),
                _ => throw Invalid()
            };
            if (selected.Length == 0 || !a.TryGetProperty("total", out var total) ||
                total.ValueKind != JsonValueKind.Number || !total.TryGetInt32(out var count) || count != selected.Length)
                throw Invalid();
            d.EditKnowledge(selected.Order(), action is "forgetOne" or "resetBranch" or "reset"
                ? KnowledgeAction.Unlearn : KnowledgeAction.Learn);
            return;
        }
        var active = ActiveProjects(d, trees).GetValueOrDefault(node);
        if (key != 0 && !projects.ContainsKey(key)) throw Invalid();
        if (node == Kuku && key != 0 && action is "learnOne" or "forgetOne")
        {
            d.EditKnowledge([key], action == "learnOne" ? KnowledgeAction.Learn : KnowledgeAction.Unlearn);
            return;
        }
        if (action is "progress" or "pause")
        {
            if (key == 0 || active == null || active.Id != projects[key].Id) throw Invalid();
            var field = active.Fields.Named(action == "pause" ? "_isResearchAlreadyStop" : "_researchProgress");
            if (field.MetaKind != 0 || (action == "pause" ? field.TypeName != "bool" || field.MetaSize != 1 :
                field.TypeName != "uint32" || field.MetaSize != 4)) throw Invalid();
            string value = action == "pause" ? a.GetProperty("value").GetBoolean().ToString() :
                a.Key("value").ToString(CultureInfo.InvariantCulture);
            Explorer.Set(d, $"{active.Path}/{field.FieldIndex}", value);
            return;
        }
        bool reset = action == "reset";
        bool subtree = node == Kuku && action == "learnBranch" && key != 0;
        if (!reset && !subtree && action != "learn") throw Invalid();
        // Parents precede children. Learning a leaf includes its path. Resetting a
        // branch removes its descendants but preserves shared clues and location.
        HashSet<uint> keys = [];
        if (key == 0) keys.UnionWith(projects.Keys);
        else if (reset || subtree)
        {
            keys.Add(key);
            foreach (var p in tree.Projects) if (keys.Contains(p.Parent)) keys.Add(p.Key);
            if (subtree)
                for (uint k = projects[key].Parent; k != 0; k = projects[k].Parent) keys.Add(k);
        }
        else for (uint k = key; k != 0; k = projects[k].Parent) keys.Add(k);

        if (active != null && (!tree.Projects.Any(p => p.Id == active.Id) ||
            tree.Projects.Any(p => p.Id == active.Id && keys.Contains(p.Key))))
            throw new InvalidOperationException(Lang.Pick("请先在游戏中结束当前研究，再改动这条分支。",
                "Finish the active research in game before changing this branch."));
        if (!reset)
        {
            if (a.TryGetProperty("clues", out var clues) && clues.GetBoolean())
                keys.UnionWith(tree.Projects.Where(p => keys.Contains(p.Key)).SelectMany(p => p.Clues).ToArray());
            keys.Add(tree.Location);
        }
        d.EditKnowledge(keys.Order(), reset ? KnowledgeAction.Unlearn : KnowledgeAction.Learn);
    }
}
