using System.Buffers.Binary;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;
using ImageMagick;

bool onlyKnowledge = args.Length == 3 && args[2] == "--knowledge-only";
bool onlyLayouts = args.Length == 3 && args[2] == "--layouts-only";
bool onlyEquipment = args.Length == 3 && args[2] == "--equipment-only";
if ((args.Length != 2 && !onlyKnowledge && !onlyEquipment && !onlyLayouts) || !File.Exists(Path.Combine(args[0], "0008", "0.pamt")))
{
    Console.Error.WriteLine("Catalog <game directory> <output directory> [--knowledge-only | --equipment-only | --layouts-only]");
    return 2;
}
var game = new GameFiles(args[0]);
var output = Path.GetFullPath(args[1]);
if (output.Equals(game.Game, StringComparison.OrdinalIgnoreCase) ||
    output.StartsWith(Path.TrimEndingDirectorySeparator(game.Game) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("Please choose an output outside the game folder.");
Directory.CreateDirectory(output);
var json = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
void Save<K,T>(string name, Dictionary<K, T> data) where K : notnull
{
    string path = Path.Combine(output, name + ".json");
    var bytes = JsonSerializer.SerializeToUtf8Bytes(data.OrderBy(p => p.Key).ToDictionary(), json);
    File.WriteAllBytes(path + ".tmp", bytes);
    File.Move(path + ".tmp", path, true);
    Console.WriteLine($"{name}: {data.Count}");
}
Dictionary<uint, ClientRecord> Records(string name) =>
    ClientTables.Records(game.Tables(name), name == "stringinfo");
// Keep restrictions separate from item visibility. Use the installed tables for both modes.
Dictionary<uint,string> ItemStrings() => Records("stringinfo").ToDictionary(p => p.Key,
    p => new ClientReader(p.Value.Bytes, p.Value.Prefix).Text().ToLowerInvariant());
void SaveLayouts(Dictionary<uint, ClientRecord> records, Dictionary<uint,string> names)
{
    var characters = Records("characterinfo");
    Save("equipment-slots", PlayerSlots.Build(Records("equipslotinfo"), characters, records, names));
    Save("cargo", CargoCatalog.Build(game, characters, records));
    Save("warehouses", WarehouseCatalog.Build(game, records));
    var skills = Records("skill");
    Save("animal-skills", AnimalSkillCatalog.Build(characters, skills, Records("knowledgeinfo"), records));
    Save("mercenary-levels", MercenaryCatalog.Build(characters, skills));
    Save("item-layouts", records.ToDictionary(p => p.Key, p =>
    {
        var fields = ClientTables.Item(p.Key, p.Value);
        return new {
            bag = ClientTables.PickupBag(p.Value), stack = fields.MaxStack,
            charges = ClientTables.ItemU32(p.Value, ClientTables.ItemCharges),
            cooldown = ClientTables.OwnCooldown(p.Value, fields.End)
        };
    }));
}
if (onlyLayouts)
{
    SaveLayouts(Records("iteminfo"), ItemStrings());
    return 0;
}
if (onlyEquipment)
{
    var gearItems = Records("iteminfo");
    var previews = new Equipment(gearItems, Records("statusinfo"), Records("buffinfo"));
    foreach (var (key, row) in gearItems)
        previews.Read(key, row, ClientTables.Item(key, row).End);
    Save("equipment", previews.Data);
    return 0;
}
Dictionary<string, string> Texts(string name, bool english = false)
{
    string group = english ? "0020" : "0032", language = english ? "eng" : "zho-cn";
    var result = new Dictionary<string, string>();
    foreach (var (_, layer) in game.ReadLayers(group, $"gamedata/stringtable/binary__/{language}/{name}.paloc"))
        foreach (var (id, text) in ClientTables.Strings(layer))
            result[id] = text;
    return result;
}
// A localized reference contains the member type and a decimal identifier.
// Verify both, to avoid interpreting unrelated byte sequences as strings.
static string Label(ClientRecord row, byte table, uint member, Dictionary<string, string> texts)
{
    var b = row.Bytes.Span;
    for (int i = row.Prefix; i <= b.Length - 13; i++)
    {
        if (b[i] != table || BinaryPrimitives.ReadUInt32LittleEndian(b[(i + 1)..]) != member)
            continue;
        uint owner = BinaryPrimitives.ReadUInt32LittleEndian(b[(i + 5)..]);
        int length = BinaryPrimitives.ReadInt32LittleEndian(b[(i + 9)..]);
        if (length is <= 0 or > 20 || length > b.Length - i - 13) continue;
        string id = Encoding.ASCII.GetString(b.Slice(i + 13, length));
        if (id == (((ulong)owner << 32) | member).ToString() && texts.ContainsKey(id))
            return id;
    }
    return "";
}
static string Clean(string text)
{
    text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
    text = Regex.Replace(text, @"\{[^{}]*#([^{}]*)\}", "$1");
    return Regex.Replace(text, @"<[^>]+>", "").Trim();
}
static string Lookup(Dictionary<string, string> texts, string key, string fallback = "") =>
    texts.TryGetValue(key, out var name) && !string.IsNullOrWhiteSpace(name) ? Clean(name) : fallback;

var knowledgeText = Texts("knowledge");
var knowledgeTextEn = Texts("knowledge", true);
var knowledgeRecords = Records("knowledgeinfo");
var knowledge = new Dictionary<uint, string>();
var knowledgeEn = new Dictionary<uint, string>();
foreach (var (key, row) in knowledgeRecords)
{
    string label = Label(row, 9, 0x490, knowledgeText);
    if (label == "") label = Label(row, 9, 0x49d, knowledgeText);
    if (label.Length > 0)
    {
        knowledge[key] = Lookup(knowledgeText, label);
        knowledgeEn[key] = Lookup(knowledgeTextEn, label, row.Name);
    }
}
Save("knowledge", knowledge);
Save("knowledge-en", knowledgeEn);
KnowledgeGroups.Export(game, knowledgeText, knowledgeTextEn, knowledge, output, json);
if (onlyKnowledge) return 0;
Save("characters", NpcCatalog.Read(game, Texts("character"), Texts("character", true), Clean));

var factionNodes = Records("factionnode");
Save("royal", RoyalCatalog.Read(game));
Save("strongholds", StrongholdCatalog.Build(game));
Save("research", ResearchCatalog.Read(factionNodes, knowledge, Texts("faction"), Texts("faction", true), Clean));
Save("kuku", KukuCatalog.Read(game));
Save("dlc-manuals", KukuCatalog.Manuals(game));

// Match only unique, literal field names and island identifiers. Housing
// and HyperSpace entries use different identifiers and stay unlinked.
var byCode = knowledgeRecords.GroupBy(p => p.Value.Name)
    .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First().Key);
var nexus = new Dictionary<string, uint>();
using var actions = JsonDocument.Parse(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("map_actions.json")!);
var pointGroups = actions.RootElement.EnumerateArray().SelectMany((g, i) =>
    g.GetProperty("scenes").EnumerateArray().Select(id => (id: id.GetString()!, i))).ToDictionary(p=>p.id,p=>p.i);
var points = new Dictionary<string, object>();
foreach (var (_, layer) in game.Misc("levelgimmicksceneobjectinfo_misc"))
{
    var r = new ClientReader(layer);
    for (int g = r.Count(); g > 0; g--)
    {
        uint type = r.U32();
        for (int count = r.Count(); count > 0; count--)
        {
            r.Array(20);
            r.SkipText();
            string name = r.Text();
            r.SkipText();
            string id = $"{type}:{Convert.ToHexStringLower(r.Take(16))}";
            r.Take(16);
            var pos = r.Take(92);
            if (pointGroups.TryGetValue(id,out int group))
                points[id]=new object[]{ group, BitConverter.ToSingle(pos), BitConverter.ToSingle(pos[4..]), BitConverter.ToSingle(pos[8..]), name };
            if (r.U32() != type) throw new InvalidDataException("Invalid scene type.");
            r.Take(29);
            for (int p = r.Count(); p > 0; p--) r.SkipText();
            string? code = null;
            if ((type is 1000001 or 1000254) && name.StartsWith("AbyssRuins_", StringComparison.Ordinal))
                code = "Knowledge_" + name;
            else if (type is 1000008 or 1000114)
            {
                var island = Regex.Match(name, @"^(AbyssIsland(?:Core)?_[0-9]{4})_Phase00_00(?:_sub_1_0)?$");
                if (island.Success) code = "Knowledge_AbyssRuins_" + island.Groups[1].Value;
            }
            if (code != null && byCode.TryGetValue(code, out uint key)) nexus[id] = key;
        }
    }
    if (r.Remaining != 0) throw new InvalidDataException("Unexpected scene data.");
}
if (nexus.Values.Distinct().Count() != nexus.Count)
    throw new InvalidDataException("Ambiguous Nexus identifiers.");
Save("nexus", nexus);
Save("points", points);

var questText = Texts("quest");
var questEn = Texts("quest", true);
var groups = new Dictionary<uint, (int Type, string Name, string English)>();
foreach (var (key, (_, r)) in ClientTables.Records16(game.Tables("questgroupinfo")))
{
    r.Take(5);
    byte type = r.U8();
    r.Take(18);
    r.Take(9);
    string label = r.Text();
    groups[key] = (type, Lookup(questText, label, Lookup(questEn, label)), Lookup(questEn, label));
}
var quests = new Dictionary<uint, object>();
foreach (var (key, row) in Records("questinfo"))
{
    var body = row.Bytes.Span[row.Prefix..];
    var group = groups.GetValueOrDefault(BinaryPrimitives.ReadUInt16LittleEndian(body[14..]));
    string id = Label(row, 16, 0x100, questText);
    string en = Lookup(questEn, id, row.Name);
    quests.Add(key, new {
        name = Lookup(questText, id, en), en, code = row.Name,
        kind = group.Type == 3 ? "challenge" : body[5] switch { 13 => "main", 12 => "regional", _ => "other" },
        chapter = group.Name ?? "", chapterEn = group.English ?? ""
    });
}
Save("quests", quests);
var stages = Records("stageinfo").ToDictionary(p => p.Key, p =>
    Lookup(questText, Label(p.Value, 16, 0x101, questText), p.Value.Name));
Save("stages", stages);
Save("stages-en", Records("stageinfo").ToDictionary(p => p.Key, p =>
    Lookup(questEn, Label(p.Value, 16, 0x101, questEn), p.Value.Name)));
var missions = new Dictionary<uint, object>();
foreach (var (key, row) in Records("missioninfo"))
{
    var r = new ClientReader(row.Bytes, row.Prefix + 32);
    uint quest = r.U32();
    r.Take(8);
    uint[] children = r.Array32();
    var steps = new List<uint>();
    for (int j = r.Count(); j > 0; j--)
    {
        uint stage = r.U32();
        r.Take(21);
        if (stages.ContainsKey(stage)) steps.Add(stage);
    }
    string id = Label(row, 16, 0x101, questText);
    string en = Lookup(questEn, id, row.Name);
    missions.Add(key, new { name = Lookup(questText, id, en), en, code = row.Name, quest, children, stages = steps });
}
Save("missions", missions);

var groupText = Texts("itemgroup");
var groupTextEn = Texts("itemgroup", true);
var categories = new Dictionary<uint, string>();
var categoriesEn = new Dictionary<uint, string>();
foreach (var (key, (name, r)) in ClientTables.Records16(game.Tables("itemgroupinfo")))
{
    if (!name.StartsWith("ItemGroup_SubCategory_", StringComparison.Ordinal) && name != "ItemGroup_Collection") continue;
    r.Take(11);
    string label = r.Reference(8, 0x80, key);
    string category = Lookup(groupText, label, "其他");
    string categoryEn = Lookup(groupTextEn, label, "Other");
    r.Array(2);
    foreach (var item in r.Array32()) { categories[item] = category; categoriesEn[item] = categoryEn; }
}
var items = Records("iteminfo");
var equipment = new Equipment(items, Records("statusinfo"), Records("buffinfo"));
var itemText = Texts("item");
var itemEn = Texts("item", true);
var strings = ItemStrings();
var paths = new Dictionary<string, GameArchive>(StringComparer.OrdinalIgnoreCase);
foreach (var archive in game.Layers("0012"))
    foreach (string path in archive.Index.Entries.Keys.Where(p => p.EndsWith(".dds"))) paths[path] = archive;
var byName = paths.Keys.GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
    .Where(g => g.Count() == 1).ToDictionary(g => g.Key!, g => g.First(), StringComparer.OrdinalIgnoreCase);
var iconTasks = new Dictionary<string, uint>();
var catalog = new Dictionary<uint, object>();
foreach (var (key, row) in items.OrderBy(pair => pair.Key))
{
    var fields = ClientTables.Item(key, row);
    string en = Lookup(itemEn, fields.NameRef, row.Name);
    string icon = "";
    foreach (uint symbol in fields.Icons)
    {
        if (!strings.TryGetValue(symbol, out var stem)) continue;
        string file = stem.Replace('\\', '/') + ".dds";
        string path = "ui/texture/icon/" + file;
        if (!paths.ContainsKey(path) && !byName.TryGetValue(Path.GetFileName(file), out path!)) continue;
        iconTasks.TryAdd(path, key);
        icon = $"catalog/icons/{iconTasks[path]}.webp";
        break;
    }
    int? maxEnchant = equipment.Read(key, row, fields.End);
    catalog.Add(key, new {
        name = Lookup(itemText, fields.NameRef, en), en, code = row.Name,
        category = categories.GetValueOrDefault(key, "其他"), maxStack = fields.MaxStack, icon, maxEnchant,
        categoryEn = categoriesEn.GetValueOrDefault(key,"Other"), descriptionEn = Lookup(itemEn, fields.Description),
        sockets = ClientTables.SocketLimit(row, fields.End, items), description = Lookup(itemText, fields.Description)
    });
}
Console.WriteLine($"Icons: {iconTasks.Count}");
string icons = Directory.CreateDirectory(Path.Combine(output, "icons")).FullName;
Parallel.ForEach(iconTasks, new ParallelOptions { MaxDegreeOfParallelism = 4 }, pair =>
{
    using var image = new MagickImage(paths[pair.Key].Extract(pair.Key));
    if (image.Width > 96 || image.Height > 96) image.Thumbnail(96, 96);
    image.Quality = 86;
    string target = Path.Combine(icons, pair.Value + ".webp");
    var content = image.ToByteArray(MagickFormat.WebP);
    File.WriteAllBytes(target + ".tmp", content);
    File.Move(target + ".tmp", target, true);
});
Save("items", catalog);
SaveLayouts(items, strings);
Save("equipment", equipment.Data);
return 0;
