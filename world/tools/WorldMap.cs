using System.Buffers.Binary;
using ImageMagick;
using Pywel;

// The artwork is shaded from the full 2 m elevation grid, including underwater samples.
internal sealed class WorldMap
{
    private readonly MapExtent extent;
    private readonly Func<string, int, int, byte[]> texture;
    private readonly int Size, Left, Top, Pitch, WestOffset;
    private readonly double pixels;
    private readonly string suffix;
    private readonly byte[] land;
    public int Sectors => extent.Dlc ? 22 : 13;
    public int LeftSector => extent.Dlc ? -15 : -14;
    public int Stride => Sectors * 512;

    public WorldMap(MapExtent extent, Func<string, int, int, byte[]> texture)
    {
        this.extent = extent;
        this.texture = texture;
        // The ocean uses the 25x25 world layers, with a different origin and
        // scale. Its 12,750 interior pixels span 30 sectors of 1024 metres.
        WestOffset = extent.Dlc ? 19456 : 16384;
        pixels = extent.Dlc ? 12750d / 30720 : .4194304;
        suffix = extent.Dlc ? "_sdf_51200x51200" : "_sdf_32768x32768";
        Left = (int)Math.Round((extent.West + WestOffset) * pixels);
        Top = (int)Math.Round((8192 - extent.North) * pixels);
        Pitch = (int)Math.Round(extent.Width * pixels) + 4;
        Size = extent.Dlc ? 7168 : 5034;
        land = ReadLayer("land" + suffix);
    }

    private byte[] ReadLayer(string layer)
    {
        int x0 = Left - 2, y0 = Top - 2, x1 = x0 + Pitch, y1 = y0 + Pitch;
        var plane = new byte[Pitch * Pitch];
        // Each 512² tile carries a duplicate pixel at every edge. Copy only its 510² interior.
        for (int ty = y0 / 510; ty * 510 < y1; ty++)
        for (int tx = x0 / 510; tx * 510 < x1; tx++)
        {
            var tile = texture(layer, tx, ty);
            int left = Math.Max(x0, tx * 510), right = Math.Min(x1, (tx + 1) * 510);
            for (int y = Math.Max(y0, ty * 510); y < Math.Min(y1, (ty + 1) * 510); y++)
            {
                int source = (y - ty * 510 + 1) * 512 + left - tx * 510 + 1;
                tile.AsSpan(source, right - left).CopyTo(plane.AsSpan((y - y0) * Pitch + left - x0));
            }
        }
        return plane;
    }

    private byte Coast(int x, int y) => land[(y - Top + 2) * Pitch + x - Left + 2];

    public bool IsLand(int x, int z) =>
        Coast((int)((x + WestOffset) * pixels), (int)((8192 - z) * pixels)) >= 128;

