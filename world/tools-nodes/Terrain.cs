using System.Globalization;
using System.Xml.Linq;
using CDSE.Core.Archives;
using K4os.Compression.LZ4;
using static System.Buffers.Binary.BinaryPrimitives;

// Region labels need original elevation samples, including those under water.
// The editor's smaller ground.bin rounds heights and excludes water.
internal sealed class Terrain(GameFiles game)
{
    private const string Root = "leveldata/rootlevel/terrain";
    private readonly Dictionary<(int X, int Z), (float Offset, float Scale, byte[] Data)> tiles = new();

    private readonly GameArchive[] layers = game.Layers("0015").Reverse().ToArray();
    private GameArchive Layer(string path) => layers.First(a => a.Index.Entries.ContainsKey(path));

    public float Height(int x, int z)
    {
        int col = (15360 + x) / 2, row = (5120 - z) / 2;
        int sx = col / 512 - 15, sz = 4 - row / 512;
        if (!tiles.TryGetValue((sx, sz), out var tile))
        {
            string path = $"{Root}/heighttable/sector_{sx}_{sz}.xml";
            var meta = XElement.Load(new MemoryStream(Layer(path).Extract(path)));
            string Attr(string key) => meta.Attribute(key)?.Value ?? meta.Element(key)?.Value
                ?? (key == "_sectorIndex" && sx == 0 && sz == 0 ? "0 0" : null)
                ?? throw new InvalidDataException(path);
            if (Attr("_sectorIndex").Replace(',', ' ') != $"{sx} {sz}") throw new InvalidDataException(path);
            float offset = float.Parse(Attr("_heightOffset"), CultureInfo.InvariantCulture);
            float scale = (float)(double.Parse(Attr("_heightRange"), CultureInfo.InvariantCulture) / 65535d);
            if (!float.IsFinite(offset) || !float.IsFinite(scale) || scale <= 0) throw new InvalidDataException(path);
            tile = (offset, scale, HeightSamples($"{Root}/height16f/terrain_{sx}_{sz}_height_h.dds"));
            tiles.Add((sx, sz), tile);
        }
        int index = (row % 512 * 512 + col % 512) * 2;
        return tile.Offset + ReadUInt16LittleEndian(tile.Data.AsSpan(index)) * tile.Scale;
    }

    private byte[] HeightSamples(string path)
    {
        var archive = Layer(path);
        var entry = archive.Index.Entries[path];
        if (entry.Crypto != 0 || entry.Compression is not (0 or 1) || entry.CompressedSize is < 128 or > 1_000_000)
            throw new InvalidDataException(path);
        using var input = File.OpenRead(Path.Combine(archive.Root, $"{entry.ChunkId}.paz"));
        input.Position = entry.Offset;
        Span<byte> header = stackalloc byte[128];
        input.ReadExactly(header);
        // The DDS header lists individual packed mip sizes. Read only the top level.
        int length = ReadInt32LittleEndian(header[32..]);
        if (!header[..4].SequenceEqual("DDS "u8) || ReadInt32LittleEndian(header[12..]) != 512 ||
            ReadInt32LittleEndian(header[16..]) != 512 || ReadInt32LittleEndian(header[88..]) != 16 ||
            length < 1 || length > entry.CompressedSize - 128) throw new InvalidDataException(path);
        var data = new byte[length];
        input.ReadExactly(data);
        const int bytes = 512 * 512 * 2;
        if (length == bytes) return data;
        var samples = new byte[bytes];
        if (LZ4Codec.Decode(data, samples) != bytes) throw new InvalidDataException(path);
        return samples;
    }
}
