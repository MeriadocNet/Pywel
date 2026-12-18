using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using CDSE.Core.Archives;
using K4os.Compression.LZ4;
using Pywel;

// Rebuild the offline terrain lookup and map from an installed game. No save data is used.
if (args.Length != 2)
{
    Console.Error.WriteLine("GroundTiles <game directory> <output directory>");
    return 2;
}
var game = new GameFiles(args[0]);
var output = Path.GetFullPath(args[1]);
var gameDir = Path.TrimEndingDirectorySeparator(game.Game);
if (output.Equals(gameDir, StringComparison.OrdinalIgnoreCase) ||
    output.StartsWith(gameDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("请指定游戏安装目录以外的输出目录。");
Directory.CreateDirectory(output);
var world = game.Archive("0012");
var terrain = game.Layers("0015").Reverse().ToArray();
// Some DLC sectors override only the height samples, keeping base metadata.
GameArchive Layer(string path) => terrain.First(a => a.Index.Entries.ContainsKey(path));
var extent = new MapExtent(game.Dlcs.Length != 0);
const int tile = 256;
int across = extent.GroundTiles, used = extent.GroundSamples;
const short missing = short.MinValue;
const string root = "leveldata/rootlevel/terrain";

// These DDS files have a separate packed length for each mip. Only decode mip 0.
static byte[] Texture(GameArchive group, string path, int bytes)
{
    var e = group.Index.Entries[path];
    if (e.Crypto != 0 || e.Compression is not (0 or 1) || e.CompressedSize is < 128 or > 1_000_000)
        throw new InvalidDataException(path);
    using var stream = File.OpenRead(Path.Combine(group.Root, $"{e.ChunkId}.paz"));
    stream.Position = e.Offset;
    Span<byte> header = stackalloc byte[128];
    stream.ReadExactly(header);
    int side = BinaryPrimitives.ReadInt32LittleEndian(header[12..]);
    if (!header[..4].SequenceEqual("DDS "u8) || side != BinaryPrimitives.ReadInt32LittleEndian(header[16..]) ||
        BinaryPrimitives.ReadInt32LittleEndian(header[88..]) != 8 * bytes)
        throw new InvalidDataException(path);
    var samples = new byte[512 * 512 * bytes];
    if (side == 8 && bytes == 1 && e.Compression == 0 && e.CompressedSize >= 192)
    {
        Span<byte> tiny = stackalloc byte[64];
        stream.ReadExactly(tiny);
        if (tiny.ContainsAnyExcept(tiny[0])) throw new InvalidDataException(path);
        samples.AsSpan().Fill(tiny[0]);
        return samples;
    }
    int packed = BinaryPrimitives.ReadInt32LittleEndian(header[32..]);
    if (side != 512 || packed < 1 || packed > e.CompressedSize - 128)
        throw new InvalidDataException(path);
    if (packed == samples.Length) stream.ReadExactly(samples);
    else
    {
        var data = new byte[packed];
        stream.ReadExactly(data);
        if (LZ4Codec.Decode(data, samples) != samples.Length) throw new InvalidDataException(path);
    }
    return samples;
}

var map = new WorldMap(extent, (layer, x, y) =>
    Texture(world, $"ui/texture/image/worldmap/cd_worldmap_{layer}_{x}_{y}.dds", 1));

// Height sectors are north-up. Their first samples are at (left+1, top-1).
var elevation = new float[map.Stride * map.Stride];
var heights = new short[used * used];
Array.Fill(heights, missing);
for (int sx = map.LeftSector; sx < map.LeftSector + map.Sectors; sx++)
for (int sz = 5 - map.Sectors; sz <= 4; sz++)
{
    string name = $"{root}/heighttable/sector_{sx}_{sz}.xml";
    var metadata = XElement.Load(new MemoryStream(Layer(name).Extract(name)));
    string Attr(string key) => metadata.Attribute(key)?.Value ?? metadata.Element(key)?.Value
        ?? (key == "_sectorIndex" && sx == 0 && sz == 0 ? "0 0" : null)
        ?? throw new InvalidDataException(name);
    if (Attr("_sectorIndex").Replace(',', ' ') != $"{sx} {sz}") throw new InvalidDataException(name);
    float offset = float.Parse(Attr("_heightOffset"), CultureInfo.InvariantCulture);
    double span = double.Parse(Attr("_heightRange"), CultureInfo.InvariantCulture);
    if (!float.IsFinite(offset) || !float.IsFinite((float)span) || span <= 0) throw new InvalidDataException(name);
    // Keep the original rounding of each lookup format.
    float mapScale = (float)(span / 65535.0), groundScale = (float)span / 65535f;
    string path = $"{root}/height16f/terrain_{sx}_{sz}_height_h.dds";
    var bytes = Texture(Layer(path), path, 2);
    for (int row = 0; row < 512; row++)
    {
        int z = (sz + 1) * 1024 - 1 - row * 2;
        int j = (extent.North + 1 - z) / 2;
        int start = ((4 - sz) * 512 + row) * map.Stride + (sx - map.LeftSector) * 512;
        for (int col = 0; col < 512; col++)
        {
            int x = sx * 1024 + 1 + col * 2;
            int i = (x - extent.West + 1) / 2;
            ushort value = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((row * 512 + col) * 2));
            elevation[start + col] = offset + value * mapScale;
            if ((uint)i >= used || (uint)j >= used) continue;
            float y = offset + value * groundScale;
            if (y >= 350 && map.IsLand(x, z))
                heights[j * used + i] = checked((short)MathF.Round(y * extent.HeightScale));
        }
    }
}

var target = Path.Combine(output, "ground.bin");
var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
try
{
    using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
    {
        file.Write(extent.Dlc ? "PYWELHT2"u8 : "PYWELHT1"u8);
        var offsets = new byte[(across * across + 1) * 4];
        file.Write(offsets);
        var payload = new byte[tile * tile * 2];
        for (int id = 0; id < across * across; id++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(offsets.AsSpan(id * 4), checked((uint)file.Position));
            int top = id / across * tile, left = id % across * tile;
            for (int j = 0; j < tile; j++)
            for (int i = 0; i < tile; i++)
            {
                short value = top + j < used && left + i < used ? heights[(top + j) * used + left + i] : missing;
                BinaryPrimitives.WriteInt16LittleEndian(payload.AsSpan((j * tile + i) * 2), value);
            }
            using var block = new ZLibStream(file, CompressionLevel.Optimal, true);
            block.Write(payload);
        }
        BinaryPrimitives.WriteUInt32LittleEndian(offsets.AsSpan(^4), checked((uint)file.Position));
        file.Position = 8;
        file.Write(offsets);
        file.Flush(true);
    }
    File.Move(temp, target, true);
}
finally { if (File.Exists(temp)) File.Delete(temp); }
Console.WriteLine($"写入 {target}，包含 {heights.Count(x => x != missing):N0} 个有效采样点。");
map.Export(output, elevation);
return 0;
