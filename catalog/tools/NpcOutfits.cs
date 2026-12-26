using System.Text.Json;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

// CharacterInfo references the actual ItemInfo keys. Knowledge links and
// character groups classify the wearer, never a guessed item of the same name.
internal static class NpcOutfits
{
    internal sealed record Outfit(string code, string model, string appearance, string[] groups,
        uint[] journal, uint[] items, uint[] clothes, uint[] similar, bool unreadable);

    public static Dictionary<uint, Outfit> Build(GameFiles game, string output, Dictionary<uint, ClientRecord> characters,
        Dictionary<uint, ClientRecord> records, Dictionary<uint, string> names, Dictionary<uint, ClientRecord> knowledge)
    {
        var result = new Dictionary<uint, Outfit>();
        var sets = ClientTables.Records16(game.Tables("charactergroupinfo"))
            .ToDictionary(p => p.Value.Name, p =>
            {
                var r = p.Value.Reader;
                r.Take(5);
                return r.Array32().ToHashSet();
            });
        var people = new HashSet<uint>();
        var greymanes = new HashSet<uint>();
        var bosses = new HashSet<uint>();
        var journal = new Dictionary<uint, List<uint>>();
        // Named characters can be linked only through hidden knowledge. Use
        // the same references in the wardrobe and the relationship editor.
        foreach (string table in new[] { "knowledge-groups.json", "knowledge-hidden.json" })
        {
            string path = Path.Combine(output, table);
            if (!File.Exists(path)) continue;
            using var file = JsonDocument.Parse(File.ReadAllBytes(path));
            var groups = file.RootElement.GetProperty("groups");
            void Link(string group, HashSet<uint> target)
            {
                if (!groups.TryGetProperty(group, out var source)) return;
                foreach (var node in source.GetProperty("members").EnumerateArray())
                {
                    uint id = node.GetUInt32();
                    if (!knowledge.TryGetValue(id, out var record)) continue;
                    var keys = new ClientReader(record.Bytes, record.Prefix + 58).Array32();
                    foreach (uint key in keys.Where(characters.ContainsKey))
                    {
                        target.Add(key);
                        if (!journal.TryGetValue(key, out var refs)) journal[key] = refs = [];
                        refs.Add(id);
                    }
                }
            }
            Link("2", people);
            Link("11", bosses);
            Link("201", greymanes);
        }
        var matches = AppearanceMatches.Build(game, characters, records, names);
        var types = records.ToDictionary(p => p.Key, p => ClientTables.ItemU32(p.Value, ClientTables.ItemEquipType));
        var equipment = types.Where(p => p.Value != 0).Select(p => p.Key).ToHashSet();
        var costumeTypes = PlayerSlots.CostumeTypes(ClientTables.Records(game.Tables("equipslotinfo")));
        foreach (var (key, row) in characters)
        {
            bool unreadable = false;
            string model = "", appearance = "";
            uint[] fixedItems = [];
            try { (model, appearance, fixedItems) = CharacterGear.Read(row, names, equipment); }
            catch (InvalidDataException e)
            {
                // A changed actor layout must not block the rest of the editor
                // or be mistaken for an NPC with a known empty equipment list.
                unreadable = true;
                Console.Error.WriteLine($"Character {key}: {e.Message}");
            }
            bool Has(string name) => sets.GetValueOrDefault("CharacterGroup_" + name)?.Contains(key) ?? false;
            string[] parts = row.Name.ToLowerInvariant().Split('_');
            var groups = new List<string>();
            if (parts.Contains("witch") || parts.Contains("witchbari") || parts.Contains("maegu") ||
                parts.Contains("woosa")) groups.Add("witch");
            if (Has("Tier_Boss") || Has("Tier_MiddleBoss") || bosses.Contains(key) ||
                parts[0] is "boss" or "middleboss") groups.Add("boss");
            if (people.Contains(key)) groups.Add("story");
            if (greymanes.Contains(key) || Has("All_Graymane") || Has("Ally_Mercenary")) groups.Add("allies");
            if (Has("Tier_Elite")) groups.Add("elite");
            if (Has("All_Citizen")) groups.Add("resident");
            if (parts.Contains("unique")) groups.Add("unique");
            if (key is 1 or 4 or 6) groups.Add("hero");
            if (groups.Count == 0) groups.Add("other");
            var items = fixedItems.Distinct().ToArray();
            var clothes = items.Where(id => costumeTypes.Contains(types[id])).ToArray();
            result.Add(key,new(row.Name, model, Path.GetFileName(appearance), groups.ToArray(),
                journal.GetValueOrDefault(key)?.Distinct().ToArray() ?? [], items, clothes,
                matches.GetValueOrDefault(key, []).Except(items).ToArray(), unreadable));
        }
        // Some boss clones are ordinary monsters in the tier table. Only
        // inherit the boss filter for an identical, nonempty costume and body.
        static (string, string, string) Signature(Outfit o) =>
            (o.model, o.appearance, string.Join(",", o.clothes.Order()));
        var known = result.Values.Where(o => o.groups.Contains("boss") && o.clothes.Length > 0 &&
            o.model.Length > 0 && o.appearance.Length > 0).Select(Signature).ToHashSet();
        foreach (var (id, o) in result.ToArray())
        {
            if (!o.groups.Contains("boss") && o.code.Split('_').Contains("clone", StringComparer.OrdinalIgnoreCase) &&
                known.Contains(Signature(o)))
                result[id] = o with { groups = ["boss", .. o.groups.Where(g => g != "other")] };
        }
        return result;
    }
}
