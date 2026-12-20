using System.Buffers.Binary;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

// Inventory gives the type filter and upper bound. Each player vehicle has a
// separate slot count in CharacterInfo, e.g. 6/9/12 for the three wagons.
internal static class CargoCatalog
{
    static ushort Capacity(ClientRecord row, ushort bag, int limit)
    {
        ReadOnlySpan<byte> header = [11,0,0,0,0,1,1,0,0,0,(byte)bag,0];
        var b = row.Bytes.Span;
        int at = b.IndexOf(header);
        if (at < 0 || b[(at + 1)..].IndexOf(header) >= 0) return 0;
        at += header.Length;
        if (at + 7 > b.Length || b[at + 2] != 1) return 0;
        ushort slots = BinaryPrimitives.ReadUInt16LittleEndian(b[at..]);
        uint parts = BinaryPrimitives.ReadUInt32LittleEndian(b[(at + 3)..]);
        return slots <= limit && parts is > 0 and <= 64 && at + 7 + 4 * parts <= b.Length ? slots : (ushort)0;
    }

    internal static Dictionary<string, object> Build(GameFiles game, Dictionary<uint,ClientRecord> characters,
        Dictionary<uint,ClientRecord> items)
    {
        var inventories = ClientTables.Records16(game.Tables("inventory"));
        var capacities = new SortedDictionary<uint,int>();
        foreach (ushort bag in new ushort[] { 6, 21 })
        {
            var (name, reader) = inventories[bag];
            if (name != (bag == 6 ? "Wagon" : "Ship")) throw new InvalidDataException("Unexpected cargo type.");
            reader.Take(10);
            int limit = reader.U16();
            var kinds = new HashSet<byte>();
            for (int i = reader.Count(32); i > 0; i--)
            {
                if (reader.U16() != 0) throw new InvalidDataException("Unexpected cargo filter.");
                kinds.Add(reader.U8());
            }
            if (!kinds.SetEquals([16, 61, 62])) throw new InvalidDataException("Unexpected cargo item types.");
            foreach (var (key, row) in characters)
                if (Capacity(row, bag, limit) is > 0 and var size) capacities.Add(key, size);
        }
        var goods = new SortedDictionary<uint,object>();
        foreach (var (key, row) in items)
        {
            byte kind = row.Bytes.Span[row.Prefix + 42];
            if (kind is not (16 or 61 or 62)) continue;
            var data = ClientTables.Item(key, row);
            if (data.Category != (kind == 16 ? 3601 : 7001) || ClientTables.PickupBag(row) != (kind == 61 ? 9 : 2) ||
                data.MaxStack is 0 or > 999999999 || ClientTables.ItemU32(row, ClientTables.ItemCharges) != 1 ||
                ClientTables.OwnCooldown(row, data.End)) continue;
            goods.Add(key, new { kind, max = data.MaxStack });
        }
        if (capacities.Count == 0 || goods.Count == 0) throw new InvalidDataException("Missing cargo definitions.");
        return new() { ["capacity"] = capacities, ["goods"] = goods };
    }
}
