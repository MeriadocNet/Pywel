using CDSE.Core.Catalogs;

// CharacterInfo grants riding skills in two arrays at each level. The save
// stores the animal's level, not a copy of these arrays or the knowledge IDs.
internal static class AnimalSkillCatalog
{
    sealed record Unlock(uint skill, uint knowledge, uint level);
    sealed record Progress(uint max, Unlock[] skills);
    static readonly byte[] LevelHeader = Words(0, 0, 0, 1, 1, 1, 1);
    static readonly byte[] Tamed = Words(45101, 1, 75101, 1);
    static byte[] Words(params uint[] words) => words.SelectMany(BitConverter.GetBytes).ToArray();

    static uint[] PetPassives(ClientRecord row)
    {
        // A counted list of (skill, rank) pairs beginning with SequencerCutscene
        // and TamedAnimal. Do not pick up unrelated 32-bit values elsewhere.
        var data = row.Bytes.Span;
        int offset = data.IndexOf(Tamed);
        if (offset < 4) return [];
        var reader = new ClientReader(row.Bytes, offset - 4);
        uint count = reader.U32();
        if (count is < 3 or > 5 || count * 8 > reader.Remaining) return [];
        List<uint> ids = [];
        for (int i = 0; i < count; i++)
        {
            uint skill = reader.U32();
            if (reader.U32() != 1) return [];
            if (skill is 11840 or 11850 or 11851 or 75080) ids.Add(skill);
        }
        return ids.ToArray();
    }

    static Progress? Read(ClientRecord row, Dictionary<uint, ClientRecord> skills, Dictionary<uint, uint> labels)
    {
        var passives = PetPassives(row);
        var data = row.Bytes.Span;
        var unlocks = new Dictionary<uint, Unlock>();
        foreach (uint id in passives)
            if (skills.ContainsKey(id)) unlocks.TryAdd(id, new(id, 0, 0));
        uint max = 0, expected = 1;
        for (int pos = row.Prefix; pos < data.Length;)
        {
            int relative = data[pos..].IndexOf(LevelHeader);
            if (relative < 0) break;
            int start = pos + relative;
            pos = start + LevelHeader.Length;
            if (start < 12 || pos + 16 > data.Length || BitConverter.ToUInt32(data[(start - 8)..]) != expected)
                continue;
            uint count = expected == 1 ? BitConverter.ToUInt32(data[(start - 12)..]) : max;
            if (count is not (1 or 3 or 5)) continue;
            var reader = new ClientReader(row.Bytes, pos);
            var ids = new List<uint>();
            for (int i = 0; i < 2; i++)
            {
                uint length = reader.U32();
                if (length > 64 || length * 4 + 12 - 4 * i > reader.Remaining) return null;
                for (int n = 0; n < length; n++) ids.Add(reader.U32());
            }
            // Only the known mount/animal status layouts are supported.
            if (reader.U32() is not (26 or 35 or 36 or 49) || reader.U32() != 10_000_000) return null;
            if (expected == 1 && passives.Length == 0 && !ids.Any(k => k is 12001 or 12035 or 12062)) return null;
            foreach (uint id in ids)
            {
                if (!skills.ContainsKey(id)) return null;
                unlocks.TryAdd(id, new(id, labels.GetValueOrDefault(id), expected));
            }
            max = count;
            if (expected == max) return new(max, unlocks.Values.ToArray());
            expected++;
        }
        return null;
    }

    public static Dictionary<string, object> Build(Dictionary<uint, ClientRecord> characters,
        Dictionary<uint, ClientRecord> skills, Dictionary<uint, ClientRecord> knowledge, Dictionary<uint, ClientRecord> items)
    {
        var labels = new Dictionary<uint, uint>();
        foreach (var (key, row) in knowledge)
        {
            if (row.Bytes.Length < row.Prefix + 34) continue;
            uint skill = BitConverter.ToUInt32(row.Bytes.Span[(row.Prefix + 30)..]);
            if (skills.TryGetValue(skill, out var definition) &&
                string.Equals(row.Name, "Knowledge_" + definition.Name, StringComparison.OrdinalIgnoreCase))
                labels.TryAdd(skill, key);
        }
        var animals = new SortedDictionary<uint, Progress>();
        foreach (var (key, character) in characters)
            if (Read(character, skills, labels) is { } levels) animals.Add(key, levels);

        var gear = new SortedDictionary<uint, uint>();
        foreach (var (key, row) in items)
        {
            var reader = new ClientReader(row.Bytes, ClientTables.Item(key, row).End);
            if (reader.U8() != 1) continue;
            for (int i = reader.Count(); i > 0; i--)
            {
                uint skill = reader.U32(), level = reader.U32();
                if (level == 1 && skill is 9136 or 9137 or 9138 or 9139 or 11860 && skills.ContainsKey(skill))
                    gear.Add(key, skill);
            }
        }
        Console.WriteLine($"Mount and pet abilities: {animals.Count} characters, {gear.Count} items");
        return new() { ["characters"] = animals, ["gear"] = gear };
    }
}
