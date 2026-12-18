using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using CDSE.Core.Saves;

namespace Pywel;

/// <summary>World-space fog for the 3,488 × 3,488 bit grid. The older 2,048 grid has a different origin.</summary>
internal static class Fog
{
    const string Block = "FogSaveData";
    const int Side = 3488, Pitch = Side / 8, Total = Side * Pitch;
    const int Cell = 10, West = -23584, North = 16416;
    static MapExtent Extent => new(!DlcContent.Hidden);
    const int Stride = 64;
    // Only cells whose centres lie inside the map are writable. The larger
    // Overlay crop includes a halo for rendering and is not the editing mask.
    const int TravelGroup = 21;

    sealed record Grid(byte[] Bits, SaveField Jumps, SaveField Codes, SaveField Lengths);

    static Grid? Read(byte[] blob, ParcLayout layout)
    {
        var parent = SaveRecords.Read(blob, layout, Block).Fields.Named("_fogRLESaveData");
        if (!parent.Present) return null;
        SaveField ArrayField(string name, string type, int size)
        {
            var f = parent.ChildFields.Named(name);
            if (!f.Present || f.MetaKind != 3 || f.TypeName != type || f.MetaSize != size ||
                f.StartOffset < 0 || f.EndOffset > blob.Length || f.EndOffset - f.StartOffset < 5 ||
                blob[f.StartOffset] != 0 || 5L + size * (long)BinaryPrimitives.ReadUInt32LittleEndian(
                    blob.AsSpan(f.StartOffset + 1)) != f.EndOffset - f.StartOffset)
                throw new InvalidDataException(Lang.Pick("地图迷雾数据结构无效。", "Invalid map fog structure."));
            return f;
        }
        var jumps = ArrayField("_jumpingTable", "uint32", 4);
        var codes = ArrayField("_codeList", "uint8", 1);
        var lengths = ArrayField("_lengthList", "uint8", 1);
        int count = codes.EndOffset - codes.StartOffset - 5;
        int slots = (jumps.EndOffset - jumps.StartOffset - 5) / 4;
        if (count != lengths.EndOffset - lengths.StartOffset - 5 || slots < 1 || slots > count)
            throw new InvalidDataException(Lang.Pick("地图迷雾数据长度不一致。", "Inconsistent fog data length."));
        var bits = new byte[Total];
        int stride = count / slots, filled = 0, slot = 0;
        for (int i = 0; i < count; i++)
        {
            int run = blob[lengths.StartOffset + 5 + i];
            if (run == 0 || filled > Total - run)
                throw new InvalidDataException(Lang.Pick("地图迷雾数据超出范围。", "Fog data is out of range."));
            bits.AsSpan(filled, run).Fill(blob[codes.StartOffset + 5 + i]);
            filled += run;
            // All entries but the last are cumulative run ends. The last covers the remainder too.
            if (i + 1 == count || (slot < slots - 1 && (i + 1) % stride == 0))
            {
                int index = jumps.StartOffset + 5 + slot++ * 4;
                if (BinaryPrimitives.ReadUInt32LittleEndian(blob.AsSpan(index)) != filled)
                    throw new InvalidDataException(Lang.Pick("地图迷雾索引校验失败。", "The map fog index failed verification."));
            }
        }
        if (filled != Total || slot != slots) return null;
        return new(bits, jumps, codes, lengths);
    }

    public static string? Overlay(SaveDocument doc)
    {
        if (Read(doc.blob, doc.Layout) is not { } grid) return null;
        // A byte-aligned crop with a halo for the blur in ui/fog.js.
        var extent = Extent;
        int left = extent.MaskLeft - 11, top = extent.MaskTop - 12, width = extent.MaskSide + 24, bytes = width / 8;
        var crop = new byte[width * bytes];
        for (int y = 0; y < width; y++)
            grid.Bits.AsSpan((top + y) * Pitch + left / 8, bytes).CopyTo(crop.AsSpan(y * bytes));
        return Convert.ToBase64String(crop);
    }

