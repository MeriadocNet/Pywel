using System.Buffers.Binary;
using CDSE.Core.Catalogs;

// Resolve types and model restrictions from each installation, including DLC overlays.
internal static class PlayerSlots
{
    internal sealed record Slot(int slot, uint group, bool required, ushort link, uint[] items, uint[] npc);
    static uint U32(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt32LittleEndian(bytes);
    static ushort U16(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt16LittleEndian(bytes);
    static readonly uint[] Heroes = [1, 4, 6];

    // Item model variants end with a counted string-key array and a common marker.
    // A single garment can have several variants. Merge all their player tags.
    static HashSet<uint> Models(ReadOnlySpan<byte> bytes, Dictionary<uint,string> names)
    {
        var models = new HashSet<uint>();
        ReadOnlySpan<byte> marker = [0x73, 0xe1, 0xc5, 0xea];
        int start = 0;
        while (bytes[start..].IndexOf(marker) is int offset and >= 0)
        {
            int end = start + offset;
            start = end + marker.Length;
            for (int n = 1; n <= 16 && end >= (n+1)*4; n++)
            {
                int pos = end - n*4;
                if (U32(bytes[(pos-4)..]) != n) continue;
                var tags = new uint[n];
                for (int i = 0; i < n; i++) tags[i] = U32(bytes[(pos+i*4)..]);
                if (tags.All(names.ContainsKey))
                    foreach (uint tag in tags)
                        if (names[tag].StartsWith("player_", StringComparison.Ordinal)) models.Add(tag);
            }
        }
        return models;
    }

    // Includes accessories worn on the body, never weapon or reserve slots.
    static bool Costume(int index) => index is >= 3 and <= 6 or >= 16 and <= 19;
    internal static HashSet<uint> CostumeTypes(Dictionary<uint, ClientRecord> slots)
    {
        var result = new HashSet<uint>();
        foreach (var id in Heroes)
        {
            var row = slots[id];
            var r = new ClientReader(row.Bytes, row.Prefix + 6);
            int count = r.Count(64);
            for (int i = 0; i < count; i++)
            {
                var types = r.Array32();
                if (Costume(i)) result.UnionWith(types);
                r.Take(69);
            }
        }
        return result;
    }

    internal static Dictionary<uint,Slot[]> Build(Dictionary<uint,ClientRecord> slots,
        Dictionary<uint,ClientRecord> characters, Dictionary<uint,ClientRecord> items, Dictionary<uint,string> names, IReadOnlySet<uint> clothes)
    {
        var byType = items.Select(p =>
        {
            var item = p.Value;
            var type = ClientTables.ItemU32(item, ClientTables.ItemEquipType);
            var fields = ClientTables.Item(p.Key, item);
            return new { key = p.Key, type, wearable = item.Bytes.Span[item.Prefix + ClientTables.ItemEquipable] == 1,
                models = type == 0 ? [] : Models(item.Bytes.Span[fields.End..], names) };
        }).ToLookup(i => i.type);
        var result = new Dictionary<uint, Slot[]>();
        foreach (uint hero in Heroes)
        {
            var ch = characters[hero];
            uint model = U32(ch.Bytes.Span[(ch.Prefix+142)..]);
            if (names.GetValueOrDefault(model) != (hero == 1 ? "player_1" : hero == 4 ? "player_2" : "player_3"))
                throw new InvalidDataException("Unsupported playable character model.");
            var row = slots[hero];
            var r = new ClientReader(row.Bytes, row.Prefix + 6);
            int count = r.Count(64);
            if (count != (hero == 6 ? 24 : 25)) throw new InvalidDataException("Unexpected hero slot count.");
            var rows = new Slot[count];
            for (int i = 0; i < count; i++)
            {
                var types = r.Array32();
                var meta = r.Take(69);
                ushort link = U16(meta[59..]);
                if (U16(meta[4..]) != i || (i < 22 ? link != ushort.MaxValue : link > 2))
                    throw new InvalidDataException("Unrecognized equipment slot layout.");
                bool needsModel = i is >= 3 and <= 11 or >= 16 and <= 19;
                var keys = types.SelectMany(t => byType[t])
                    .Where(x => (x.wearable || link == 2 || i is 2 or 14 or 15 or 17 or 18 or 19) &&
                        (x.models.Count == 0 ? !needsModel : x.models.Contains(model)))
                    .Select(x => x.key).Distinct().Order().ToArray();
                var npc = Costume(i) ? types.SelectMany(t => byType[t]).Select(x => x.key)
                    .Where(clothes.Contains).Distinct().Order().ToArray() : [];
                rows[i] = new(i, U32(meta[30..]), meta[61] == 1, link, keys, npc);
            }
            if (r.Remaining != 4) throw new InvalidDataException("Unexpected equipment table length.");
            result.Add(hero, rows);
        }
        // Keep items with a known hero model in the regular / cross-hero lists.
        foreach (var slotsForHero in result.Values)
        for (int i = 0; i < slotsForHero.Length; i++)
        {
            var seat = slotsForHero[i];
            if (seat.npc.Length == 0) continue;
            var normal = result.Values.SelectMany(other => other[i].items);
            slotsForHero[i] = seat with { npc = seat.npc.Except(normal).ToArray() };
        }
        return result;
    }
}
