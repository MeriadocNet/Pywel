using System.Buffers.Binary;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

// Inventory defines one record per bag key. Special storage accepts item groups
// (selector 105) or a kind from the fixed ItemInfo block, e.g. CampStraw.
internal static class WarehouseCatalog
{
    internal sealed record Definition(int initial, int maximum, uint[] items);
    internal static Dictionary<uint, Definition> Build(GameFiles game, Dictionary<uint, ClientRecord> items)
    {
        var groups = ClientTables.Records16(game.Tables("itemgroupinfo"));
        var members = new Dictionary<uint, uint[]>();
        uint[] Group(uint id)
        {
            if (members.TryGetValue(id, out var existing)) return existing;
            if (!groups.TryGetValue(id, out var group)) return [];
            var r = group.Reader;
            r.Take(11);
            r.Reference(8, 0x80, id);
            r.Array(2);
            return members[id] = r.Array32();
        }
        var result = new Dictionary<uint, Definition>();
        foreach (var (id, (name, r)) in ClientTables.Records16(game.Tables("inventory")).OrderBy(p => p.Key))
        {
            if (id is not (2 or 8 or 9 or 10 or 11 or 13 or 15 or 16 or 17 or 18 or 19 or 20 or 22 or 23 or 24)) continue;
            var head = r.Take(12);
            int initial = BinaryPrimitives.ReadUInt16LittleEndian(head[4..]);
            int maximum = BinaryPrimitives.ReadUInt16LittleEndian(head[10..]);
            if (initial <= 0 || maximum < initial || maximum > 10000)
                throw new InvalidDataException($"Unrecognized inventory limit for {name}.");
            int selectors = r.Count(128);
            var accepted = new HashSet<uint>();
            for (int i = 0; i < selectors; i++)
            {
                ushort group = r.U16();
                byte kind = r.U8();
                if (kind == 105) accepted.UnionWith(Group(group));
                else if (group == 0 && kind != 0)
                    accepted.UnionWith(items.Where(p => p.Value.Bytes.Span[p.Value.Prefix + 42] == kind).Select(p => p.Key));
                else throw new InvalidDataException($"Unknown inventory selector in {name}.");
            }
            if (selectors == 0)
            {
                if (id is not (2 or 8 or 9 or 22 or 23 or 24))
                    throw new InvalidDataException($"Missing inventory restrictions in {name}.");
                // Bag 9 holds packed trade cargo. The island stores use ordinary items.
                accepted.UnionWith(items.Where(p => ClientTables.PickupBag(p.Value) == (id == 9 ? 9 : 2)).Select(p => p.Key));
            }
            result.Add(id, new(initial, maximum, accepted.Where(items.ContainsKey).Order().ToArray()));
        }
        return result;
    }
}
