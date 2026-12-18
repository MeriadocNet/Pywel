using CDSE.Core.Archives;
using CDSE.Core.Catalogs;
using static System.Buffers.Binary.BinaryPrimitives;

internal static class StrongholdCatalog
{
    internal sealed record Occupation(uint key, uint faction, uint knowledge, byte subtype, uint[] allies);
    internal sealed record StrongholdInfo(uint knowledge, bool ruin, Occupation? occupation);

    public static Dictionary<uint, StrongholdInfo> Build(GameFiles game)
    {
        Dictionary<uint, ClientRecord> Table(string name) => ClientTables.Records(game.Tables(name));
        var factions = Table("faction");
        var knowledge = Table("knowledgeinfo");
        var result = new Dictionary<uint, StrongholdInfo>();
        var eventIds = new HashSet<uint>();
        var places = new HashSet<uint>();
        foreach (var (key, node) in Table("factionnode"))
        {
            var bytes = node.Bytes.Span[node.Prefix..];
            // Both tables name each other. Never interpret a shifted key as a location.
            uint place = ReadUInt32LittleEndian(bytes[7..]);
            // Ocean, Far and Deep share a single discovery in dlc_01. Only
            // expose the canonical node selected by that knowledge record.
            if (game.Dlcs.Length != 0 && place == 1002434 && key is 1000687 or 1001156 &&
                knowledge.TryGetValue(place, out var ocean) &&
                ReadUInt32LittleEndian(ocean.Bytes.Span[(ocean.Prefix + 22)..]) == 1001296) continue;
            if (!knowledge.TryGetValue(place, out var entry) || !places.Add(place) ||
                ReadUInt32LittleEndian(entry.Bytes.Span[(entry.Prefix + 22)..]) != key)
                throw new InvalidDataException($"Unsupported faction node reference {key}.");
            bool ruin = node.Name.Contains("Ruin", StringComparison.OrdinalIgnoreCase) ||
                entry.Name.Contains("Ruin", StringComparison.OrdinalIgnoreCase);
            Occupation? occupation = null;
            // The first self-targeted blockade is the initial occupation. Later
            // events can be mission-specific reinforcements or timed recaptures.
            // 2.07.01: flag, faction, node, two flags, subtype, days, event, allies.
            for (int i = 5; i <= bytes.Length - 19; i++)
            {
                if (bytes[i - 5] != 1 || ReadUInt32LittleEndian(bytes[i..]) != key) continue;
                uint enemy = ReadUInt32LittleEndian(bytes[(i - 4)..]);
                // DLC management records also contain a Greymane + node pair.
                // The player's own faction can never be an enemy blockade.
                if (enemy == 1000000 || !factions.TryGetValue(enemy, out var faction)) continue;
                uint id = ReadUInt32LittleEndian(bytes[(i + 11)..]);
                byte subtype = bytes[i + 6];
                int count = ReadInt32LittleEndian(bytes[(i + 15)..]);
                if (id == 0 || !eventIds.Add(id) || subtype > 3 ||
                    bytes[i + 4] != 0 || bytes[i + 5] != 0 || ReadUInt32LittleEndian(bytes[(i + 7)..]) != 0 ||
                    count < 0 || count > factions.Count || count > (bytes.Length - i - 19) / 4)
                    throw new InvalidDataException($"Unsupported occupation event at node {key}.");
                uint[] allies = new uint[count];
                for (int j = 0; j < count; j++)
                {
                    allies[j] = ReadUInt32LittleEndian(bytes[(i + 19 + j * 4)..]);
                    if (!factions.ContainsKey(allies[j])) throw new InvalidDataException($"Unknown ally at node {key}.");
                }
                uint factionName = ReadUInt32LittleEndian(faction.Bytes.Span[(faction.Prefix + 18)..]);
                if (!knowledge.ContainsKey(factionName)) throw new InvalidDataException($"Unknown faction name at node {key}.");
                occupation = new(id, enemy, factionName, subtype, allies);
                break;
            }
            result.Add(key, new(place, ruin, occupation));
        }
        return result;
    }
}
