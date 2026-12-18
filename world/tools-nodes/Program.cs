using System.Reflection;
using Pywel;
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

var extent = new MapExtent(game.Dlcs.Length > 0);
Dictionary<uint, ClientRecord> Table(string name) => ClientTables.Records(game.Tables(name));
using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("map_actions.json")!;
using var actions = JsonDocument.Parse(stream);
HashSet<uint> Allowed(string group) => actions.RootElement.EnumerateArray()
    .Single(a => a.GetProperty("group").GetString() == "places" && a.GetProperty("names").GetProperty("en").GetString() == group)
    .GetProperty("keys").EnumerateArray().Select(v => v.GetUInt32()).ToHashSet();

var knowledge = Table("knowledgeinfo");
var factions = Table("factionnode");
var allowedNodes = Allowed("Nodes");
var nodes = new Dictionary<uint, decimal[]>();
foreach (var (key, entry) in knowledge)
{
    if (!allowedNodes.Contains(key)) continue;
    uint faction = ReadUInt32LittleEndian(entry.Bytes.Span[(entry.Prefix + 22)..]);
    if (!factions.TryGetValue(faction, out var node)) continue;
    var xyz = node.Bytes.Span.Slice(node.Prefix + 43, 12);
    float x = ReadSingleLittleEndian(xyz), y = ReadSingleLittleEndian(xyz[4..]), z = ReadSingleLittleEndian(xyz[8..]);
    // Include the ocean floor, caves and submerged ruins in the DLC map.
    if ((x != 0 || y != 0 || z != 0) && extent.Contains(x, z) && y >= (extent.Dlc ? -500 : 200) && y < 4000)
        nodes.Add(key, [Coordinate(x, 3), Coordinate(y, 3), Coordinate(z, 3)]);
}

var bitmaps = Table("bitmapposition");
var records = ClientTables.Records16(game.Tables("regioninfo")).Values.Select(row =>
{
    var data = row.Reader.Take(18);
    return (Type: data[4], Code: ReadUInt16LittleEndian(data[12..]), Key: ReadUInt32LittleEndian(data[14..]));
}).ToArray();
var allowedRegions = Allowed("Regions");
var terrain = new Terrain(game);
var regions = new Dictionary<uint, decimal[]>();
AddRegions("Bitmap_Region_Nature", 8);
if (extent.Dlc) AddRegions("Bitmap_Region", 7);

void AddRegions(string name, int type)
{
    var bitmap = bitmaps.Values.Single(v => v.Name == name);
    var centers = RegionCenters(bitmap, type == 7);
    var rows = records.Where(r => r.Type == type).ToArray();
    var codeCounts = rows.CountBy(r => r.Code).ToDictionary();
    foreach (var (_, code, key) in rows)
    {
        if (!allowedRegions.Contains(key) || !knowledge.ContainsKey(key) || nodes.ContainsKey(key) || regions.ContainsKey(key)) continue;
        if (code == 0 || codeCounts[code] != 1 || !centers.TryGetValue(code, out var center)) continue;
        var (x, z) = center;
        regions.Add(key, [x, Coordinate(terrain.Height(x, z), 2), z]);
    }
}

if (nodes.Count == 0 || regions.Count == 0)
    throw new InvalidDataException("未找到地图坐标，请检查游戏版本。");
Directory.CreateDirectory(output);
Write("nodes.json", nodes);
Write("regions.json", regions);
Console.WriteLine($"已生成 {nodes.Count} 个据点和 {regions.Count} 个区域的地图坐标。");
return 0;


// Keep at least one decimal place for game floats in the original JSON format.
static decimal Coordinate(float value, int digits) => (decimal)Math.Round((double)value, digits) + 0.0m;

Dictionary<ushort, (int X, int Z)> RegionCenters(ClientRecord bitmap, bool wide)
{
    // Natural regions use a single byte. Ocean regions use the general region
    // bitmap with a second independently compressed byte plane for the high bits.
    const int side = 3488;
    var reader = new ClientReader(bitmap.Bytes, bitmap.Prefix + 21);
    byte[] Plane()
    {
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
        return pixels;
    }
    var low = Plane();
    var high = wide ? Plane() : null;
    // Choose an in-region pixel nearest the centroid. Two passes avoid storing
    // a list of all 4.7 million pixel positions.
    var stats = new (int Count, long SumX, long SumZ)[wide ? 65536 : 256];
    var best = new Dictionary<ushort, (int, int)>();
    double[] distances = Enumerable.Repeat(double.PositiveInfinity, stats.Length).ToArray();
    for (int pass = 0; pass < 2; pass++)
    for (int j = 0; j < extent.MaskSide; j++)
    for (int i = 0; i < extent.MaskSide; i++)
    {
        int at = (extent.MaskTop + j) * side + extent.MaskLeft + i;
        ushort code = (ushort)(low[at] | ((high?[at] ?? 0) << 8));
        if (code == 0) continue;
        int x = extent.West + 1 + i * 10, z = extent.North - 9 - j * 10;
        ref var s = ref stats[code];
        if (pass == 0)
        {
            s.Count++;
            s.SumX += x;
            s.SumZ += z;
            continue;
        }
        if (s.Count < 10) continue;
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
