using System.Reflection;
using System.Text.Json;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;
using static System.Buffers.Binary.BinaryPrimitives;

if (args.Length != 2)
{
    Console.Error.WriteLine("Nodes <game directory> <output directory>");
    return 2;
}

var game = new GameFiles(args[0]);
string output = Path.GetFullPath(args[1]);
string gameDir = Path.TrimEndingDirectorySeparator(game.Game);
if (output.Equals(gameDir, StringComparison.OrdinalIgnoreCase) ||
    output.StartsWith(gameDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("请指定游戏安装目录以外的输出目录。");

// Only use the base game. The bitmap and the map action catalog cover the Pywel map.
Dictionary<uint, ClientRecord> BaseTable(string name) => ClientTables.Records(game.Tables(name).Take(1));
using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("map_actions.json")!;
using var actions = JsonDocument.Parse(stream);
HashSet<uint> Allowed(string group) => actions.RootElement.EnumerateArray()
    .Single(a => a.GetProperty("group").GetString() == "places" && a.GetProperty("names").GetProperty("en").GetString() == group)
    .GetProperty("keys").EnumerateArray().Select(v => v.GetUInt32()).ToHashSet();

var knowledge = BaseTable("knowledgeinfo");
var factions = BaseTable("factionnode");
var allowedNodes = Allowed("Nodes");
var nodes = new Dictionary<uint, decimal[]>();
foreach (var (key, entry) in knowledge)
{
    if (!allowedNodes.Contains(key)) continue;
    uint faction = ReadUInt32LittleEndian(entry.Bytes.Span[(entry.Prefix + 22)..]);
    if (!factions.TryGetValue(faction, out var node)) continue;
    var xyz = node.Bytes.Span.Slice(node.Prefix + 43, 12);
    float x = ReadSingleLittleEndian(xyz), y = ReadSingleLittleEndian(xyz[4..]), z = ReadSingleLittleEndian(xyz[8..]);
    if (OnMap(x, z) && y is >= 200 and < 4000)
        nodes.Add(key, [Coordinate(x, 3), Coordinate(y, 3), Coordinate(z, 3)]);
}

var bitmap = BaseTable("bitmapposition").Values.Single(v => v.Name == "Bitmap_Region_Nature");
var centers = RegionCenters(bitmap);
var records = NatureRegions(game);
var codeCounts = records.CountBy(r => r.Code).ToDictionary();
var allowedRegions = Allowed("Regions");
var terrain = new Terrain(game.Archive("0015"));
var regions = new Dictionary<uint, decimal[]>();
foreach (var (code, key) in records)
{
    if (!allowedRegions.Contains(key) || !knowledge.ContainsKey(key) || nodes.ContainsKey(key)) continue;
    if (code == 0 || codeCounts[code] != 1 || !centers.TryGetValue(code, out var center)) continue;
    var (x, z) = center;
    regions.Add(key, [x, Coordinate(terrain.Height(x, z), 2), z]);
}

if (nodes.Count == 0 || regions.Count == 0)
    throw new InvalidDataException("未找到地图坐标，请检查本体游戏版本。");
Directory.CreateDirectory(output);
Write("nodes.json", nodes);
Write("regions.json", regions);
Console.WriteLine($"已生成 {nodes.Count} 个据点和 {regions.Count} 个区域的地图坐标。");
return 0;

static bool OnMap(float x, float z) => x is >= -13550 and < -1550 && z is > -7700 and <= 4300;

// Keep at least one decimal place for game floats in the original JSON format.
static decimal Coordinate(float value, int digits) => (decimal)Math.Round((double)value, digits) + 0.0m;

// RegionInfo uses 16-bit keys instead of the 32-bit keys used by ClientTables.Records.
static List<(ushort Code, uint Key)> NatureRegions(GameFiles game)
{
    var (_, header, body) = game.Tables("regioninfo").First();
    var index = new ClientReader(header);
    var records = new List<(ushort, uint)>();
    int count = index.U16(), next = 0;
    for (int i = 0; i < count; i++)
    {
        ushort id = index.U16();
        index.SkipText();
        int offset = index.Count(body.Length), length = index.Count(body.Length);
        if (offset != next || length < 12 || length > body.Length - offset)
            throw new InvalidDataException("Invalid RegionInfo index.");
        next += length;
        var row = body.AsSpan(offset, length);
        if (ReadUInt16LittleEndian(row) != id || row[6] != 0) throw new InvalidDataException("Invalid RegionInfo record.");
        var data = row[7..];
        if (data[4] == 8) records.Add((ReadUInt16LittleEndian(data[12..]), ReadUInt32LittleEndian(data[14..])));
    }
    if (next != body.Length || index.Remaining != 0) throw new InvalidDataException("Unexpected RegionInfo layout.");
    return records;
}

static Dictionary<ushort, (int X, int Z)> RegionCenters(ClientRecord bitmap)
{
    // The first layer stores one byte per pixel as (code, repeat count) runs.
    const int side = 3488;
    var reader = new ClientReader(bitmap.Bytes, bitmap.Prefix + 21);
    reader.Array(4);
    var pixels = new byte[side * side];
    int runs = reader.Count(pixels.Length), offset = 0;
    for (int i = 0; i < runs; i++)
    {
        byte code = reader.U8(), length = reader.U8();
        if (length > pixels.Length - offset) throw new InvalidDataException(bitmap.Name);
        pixels.AsSpan(offset, length).Fill(code);
        offset += length;
    }
    if (offset != pixels.Length) throw new InvalidDataException(bitmap.Name);

    // Crop to the playable area. Choose the in-region pixel nearest the centroid.
    // Two passes avoid retaining a list of all 1.44 million pixel positions.
    var stats = new (int Area, int Count, long SumX, long SumZ)[256];
    var best = new Dictionary<ushort, (int, int)>();
    double[] distances = Enumerable.Repeat(double.PositiveInfinity, 256).ToArray();
    for (int pass = 0; pass < 2; pass++)
    for (int j = 0; j <= 1200; j++)
    for (int i = 0; i <= 1200; i++)
    {
        byte code = pixels[(1211 + j) * side + 1003 + i];
        if (code == 0) continue;
        int x = i * 10 - 13549, z = 4301 - j * 10;
        ref var s = ref stats[code];
        if (pass == 0)
        {
            s.Area++;
            if (!OnMap(x, z)) continue;
            s.Count++;
            s.SumX += x;
            s.SumZ += z;
            continue;
        }
        if (s.Area < 10 || !OnMap(x, z)) continue;
        double dx = x - (double)s.SumX / s.Count, dz = z - (double)s.SumZ / s.Count;
        double distance = dx * dx + dz * dz;
        if (distance >= distances[code]) continue;
        distances[code] = distance;
        best[code] = (x, z);
    }
    return best;
}

void Write(string name, Dictionary<uint, decimal[]> entries)
{
    string path = Path.Combine(output, name);
    string temp = path + $".{Guid.NewGuid():N}.tmp";
    try
    {
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(entries));
        File.Move(temp, path, true);
    }
    finally
    {
        File.Delete(temp);
    }
}
