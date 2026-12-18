using System.Buffers.Binary;
using System.IO.Compression;
using CDSE.Core.Saves;

namespace Pywel;

/// <summary>Local surface height tiles, in world coordinates. See world/ground.md.</summary>
internal sealed class Ground(string path)
{
    const int Edge = 256, TileBytes = Edge * Edge * 2;
    internal readonly record struct Point(float X, float Y, float Z, float Relief)
    {
        public float[] Xyz => [X, Y, Z];
    }

    public Point Sample(float x, float z)
    {
        var extent = new MapExtent(!DlcContent.Hidden);
        int tilesAcross = extent.GroundTiles, count = tilesAcross * tilesAcross, headerSize = 8 + (count + 1) * 4;
        if (!extent.Contains(x, z))
            throw new InvalidDataException(Lang.Pick("坐标超出帕卫尔地表范围，请重新选点。", "These coordinates are outside Pywel. Choose another point."));
        if (!File.Exists(path)) throw new InvalidDataException(Lang.Pick("找不到 world/ground.bin，无法自动贴地。", "Cannot snap to ground because world/ground.bin is missing."));
        using var file = File.OpenRead(path);
        var header = new byte[headerSize];
        static InvalidDataException Damaged() => new(Lang.Pick("地形高度数据不完整，请检查 world/ground.bin。", "Incomplete terrain data. Check world/ground.bin."));
        if (file.Length < headerSize) throw Damaged();
        file.ReadExactly(header);
        uint Offset(int i) => BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8 + i * 4));
        if (!header.AsSpan(0, 8).SequenceEqual(extent.Dlc ? "PYWELHT2"u8 : "PYWELHT1"u8) ||
            Offset(0) != headerSize || Offset(count) != file.Length)
            throw Damaged();

        // A query needs one tile normally, at most four when the cell crosses tile boundaries.
        Dictionary<int, byte[]> tiles = [];
        double Height(int col, int row)
        {
            int tile = row / Edge * tilesAcross + col / Edge;
            if (!tiles.TryGetValue(tile, out var raw))
            {
                uint start = Offset(tile), end = Offset(tile + 1);
                if (start < headerSize || end <= start || end > file.Length || end - start > TileBytes + 1024) throw Damaged();
                var compressed = new byte[end - start];
                file.Position = start;
                file.ReadExactly(compressed);
                raw = new byte[TileBytes];
                try
                {
                    using var inflate = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress);
                    inflate.ReadExactly(raw);
                    if (inflate.ReadByte() != -1) throw Damaged();
                }
                catch (IOException) { throw Damaged(); }
                catch (InvalidDataException) { throw Damaged(); }
                tiles.Add(tile, raw);
            }
            int at = ((row % Edge) * Edge + col % Edge) * 2;
            short value = BinaryPrimitives.ReadInt16LittleEndian(raw.AsSpan(at));
            if (value == short.MinValue) throw new InvalidDataException(Lang.Pick("这里是水域或缺少地表数据，请选择附近的陆地。", "This point is over water or has no terrain data. Select nearby land."));
            return value / (double)extent.HeightScale;
        }

        double u = ((double)x - extent.West + 1) / 2, v = (extent.North + 1 - (double)z) / 2;
        int i = (int)u, j = (int)v;
        double fx = u - i, fz = v - j;
        int nextX = fx == 0 ? i : i + 1, nextZ = fz == 0 ? j : j + 1;
        double a = Height(i,j), b = Height(nextX,j), c = Height(i,nextZ), d = Height(nextX,nextZ);
        double north = a + fx * (b - a), south = c + fx * (d - c);
        double span = Math.Max(Math.Max(a,b), Math.Max(c,d)) - Math.Min(Math.Min(a,b), Math.Min(c,d));
        return new(x, (float)(north + fz * (south - north)), z, (float)span);
    }
}
