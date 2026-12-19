using CDSE.Core.Catalogs;

// CharacterInfo grants work skills at each mercenary level. The save stores
// the level, while Skill links each grant to its localized Knowledge entry.
internal static class MercenaryCatalog
{
    internal sealed record Level(uint level, uint exp, uint[] skills);
    static readonly byte[] LevelHeader = new uint[] { 0, 0, 0, 1, 1, 1, 1 }.SelectMany(BitConverter.GetBytes).ToArray();

    static Level[] Read(ClientRecord character, Dictionary<uint, uint> knowledge)
    {
        var data = character.Bytes.Span;
        uint count = 0;
        var result = new List<Level>();
        for (int pos = character.Prefix; pos < data.Length;)
        {
            int relative = data[pos..].IndexOf(LevelHeader);
            if (relative < 0) break;
            int start = pos + relative;
            pos = start + LevelHeader.Length;
            if (start < 12 || pos + 16 > data.Length) continue;
            uint level = BitConverter.ToUInt32(data[(start - 8)..]);
            uint exp = BitConverter.ToUInt32(data[(start - 4)..]);
            if (level != result.Count + 1) continue;
            if (level == 1) count = BitConverter.ToUInt32(data[(start - 12)..]);
            if (count is not (1 or 5) || (level == count) != (exp == 0)) continue;
            var reader = new ClientReader(character.Bytes, pos);
            uint length = reader.U32();
            if (length > 16 || level == 1 && length == 0 || length * 4 + 12 > reader.Remaining) continue;
            uint[] grants = new uint[length];
            for (int i = 0; i < length; i++) grants[i] = knowledge.GetValueOrDefault(reader.U32());
            // A second (empty) skill list and the character stat array follow these grants.
            if (grants.Contains(0u) || reader.U32() != 0 || reader.U32() is not (35 or 42) || reader.U32() != 10_000_000) continue;
            result.Add(new(level, exp, grants));
            if (level == count) return result.ToArray();
        }
        return [];
    }

    internal static Dictionary<uint, Level[]> Build(Dictionary<uint, ClientRecord> characters, Dictionary<uint, ClientRecord> skills)
    {
        var knowledge = new Dictionary<uint, uint>();
        foreach (var (id, skill) in skills)
        {
            if (id is < 66000 or >= 67000 || skill.Bytes.Length < skill.Prefix + 24) continue;
            uint label = BitConverter.ToUInt32(skill.Bytes.Span[(skill.Prefix + 20)..]);
            if (label != 0) knowledge.Add(id, label);
        }
        var result = new Dictionary<uint, Level[]>();
        foreach (var (key, character) in characters)
            if (Read(character, knowledge) is { Length: > 0 } levels) result.Add(key, levels);
        return result;
    }
}