    static byte[] ByteArray(List<byte> values)
    {
        byte[] result = new byte[values.Count + 5];
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(1), values.Count);
        values.CopyTo(result, 5);
        return result;
    }

    static byte[] Encode(byte[] raw, Grid grid)
    {
        var codes = new List<byte>();
        var lengths = new List<byte>();
        var jumps = new List<uint>();
        for (int i = 0; i < Total;)
        {
            int start = i;
            byte code = grid.Bits[i++];
            while (i < Total && i - start < byte.MaxValue && grid.Bits[i] == code) i++;
            codes.Add(code);
            lengths.Add((byte)(i - start));
            if (codes.Count % Stride == 0) jumps.Add((uint)i);
        }
        jumps[^1] = Total;
        return RecordLists.RewriteRegions(raw, n => new byte[n],
        [
            (grid.Jumps.StartOffset, grid.Jumps.EndOffset, _ => RecordLists.ArrayBytes(jumps.ToArray())),
            (grid.Codes.StartOffset, grid.Codes.EndOffset, _ => ByteArray(codes)),
            (grid.Lengths.StartOffset, grid.Lengths.EndOffset, _ => ByteArray(lengths))
        ]);
    }

    static MapEntry[] TravelEntries(JsonElement request)
    {
        if (!request.TryGetProperty("travel", out var keys) || keys.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException(Lang.Pick("传送点参数必须是编号数组。", "Fast travel points must be an array of IDs."));
        int count = keys.GetArrayLength();
        if (count == 0) return [];
        var actions = MapAction.All;
        if (actions.Length <= TravelGroup || actions[TravelGroup].Mode != "travel")
            throw new InvalidDataException(Lang.Pick("当前目录中没有可用的传送点分组。", "No fast travel groups are available in this catalog."));
        var allowed = actions[TravelGroup].Keys.ToHashSet();
        if (count > allowed.Count) throw new InvalidDataException(Lang.Pick("传送点数量超过地图目录范围。", "The number of fast travel points exceeds the catalog limit."));
        var entries = new MapEntry[count];
        int i = 0;
        foreach (var item in keys.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetUInt32(out uint key) || !allowed.Remove(key))
                throw new InvalidDataException(Lang.Pick("传送点编号无效或重复，请重新选择范围。", "Invalid or duplicate fast travel ID. Select the area again."));
            entries[i++] = new MapEntry(TravelGroup, Key: key);
        }
        return entries;
    }

    // A stroke records its footprint and intent. On replay a remove operation still
    // removes fog even if an earlier overlapping stroke has been disabled.
    static (byte[] Mask, string Mode) DecodeMask(JsonElement request, int side)
    {
        var mask = new byte[side * side / 8];
        if (request.ValueKind == JsonValueKind.Object && request.TryGetProperty("mask", out var packed))
        {
            if (packed.ValueKind != JsonValueKind.String || packed.GetString()!.Length > mask.Length * 4 / 3 + 10000 ||
                !packed.TryGetBytesFromBase64(out var data) || !request.TryGetProperty("mode", out var mode) ||
                mode.ValueKind != JsonValueKind.String || mode.GetString() is not ("invert" or "remove" or "add"))
                throw new InvalidDataException(Lang.Pick("无效的迷雾笔迹或操作。", "Invalid fog stroke or action."));
            using var input = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
            try { input.ReadExactly(mask); }
            catch (EndOfStreamException) { throw new InvalidDataException(Lang.Pick("迷雾笔迹数据不完整。", "Incomplete fog stroke data.")); }
            if (input.ReadByte() != -1) throw new InvalidDataException(Lang.Pick("迷雾笔迹超出地图范围。", "The fog stroke extends beyond the map."));
            return (mask,mode.GetString()!);
        }
        if (request.ValueKind != JsonValueKind.Object || !request.TryGetProperty("toggle", out var toggle) ||
            toggle.ValueKind != JsonValueKind.String || toggle.GetString() is not string text || text.Length != mask.Length / 3 * 4 ||
            !Convert.TryFromBase64String(text, mask, out int size) || size != mask.Length)
            throw new InvalidDataException(Lang.Pick($"迷雾选区格式错误，需要 {side} × {side} 位的地图遮罩。", $"Invalid fog selection. A {side} × {side} bit mask is required."));
        return (mask, "invert");
    }

    /// <summary>Apply one brush stroke or SVG mask and any opted-in travel points as one undoable edit.</summary>
    public static void Edit(SaveDocument doc, JsonElement request)
    {
        var extent = Extent;
        int maskPitch = extent.MaskSide / 8;
        var (mask, mode) = DecodeMask(request, extent.MaskSide);
        var travel = TravelEntries(request);
        string[] stones = request.TryGetProperty("stones", out var ids)
            ? ids.Deserialize<string[]>() ?? throw new InvalidDataException(Lang.Pick("标石列表无效。", "Invalid Abyss Cresset list.")) : [];
        var grid = Read(doc.blob, doc.Layout) ?? throw new InvalidDataException(Lang.Pick("此版本的存档不支持局部迷雾编辑。", "This save version does not support local fog edits."));
        var changed = new List<string>(2);
        byte[] candidate = doc.blob;
        if (mask.AsSpan().ContainsAnyExcept((byte)0))
        {
            // LSB-first, starting three bits into the first destination byte.
            // Each source byte spans two bytes; outside bits are XORed with zero.
            int shift = extent.MaskLeft % 8;
            bool altered = false;
            for (int y = 0; y < extent.MaskSide; y++)
            {
                int row = (extent.MaskTop + y) * Pitch + extent.MaskLeft / 8;
                for (int x = 0; x < maskPitch; x++)
                {
                    int bits = mask[y * maskPitch + x];
                    if (bits == 0) continue;
                    int visible = (grid.Bits[row + x] | grid.Bits[row + x + 1] << 8) >> shift;
                    if (mode == "remove") bits &= ~visible;
                    if (mode == "add") bits &= visible;
                    if (bits == 0) continue;
                    altered = true;
                    grid.Bits[row + x] ^= (byte)((bits << shift) & 255);
                    grid.Bits[row + x + 1] ^= (byte)(bits >> (8 - shift));
                }
            }
            if (altered)
            {
                candidate = Encode(doc.blob, grid);
                changed.Add(Block);
            }
        }
        if (travel.Length != 0 || stones.Length != 0)
        {
            // Use the in-memory state including earlier pending edits. This scratch
            // document never reads a slot, writes a file or touches live history.
            if (ReferenceEquals(candidate, doc.blob)) candidate = (byte[])candidate.Clone();
            var staged = new SaveDocument("fog-preview", [], candidate);
            if (travel.Length != 0)
            {
                var result = staged.ActivateMapEntries(travel);
                if (travel.Any(p => result.Map.Knowledge.GetValueOrDefault(p.Key!.Value) < 1))
                    throw new InvalidDataException(Lang.Pick("传送点解锁未通过回读校验。", "Fast travel activation failed verification."));
                if (staged.IsDirty) changed.Add("KnowledgeSaveData");
            }
            if (stones.Length != 0) changed.AddRange(RangeTravel.ActivateStones(staged, stones));
            if (staged.IsDirty) candidate = staged.blob;
        }
        if (changed.Count == 0) return;
        VerifyAndApply(doc, grid, candidate, changed.ToArray());
    }

    static void VerifyAndApply(SaveDocument doc, Grid expected, byte[] candidate, string[] changed)
    {
        doc.Transact(candidate, changed, (layout, _) =>
        {
            if (Read(candidate, layout) is not { } actual || !actual.Bits.AsSpan().SequenceEqual(expected.Bits))
                throw new InvalidDataException(Lang.Pick("局部迷雾修改未通过回读校验。", "The local fog edit failed verification."));
        });
    }

    public static void Paint(SaveDocument doc, float x, float z, int radius, bool reveal)
    {
        var extent = Extent;
        if (!float.IsFinite(x) || !float.IsFinite(z) || x < extent.West || x > extent.East || z < extent.South || z > extent.North)
            throw new ArgumentOutOfRangeException(nameof(x), Lang.Pick("请选择地图范围内的位置。", "Select a location within the map."));
        if (radius is not (50 or 100 or 250 or 500))
            throw new ArgumentOutOfRangeException(nameof(radius), Lang.Pick("迷雾半径应为 50、100、250 或 500。", "Choose a fog radius of 50, 100, 250 or 500."));
        var grid = Read(doc.blob, doc.Layout) ?? throw new InvalidDataException(Lang.Pick("此版本的存档不支持局部迷雾编辑。", "This save version does not support local fog edits."));
        int col = (int)((x - West) / Cell), row = (int)((North - z) / Cell);
        int reach = radius / Cell + 1;
        bool changed = false;
        for (int j = row - reach; j <= row + reach; j++)
        {
            int cz = North - j * Cell - Cell / 2;
            if (cz < extent.South || cz > extent.North) continue;
            double dz = cz - (double)z;
            for (int i = col - reach; i <= col + reach; i++)
            {
                int cx = West + i * Cell + Cell / 2;
                if (cx < extent.West || cx > extent.East) continue;
                double dx = cx - (double)x;
                if (dx * dx + dz * dz > radius * radius) continue;
                int mask = 1 << (i & 7);
                ref byte value = ref grid.Bits[j * Pitch + (i >> 3)];
                if (((value & mask) != 0) == reveal) continue;
                value ^= (byte)mask;
                changed = true;
            }
        }
        if (!changed) return;
        VerifyAndApply(doc, grid, Encode(doc.blob, grid), [Block]);
    }
}
