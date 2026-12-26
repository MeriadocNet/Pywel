using System.Buffers.Binary;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

// A rematch marker is a permanent Visione chip location, not a live enemy.
// Match the scene's object ID and world position before resolving its title.
internal static class BossPoints
{
    internal sealed record Point(float x, float y, float z, string code, string scene, bool dlc);
    sealed record Marker(string scene, byte[] position);

    static void AddLevel(GameFiles game, string tag, string level, List<Marker> markers,
        Dictionary<string, uint> knowledge, Dictionary<uint, Point> result)
    {
        var archive = game.Layer(tag.Length == 0 ? null : tag.TrimStart('.'), "0015");
        string path = $"leveldata/bin__/rootlevel/{level.ToLowerInvariant()}.palevel";
        if (archive == null || !archive.Index.Entries.ContainsKey(path)) return;
        byte[] bytes = archive.Extract(path);
        int pool = bytes.AsSpan().IndexOf("BossRematch_"u8) - 12;
        if (pool < 0 || !bytes.AsSpan().StartsWith("PARC"u8))
            throw new InvalidDataException("Missing rematch level string table.");

        // The table uses explicit string IDs, not the encounter order in 0008.
        var r = new ClientReader(bytes, pool);
        var strings = new Dictionary<uint, string>();
        for (int n = r.Count(4096); n > 0; n--)
            if (!strings.TryAdd(r.U32(), r.Text(4096))) throw new InvalidDataException("Repeated level string ID.");
        int count = r.Count(4096);
        r.U32();
        for (int i = 0; i < count; i++)
        {
            r.Take(16);
            if (r.U32() != 220) throw new InvalidDataException("Unknown rematch object layout.");
        }
        var places = markers.ToDictionary(m => m.scene);
        for (int i = 0; i < count; i++)
        {
            var row = r.Take(220);
            string id = Convert.ToHexStringLower(row.Slice(96, 16));
            if (!places.TryGetValue(id, out var marker) || !row.Slice(36, 12).SequenceEqual(marker.position)) continue;
            uint label = BinaryPrimitives.ReadUInt32LittleEndian(row[153..]);
            if (!strings.TryGetValue(label, out var code) || !knowledge.TryGetValue(code, out uint key)) continue;
            float x = BinaryPrimitives.ReadSingleLittleEndian(row[36..]);
            float y = BinaryPrimitives.ReadSingleLittleEndian(row[40..]);
            float z = BinaryPrimitives.ReadSingleLittleEndian(row[44..]);
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) continue;
            result[key] = new(x, y, z, code, "1000140:" + id, tag.Length != 0);
        }
    }

    internal static Dictionary<uint, Point> Build(GameFiles game, Dictionary<uint, ClientRecord> knowledge)
    {
        const string prefix = "Knowledge_Visione_Chip_";
        var byCode = knowledge.Where(p => p.Value.Name.StartsWith(prefix + "BossRematch_", StringComparison.OrdinalIgnoreCase))
            .GroupBy(p => p.Value.Name[prefix.Length..], StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First().Key, StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<uint, Point>();
        if (byCode.Count == 0) return result;
        foreach (var (tag, data) in game.Misc("levelgimmicksceneobjectinfo_misc"))
        {
            var levels = new Dictionary<string, List<Marker>>();
            var r = new ClientReader(data);
            for (int group = r.Count(); group > 0; group--)
            {
                uint type = r.U32();
                for (int n = r.Count(); n > 0; n--)
                {
                    r.Array(20);
                    r.SkipText();
                    string level = r.Text();
                    r.SkipText();
                    var id = r.Take(16);
                    r.Take(16);
                    var position = r.Take(92);
                    if (r.U32() != type) throw new InvalidDataException("Invalid scene type.");
                    r.Take(29);
                    for (int p = r.Count(); p > 0; p--) r.SkipText();
                    if (type != 1000140 || !level.StartsWith("BossRematch_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!levels.TryGetValue(level, out var markers)) levels.Add(level, markers = []);
                    markers.Add(new(Convert.ToHexStringLower(id), position[..12].ToArray()));
                }
            }
            foreach (var (level, markers) in levels)
            {
                try { AddLevel(game, tag, level, markers, byCode, result); }
                catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException
                    or UnauthorizedAccessException or ArgumentException or OverflowException)
                {
                    Console.Error.WriteLine($"Optional rematch markers for {level} unavailable: {e.Message}");
                }
            }
        }
        return result;
    }
}
