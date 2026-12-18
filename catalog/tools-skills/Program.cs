using System.Buffers.Binary;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;
using ImageMagick;

if (args.Length != 2 || !File.Exists(Path.Combine(args[0], "0008", "0.pamt")))
    throw new ArgumentException("SkillTree <game directory> <editor directory>");
var game = new GameFiles(args[0]);
var root = Path.GetFullPath(args[1]);
var output = Path.Combine(root, "catalog");
if (output.StartsWith(Path.TrimEndingDirectorySeparator(game.Game) + Path.DirectorySeparatorChar,
        StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("Please use the editor directory as output.");

static void Check(bool condition, string error)
{
    if (!condition) throw new InvalidDataException(error);
}
Dictionary<uint, ClientRecord> Rows(string table) =>
    ClientTables.Records(game.Tables(table), table == "stringinfo");
Dictionary<string, string> Texts(string table, bool english = false)
{
    var result = new Dictionary<string, string>();
    foreach (var (_, layer) in game.ReadLayers(english ? "0020" : "0032",
        $"gamedata/stringtable/binary__/{(english ? "eng" : "zho-cn")}/{table}.paloc"))
        foreach (var pair in ClientTables.Strings(layer)) result[pair.Key] = pair.Value;
    return result;
}
static string Label(uint key, uint member) => (((ulong)key << 32) | member).ToString();
static uint Value(ClientRecord row, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(row.Bytes.Span[(row.Prefix + offset)..]);
var names = JsonSerializer.Deserialize<Dictionary<uint, string>>(File.ReadAllBytes(Path.Combine(output, "knowledge.json")))!;
var namesEn = JsonSerializer.Deserialize<Dictionary<uint, string>>(File.ReadAllBytes(Path.Combine(output, "knowledge-en.json")))!;
using var embeddedSkills = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("skills.json")!;
using var skillData = JsonDocument.Parse(embeddedSkills);
var metadata = JsonSerializer.Deserialize<Dictionary<uint, Definition>>(
    skillData.RootElement.GetProperty("skills"), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
var knowledge = Rows("knowledgeinfo");
var expansion = game.Dlcs.Length == 0 ? new HashSet<uint>() :
    knowledge.Keys.Except(ClientTables.Records(game.Tables("knowledgeinfo").Take(1)).Keys).ToHashSet();
var groups = Rows("knowledgegroupinfo");
var texts = Texts("knowledge");
var playerNames = Texts("character");
var englishTexts = Texts("knowledge", true);
var playersEn = Texts("character", true);
var symbols = Rows("stringinfo").ToDictionary(x => x.Key, x => new ClientReader(x.Value.Bytes, x.Value.Prefix).Text());
var layouts = Rows("skilltreeinfo");
var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
var aliasesEn = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
foreach (var (key, row) in knowledge)
    if (names.TryGetValue(key, out var label)) { aliases[row.Name] = label; aliasesEn[row.Name] = namesEn[key]; }

// The game also has a character ID on the visual tree. Resolve the owner's Chinese name through that ID.
var definitions = metadata.Where(p => knowledge.ContainsKey(p.Key)).ToDictionary();
var keyBySkill = definitions.ToDictionary(p => p.Value.Skill, p => p.Key);
var ui = game.Archive("0012");
var icons = Icons();
var bindings = Bindings();
var characters = new List<object>();
var direct = new HashSet<uint>();
var skills = new SortedDictionary<uint, object>();
foreach (var (tree, player) in new (uint, uint)[] { (50, 1), (51, 6), (52, 4) })
{
    uint owner = tree - 50;
    var row = layouts[tree];
    var r = new ClientReader(row.Bytes, row.Prefix);
    Check(Value(row, 12) == player, $"Unexpected player for tree {tree}");
    r.Take(32);
    r.Reference(25, 402, tree);
    for (int i = r.Count(); i > 0; --i) { r.Take(12); r.SkipText(); }
    var nodes = new List<object>();
    var ids = new HashSet<uint>();
    var parents = new HashSet<uint>();
    float Coordinate() => BitConverter.UInt32BitsToSingle(r.U32());
    for (int i = r.Count(); i > 0; --i)
    {
        uint id = r.U32(), skill = r.U32();
        Check(ids.Add(id), "Duplicate visual node");
        r.Take(24);
        float x = Coordinate(), y = Coordinate();
        r.Take(4);
        r.Array(4);
        var guides = new List<object>();
        for (int g = r.Count(); g > 0; --g)
        {
            uint parent = r.U32();
            var points = new List<float[]>();
            for (int p = r.Count(); p > 0; --p) points.Add([Coordinate(), Coordinate()]);
            if ((tree, id, parent) == (50u, 1650u, 850u)) continue; // Deleted visual node.
            guides.Add(new { parent, points });
            parents.Add(parent);
        }
        r.Array(4);
        byte branch = r.U8();
        r.Array(4);
        var rgb = Enumerable.Range(0, 3).Select(_ => checked((byte)MathF.Round(Coordinate() * 255))).ToArray();
        string color = "#" + Convert.ToHexString(rgb).ToLowerInvariant();
        r.Take(8);
        uint key = keyBySkill.GetValueOrDefault(skill);
        if (key == 0)
        {
            // The visual anchor for Skill_BlackWolf (1026) has no matching knowledge record.
            // 40068 references 1024. Use its label/image only and never make it an editable skill.
            Check((tree, id, skill) == (50u, 1050u, 1026u) && knowledge[40068].Name == "Knowledge_BlackWolf" &&
                Value(knowledge[40068], 30) == 1024, "Unresolved visual anchor");
        }
        else
        {
            Check(definitions[key].Owner == owner || (branch == 20 && key is 40906 or 1001051),
                $"Owner mismatch at {key}");
            direct.Add(key);
        }
        uint visualKey = key == 0 ? 40068 : key;
        nodes.Add(new { id, key, skill, x, y, branch, color, guides, name = names[visualKey], en = namesEn[visualKey], icon = icons[visualKey] });
    }
    r.Take(4); r.Array(4); r.Take(16);
    Check(r.Remaining == 0 && parents.IsSubsetOf(ids), $"Unsupported visual tree {tree}");
    characters.Add(new { owner, tree, player, name = playerNames[Label(player, 48)], en = playersEn[Label(player, 48)], nodes });
}

// Check that all included skills are actually reachable through tree nodes or their level grants.
var reachable = new HashSet<uint>(direct);
var pending = new Queue<uint>(direct);
while (pending.TryDequeue(out uint current))
    foreach (var entry in definitions[current].Grants.SelectMany(level => level))
        if (reachable.Add(entry[0])) pending.Enqueue(entry[0]);
Check(reachable.SetEquals(definitions.Keys), "Inconsistent skill coverage");

int levelCount = 0;
var shared = new Dictionary<uint, HashSet<uint>>();
foreach (var (key, def) in definitions)
{
    var row = knowledge[key];
    var (r, groupId, max) = LevelList(row);
    Check(def.Key == key && def.Skill == Value(row, 30) && def.Default == row.Bytes.Span[row.Prefix + 4] &&
        def.Grants.Length == max, $"Skill metadata mismatch {key}");
    string group = texts[Label(groupId, 146)];
    var levels = new List<Level>();
    for (uint level = 1; level <= max; ++level)
    {
        Check(r.U32() == level && !r.Take(34).ContainsAnyExcept((byte)0), $"Unexpected level {key}/{level}");
        r.Take(4);
        Check(r.Count() == 0, "Unexpected level flags");
        var routes = new List<Route>();
        for (int i = r.Count(2); i > 0; --i)
        {
            var conditions = new List<uint>();
            for (int c = r.Count(); c > 0; --c)
            {
                conditions.Add(r.U32());
                Reference(r);
            }
            uint[][] items = Pairs(r, true), required = Pairs(r), unlocks = Pairs(r);
            r.Take(4);
            byte mode = r.U8(), flag = r.U8();
            Check(mode is 0 or 1 or 2 or 3 or 5 && flag <= 1 && r.U32() == 1 && r.Count() == 0,
                $"Unsupported learning method {key}/{level}");
            r.Take(4);
            routes.Add(new Route(mode, conditions, items, required, unlocks));
        }
        uint[][] grants = Pairs(r);
        Check(routes.Count > 0 && grants.Length == def.Grants[level - 1].Length &&
            grants.Zip(def.Grants[level - 1]).All(pair => pair.First.SequenceEqual(pair.Second)),
            $"Grant mismatch {key}/{level}");
        for (int i = r.Count(8); i > 0; --i) { Reference(r); Reference(r); Reference(r); r.Take(12); }
        string title = Reference(r), description = Reference(r);
        levels.Add(new Level(level, Clean(texts[title]), Clean(texts[description]),
            Clean(englishTexts.GetValueOrDefault(title, namesEn[key]), true),
            Clean(englishTexts.GetValueOrDefault(description, ""), true), grants, routes));
        levelCount++;
    }
    Check(r.U32() == 0, "Unexpected skill tail");
    uint[][] extra = Pairs(r);
    Check(r.Remaining == 12, "Unexpected skill tail length");
    // Ascend grants ten skills per character. Each one also references a
    // separate single-rank knowledge requirement common to all three trees.
    uint[] gates = expansion.Contains(key) ? levels.SelectMany(l => l.Routes)
        .SelectMany(route => route.Requires.Concat(route.Unlocks)).Concat(extra)
        .Where(pair => pair[1] == 1 && expansion.Contains(pair[0]) && !definitions.ContainsKey(pair[0]))
        .Select(pair => pair[0]).Distinct().ToArray() : [];
    foreach (uint gate in gates)
    {
        Check(names.ContainsKey(gate) && namesEn.ContainsKey(gate), $"Unnamed skill requirement {gate}");
        if (!shared.ContainsKey(gate)) shared.Add(gate, []);
        shared[gate].Add(def.Owner);
    }
    skills.Add(key, new
    {
        key, skill = def.Skill, owner = def.Owner, name = names[key], en = namesEn[key], group,
        groupEn = englishTexts.GetValueOrDefault(Label(groupId, 146), $"Group {groupId}"), groupId, max, @default = def.Default,
        observe = def.Observe, icon = icons[key], direct = direct.Contains(key), dlc = expansion.Contains(key), gates,
        levels = levels.Select(l => new
        {
            level = l.Number, title = l.Title, description = l.Description, titleEn = l.TitleEn, descriptionEn = l.DescriptionEn,
            grants = l.Grants, items = l.Routes[0].Items,
            requires = l.Routes[0].Requires.Concat(l.Routes[0].Unlocks).Concat(extra)
                .DistinctBy(p => (p[0], p[1])).ToArray(),
            routes = l.Routes.Select(route => new
            {
                mode = route.Mode, conditions = route.Conditions, items = route.Items,
                requires = route.Requires.Concat(extra).ToArray(), unlocks = route.Unlocks
            })
        })
    });
}
Check(shared.Values.All(owners => owners.SetEquals([0, 1, 2])), "Unexpected shared Ascend requirements.");
var options = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
string path = Path.Combine(output, "skill-tree.json");
File.WriteAllBytes(path + ".tmp", JsonSerializer.SerializeToUtf8Bytes(new { characters, skills, ascend = shared.Keys.Order() }, options));
File.Move(path + ".tmp", path, true);
Console.WriteLine($"{characters.Count} characters, {direct.Count} direct, {skills.Count} skills, {levelCount} levels.");

// KnowledgeInfo has variable-length arrays before the list of known group IDs.
// Validate that exactly one group list is followed by [level count, first level = 1].
(ClientReader Reader, uint Group, uint Count) LevelList(ClientRecord row)
{
    var data = row.Bytes.Span;
    var hits = new List<(ClientReader, uint, uint)>();
    for (int p = row.Prefix + 42; p + 16 <= data.Length; ++p)
    {
        uint n = BinaryPrimitives.ReadUInt32LittleEndian(data[p..]);
        if (n is 0 or > 20 || p + 12 + 4 * n > data.Length) continue;
        var r = new ClientReader(row.Bytes, p);
        uint[] ids = r.Array32();
        uint max = r.U32();
        if (max is 0 or > 255 || !ids.All(groups.ContainsKey) ||
            BinaryPrimitives.ReadUInt32LittleEndian(data[r.Position..]) != 1) continue;
        hits.Add((r, ids[0], max));
    }
    return hits.Single();
}
static uint[][] Pairs(ClientReader r, bool wide = false) =>
    Enumerable.Range(0, r.Count(256)).Select(_ => new[] { r.U32(), wide ? checked((uint)r.U64()) : r.U32() }).ToArray();
static string Reference(ClientReader r)
{
    byte category = r.U8();
    uint member = r.U32(), owner = r.U32();
    string id = r.Text();
    Check((category == 9 && id == Label(owner, member)) || (category, member, owner, id) == (0, 0u, 0u, ""),
        "Unexpected localized reference");
    return id;
}

Dictionary<string, string> Bindings()
{
    string raw = Encoding.UTF8.GetString(ui.Extract("ui/inputmap.xml"));
    var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    raw = Regex.Replace(raw, @"<!--.*?-->", "", RegexOptions.Singleline);
    foreach (Match block in Regex.Matches(raw, @"<Input Name=""Key_(\w+)""(?:[^>/]|/(?!>))*>(.*?)</>", RegexOptions.Singleline))
    {
        var match = Regex.Match(block.Groups[2].Value, @"<KeyboardMouse\b[^>]*\bKey=""([^""]+)""");
        if (!match.Success) continue;
        var labels = match.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(key => key switch
        {
            "mouseL" => "鼠标左键", "mouseR" => "鼠标右键", "mouseM" => "鼠标中键", "lshift" => "Shift",
            "ctrl" => "Ctrl", "space" => "空格", "alt" => "Alt", "tab" => "Tab", _ => key.ToUpperInvariant()
        });
        map.TryAdd(block.Groups[1].Value.Replace("_", ""), string.Join(" + ", labels));
    }
    return map;
}
string Clean(string text, bool english = false)
{
    text = Regex.Replace(text, @"\{Staticinfo:Knowledge:([^}]+)\}", m =>
        (english ? aliasesEn : aliases).GetValueOrDefault(m.Groups[1].Value.Split('#')[0], m.Groups[1].Value), RegexOptions.IgnoreCase);
    text = Regex.Replace(text, @"\{Key:Key_([^}]+)\}", m => "[" + bindings[m.Groups[1].Value.Replace("_", "")] + "]");
    if (english) text = text.Replace("鼠标左键", "LMB").Replace("鼠标右键", "RMB").Replace("鼠标中键", "MMB").Replace("空格", "Space");
    return Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase).Trim();
}

// Only the registered sprite rectangles are used. Resolve via KnowledgeInfo's icon symbol, not a filename guess.
Dictionary<uint, string> Icons()
{
    var iconKeys = definitions.Keys.Append(40068u).Order().GroupBy(id => symbols[Value(knowledge[id], 38)],
        StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
    var locations = new Dictionary<string, (string Atlas, int[] Rect)>(StringComparer.OrdinalIgnoreCase);
    foreach (string file in ui.Index.Entries.Keys.Where(s => s.StartsWith("ui/xml/texture/") && s.EndsWith(".xml")))
    {
        string xml = Encoding.UTF8.GetString(ui.Extract(file));
        foreach (Match match in Regex.Matches(xml, @"<Texture\s[^>]*?/>"))
        {
            if (!match.Value.Contains("cd_icon_", StringComparison.OrdinalIgnoreCase)) continue;
            var element = XElement.Parse(match.Value);
            string name = (string?)element.Attribute("Name") ?? "";
            if (!iconKeys.ContainsKey(name)) continue;
            string atlas = ((string)element.Attribute("Filename")!).ToLowerInvariant().Replace('\\', '/');
            int[] rect = ((string)element.Attribute("GetRect")!).Split(',').Select(int.Parse).ToArray();
            Check(rect.Length == 4 && locations.TryAdd(name, (atlas, rect)), $"Bad sprite {name}");
        }
    }
    string folder = Directory.CreateDirectory(Path.Combine(output, "skill-icons")).FullName;
    var paths = new Dictionary<uint, string>();
    foreach (var atlas in locations.GroupBy(x => x.Value.Atlas))
    {
        using var image = new MagickImage(ui.Extract(atlas.Key));
        foreach (var (symbol, entry) in atlas)
        {
            int[] a = entry.Rect;
            Check(a[0] >= 0 && a[1] >= 0 && a[2] > 0 && a[3] > 0 &&
                a[0] + a[2] <= image.Width && a[1] + a[3] <= image.Height, $"Sprite outside atlas {symbol}");
            using var sprite = image.Clone();
            sprite.Crop(new MagickGeometry(a[0], a[1], (uint)a[2], (uint)a[3]));
            sprite.ResetPage();
            if (sprite.Width > 144 || sprite.Height > 144) sprite.Thumbnail(144, 144);
            sprite.Quality = 92;
            string filename = $"{iconKeys[symbol][0]}.webp";
            string target = Path.Combine(folder, filename);
            File.WriteAllBytes(target + ".tmp", sprite.ToByteArray(MagickFormat.WebP));
            File.Move(target + ".tmp", target, true);
            foreach (uint key in iconKeys[symbol]) paths.Add(key, $"catalog/skill-icons/{filename}");
        }
    }
    foreach (var (symbol, keys) in iconKeys.Where(x => !locations.ContainsKey(x.Key)))
    {
        Check(keys.SequenceEqual([40906u]), $"Missing sprite {symbol}");
        paths[40906] = ""; // Hidden meditation entry has no registered atlas rectangle.
    }
    Console.WriteLine($"{locations.Count} local skill icons.");
    return paths;
}

record Definition(uint Key, uint Skill, uint Owner, uint Default, uint[][][] Grants, uint Observe);
record Route(byte Mode, List<uint> Conditions, uint[][] Items, uint[][] Requires, uint[][] Unlocks);
record Level(uint Number, string Title, string Description, string TitleEn, string DescriptionEn, uint[][] Grants, List<Route> Routes);