    // Legacy coarse map: centre of each cell, 3x3 median, signed metres. Preserve the
    // original coastline scale and threshold so existing location previews stay aligned.
    private byte[] CoarseHeights(float[] elevation)
    {
        const int side = 1024;
        var result = new byte[side * side * 2];
        Span<float> samples = stackalloc float[9];
        double density = extent.Dlc ? pixels : .41943;
        for (int row = 0; row < side; row++)
        {
            double z = extent.North - (row + .5) * extent.Width / side;
            int j = (int)(2560 - z * .5), t = (int)((8192 - z) * density);
            for (int col = 0; col < side; col++)
            {
                double x = extent.West + (col + .5) * extent.Width / side;
                int i = (int)(x * .5 - LeftSector * 512), s = (int)((x + WestOffset) * density);
                for (int dy = -1; dy <= 1; dy++)
                    elevation.AsSpan((j + dy) * Stride + i - 1, 3).CopyTo(samples[((dy + 1) * 3)..]);
                samples.Sort();
                short height = checked((short)MathF.Round(samples[4]));
                if (height < 350 || Coast(s, t) < 127) height = short.MinValue;
                BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan((row * side + col) * 2), height);
            }
        }
        return result;
    }

    private static double Ramp(double a, double b, double x) => Math.Clamp((x - a) / (b - a), 0, 1);
    private static double Blend(double a, double b, double t) => a + (b - a) * t;
    private static byte Channel(double x) => (byte)Math.Clamp(x, 0, 255);

    // A fixed seed keeps both map resolutions and successive builds consistent.
    private const int NoiseMask = 1024 * 1024 - 1;
    private static float[] NoiseField()
    {
        var field = new float[NoiseMask + 1];
        int seed = 567;
        for (int i = 0; i < field.Length; i++)
        {
            seed = unchecked(1664525 * seed + 1013904223);
            field[i] = (float)(seed / 2147483648.0);
        }
        return field;
    }

    private static double Noise(float[] field, double x, double y)
    {
        int ix = (int)x, iy = (int)y, i = (ix + iy * 1024) & NoiseMask;
        double u = x - ix, v = y - iy;
        u = u * u * (3 - 2 * u);
        v = v * v * (3 - 2 * v);
        return Blend(Blend(field[i], field[(i + 1) & NoiseMask], u),
            Blend(field[(i + 1024) & NoiseMask], field[(i + 1025) & NoiseMask], u), v);
    }

    private double Slope(float[] grid, int i, int d)
    {
        double dx = ((double)grid[i + d] - grid[i - d]) / (d * 4);
        double dy = ((double)grid[i + d * Stride] - grid[i - d * Stride]) / (d * 4);
        double norm = 1 / Math.Sqrt(1 + dx * dx + dy * dy);
        return (dx * .62 + dy * .47 + .625) * norm - .625;
    }

    private byte[] Render(float[] grid)
    {
        var contours = extent.Dlc ? null : ReadLayer("blur_height");
        var roads = ReadLayer("road" + suffix);
        var peaks = ReadLayer("mountain" + suffix);
        var tracks = ReadLayer("road_wagon" + suffix);
        var field = NoiseField();
        var rgb = new byte[Size * Size * 3];
        double step = extent.Width * .5 / Size;
        double startX = (extent.West - LeftSector * 1024 + 1) * .5;
        double startY = (5120 - extent.North + 1) * .5;
        double layerStep = (Pitch - 4d) / Size;
        Parallel.For(0, Size, y =>
        {
            int row = (int)(startY + y * step) * Stride;
            int layerRow = (2 + (int)((y + .5) * layerStep)) * Pitch;
            int dest = y * Size * 3;
            for (int x = 0; x < Size; x++)
            {
                int i = layerRow + 2 + (int)((x + .5) * layerStep);
                int index = row + (int)(startX + x * step);
                double height = grid[index], a = land[i], h = contours?[i] ?? 0;
                double fine = Noise(field, x / 6.0, y / 6.0), coarse = Noise(field, x / 45.0, y / 45.0);
                double large = Noise(field, x / 200.0, y / 200.0);
                double value = coarse * 4 + large * 6 + fine * 3 + field[(x + 8191 * y) & NoiseMask] * 4;

                // Terrain colours blend across the northeastern desert and the northern ice.
                double px = extent.Dlc ? (extent.West + 13550 + x * step * 2) * .41943 : x;
                double py = extent.Dlc ? (4300 - extent.North + y * step * 2) * .41943 : y;
                double desert = Ramp(3050, 4140, px + large * 160 + coarse * 70)
                              * Ramp(2460, 1360, py + large * 230 + coarse * 90);
                double ice = Ramp(1960, 1100, py + large * 180 + coarse * 45) * Ramp(3950, 3180, px + large * 200);
                double high = Ramp(420, 1060, height), snow = Ramp(960, 1290, height + large * 90 + fine * 22);
                double red = Blend(Blend(Blend(89 + high * 47, 155, desert), 127, ice), 162, snow);
                double green = Blend(Blend(Blend(103 + high * 26, 99, desert), 137, ice), 162, snow);
                double blue = Blend(Blend(Blend(77 + high * 28, 66, desert), 142, ice), 158, snow);
                double iso = h > 242 ? (h - 242) * .5 : h * .01;
                double shade = Slope(grid, index, 2) * 45 + Slope(grid, index, 8) * 42 + Slope(grid, index, 26) * 31;
                double relief = Ramp(0, 130, peaks[i]) * 12 + value - iso + Ramp(190, 128, a) * 7 + shade;

                double road = Math.Max(Ramp(120, 129, roads[i]) * .68, Ramp(120, 132, tracks[i]) * .90);
                double drop = Math.Max(Ramp(106, 123, roads[i]), Ramp(115, 130, tracks[i])) * (1 - road) * .39;
                red = Blend((red + relief) * (1 - drop), 242, road);
                green = Blend((green + relief) * (1 - drop), 196, road);
                blue = Blend((blue + relief) * (1 - drop), 125, road);

                // Warm outlines keep coastlines distinct from the surrounding depth bands.
                double water = Ramp(0, 126, a), halo = water * .65 + Ramp(278, 350, height) * .25;
                double ripple = water is > 0 and < 1 && Math.Abs((a - 1) % 25 - 12) < 2 ? 7 : 0;
                double dry = Ramp(123, 132, a), edge = Ramp(6, 0, Math.Abs(a - 127)) * .78;
                rgb[dest++] = Channel(Blend(Blend(24 + halo * 26 + ripple + value * .5, red, dry), 230, edge));
                rgb[dest++] = Channel(Blend(Blend(47 + halo * 56 + ripple + value * .5, green, dry), 209, edge));
                rgb[dest++] = Channel(Blend(Blend(57 + halo * 52 + ripple + value * .5, blue, dry), 160, edge));
            }
        });
        return rgb;
    }

    public void Export(string output, float[] elevation)
    {
        void Write(string name, byte[] content)
        {
            string target = Path.Combine(output, name);
            string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, content);
                File.Move(temp, target, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            Console.WriteLine($"写入 {target}");
        }

        Write("height.bin", CoarseHeights(elevation));
        using var image = new MagickImage();
        image.ReadPixels(Render(elevation), new PixelReadSettings((uint)Size, (uint)Size, StorageType.Char, PixelMapping.RGB));
        image.Settings.SetDefine(MagickFormat.WebP, "method", 4);
        image.Quality = 83;
        Write("pywel.webp", image.ToByteArray(MagickFormat.WebP));
        image.FilterType = FilterType.Lanczos;
        image.Resize(512, 512);
        image.Quality = 90;
        Write("pywel-thumb.webp", image.ToByteArray(MagickFormat.WebP));
    }
}
