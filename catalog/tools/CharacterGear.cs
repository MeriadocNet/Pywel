using System.Buffers.Binary;
using CDSE.Core.Catalogs;

// Walk CharacterInfo from its fixed prefix. Only a direct ItemInfo key in the
// character's equipment array is an association. Models, names and drop sets
// are not evidence of a particular item or player compatibility.
internal static class CharacterGear
{
    static bool Flag(ClientReader r) => r.U8() switch
    {
        0 => false,
        1 => true,
        _ => throw new InvalidDataException("Invalid character section flag.")
    };

    static void OptionalArray(ClientReader r, int width)
    {
        if (Flag(r)) r.Array(width);
    }

    static void CharacterBlock(ClientReader r)
    {
        r.Take(6);
        r.Array(8);
        r.Take(20);
    }

    internal static (string model, string appearance, uint[] items) Read(
        ClientRecord row, Dictionary<uint, string> names, IReadOnlySet<uint> equipment)
    {
        uint key = BinaryPrimitives.ReadUInt32LittleEndian(row.Bytes.Span);
        var r = new ClientReader(row.Bytes, row.Prefix + 142);
        string model = names.GetValueOrDefault(r.U32(), "");
        r.Take(32);
        string appearance = names.GetValueOrDefault(r.U32(), "");
        r.Take(99);
        r.Take(r.U8() switch
        {
            0 => 44,
            2 => 40,
            _ => throw new InvalidDataException("Unsupported character appearance layout.")
        });
        r.Reference(3, 0x30, key);
        r.Reference(3, 0x31, key, optional: true);
        r.SkipText();
        r.Take(40);
        if (Flag(r)) OptionalArray(r, 4);
        r.Take(24);
        if (Flag(r)) r.Reference(3, 0x32, key);
        if (r.U8() != 0) throw new InvalidDataException("Unsupported character text layout.");
        if (Flag(r)) r.Reference(3, 0x33, key);

        CharacterBlock(r);
        if (Flag(r)) CharacterBlock(r);
        for (int i = 0; i < 4; i++) OptionalArray(r, 8);
        for (int i = 0; i < 3; i++) r.Array(4);
        if (Flag(r))
        {
            int count = r.Count(64);
            for (uint i = 0; i < count; i++)
            {
                r.Take(16);
                r.SkipText(); // InspectSocket_*
                r.Take(13);
                r.Reference(12, 0xc5 + 0x400 * i, key);
                r.Take(36);
            }
        }
        r.Array(2);
        r.Array(2);
        if (!names.ContainsKey(r.U32())) throw new InvalidDataException("Unknown character equipment label.");
        for (int i = 0; i < 3; i++) OptionalArray(r, 4);
        r.Array(12);
        OptionalArray(r, 4);

        // Each 64-byte entry names either a fixed item or a random DropSet.
        // Keep duplicated fixed keys (e.g. paired weapons) in the source order.
        int slots = r.Count(64);
        var items = new List<uint>(slots);
        for (int i = 0; i < slots; i++)
        {
            uint item = r.U32(), dropSet = r.U32();
            if ((item == 0) == (dropSet == 0) || item != 0 && !equipment.Contains(item))
                throw new InvalidDataException("Invalid character equipment reference.");
            for (int j = 0; j < 6; j++)
                if (r.U64() > 1_000_000) throw new InvalidDataException("Invalid character equipment value.");
            if (r.U64() != 1_000_000) throw new InvalidDataException("Invalid character equipment scale.");
            if (item != 0) items.Add(item);
        }
        return (model, appearance, items.ToArray());
    }
}
