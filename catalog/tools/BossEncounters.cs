using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

// The world anchor is recorded separately from the rematch chip. A stage refers
// to a cast (principal actor first). Its script distinguishes an actual combat
// sequence from a cinematic, a flashback or an appearance by a companion.
internal static class BossEncounters
{
    internal sealed record Point(float x, float y, float z, uint actor, string code, string kind, bool dlc);
    const string Header = "sequencer/binary__/sequencerstageheader.paseqh";
    static readonly Regex BossPhase = new(@"(?<![a-zA-Z0-9_])BossPhase(?![a-zA-Z0-9_])", RegexOptions.CultureInvariant);
    static uint U32(ReadOnlySpan<byte> bytes, int pos) => BinaryPrimitives.ReadUInt32LittleEndian(bytes[pos..]);

    static string? Kind(string name, byte[] script)
    {
        // Only use combat indicators from this exact stage. In particular a
        // "Boss" substring in the quest folder is not by itself a battle.
        var data = script.AsSpan();
        if (data.IndexOf("BossNameTagView2"u8) >= 0)
        {
            if (name.EndsWith("_bossencounter_ambush", StringComparison.Ordinal)) return "ambush";
            if (name.EndsWith("_bossencounter_stand", StringComparison.Ordinal)) return "stand";
            return "battle";
        }
        if (data.IndexOf("Boss_00.CheckDeadOrRetreat"u8) >= 0 && data.IndexOf("Boss_00.CheckGroggy"u8) >= 0)
            return "captain";
        return data.IndexOf("condition_AI_BossPhase"u8) >= 0 && BossPhase.IsMatch(Encoding.Latin1.GetString(script)) ? "battle" : null;
    }

    static void Read(byte[] bytes, int layer, GameArchive[] archives, Dictionary<uint, ClientRecord> characters,
        HashSet<uint> baseKeys, Dictionary<string, Point> result)
    {
        // A named record has two length-prefixed strings: name and relative
        // path ending in that name. Validate both, the transform, the bounds
        // list and the actor reference before opening its .pastage metadata.
        ReadOnlySpan<byte> data = bytes;
        for (int offset = 4; offset < data.Length;)
        {
            int next = data[offset..].IndexOf("stageseq/"u8);
            if (next < 0) break;
            int start = offset + next;
            offset = start + 9;
            uint length = U32(data, start - 4);
            if (length is < 12 or > 1024 || length > data.Length - start) continue;
            var path = data.Slice(start, (int)length);
            var code = path[(path.LastIndexOf((byte)'/') + 1)..];
            int nameStart = start - 4 - code.Length;
            if (code.Length < 3 || nameStart < 4 || U32(data, nameStart - 4) != code.Length ||
                !data.Slice(nameStart, code.Length).SequenceEqual(code)) continue;
            var body = data[(start + path.Length)..];
            if (body.Length < 132) continue;
            uint bounds = U32(body, 128);
            if (bounds is 0 or > 128) continue;
            int actors = 132 + 24 * (int)bounds;
            if (body.Length - actors < 12) continue;
            uint count = U32(body, actors), actor = U32(body, actors + 4), refId = U32(body, actors + 8);
            if (count is 0 or > 256 || count * 8 > body.Length - actors - 4 ||
                (refId & 0xff000000) != 0x20000000 || !characters.ContainsKey(actor)) continue;
            float x = BinaryPrimitives.ReadSingleLittleEndian(body);
            float y = BinaryPrimitives.ReadSingleLittleEndian(body[4..]);
            float z = BinaryPrimitives.ReadSingleLittleEndian(body[8..]);
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z) || (x == 0 && z == 0) ||
                x < -14830 || x >= 6770 || z <= -16660 || z > 4940) continue;
            string stage = Encoding.UTF8.GetString(code);
            if (stage.StartsWith("bgm_", StringComparison.Ordinal) ||
                path.StartsWith("stageseq/memory"u8) || path.StartsWith("stageseq/contents/"u8)) continue;
            string file = "sequencer/binary__/" + Encoding.UTF8.GetString(path) + ".pastage";
            int owner = Array.FindLastIndex(archives, a => a.Index.Entries.ContainsKey(file));
            if (owner < 0) continue;
            var kind = Kind(stage, archives[owner].Extract(file));
            if (kind is null) continue;
            bool dlc = layer > 0 || owner > 0 || !baseKeys.Contains(actor);
            if (!dlc && (x < -13550 || x >= -1550 || z <= -7700 || z > 4300)) continue;
            result[stage] = new(x, y, z, actor, characters[actor].Name, kind, dlc);
        }
    }

    internal static Dictionary<string, Point> Build(GameFiles game, Dictionary<uint, ClientRecord> characters)
    {
        var result = new Dictionary<string, Point>();
        try
        {
            var archives = game.Layers("0014").ToArray();
            var baseKeys = game.Dlcs.Length == 0 ? characters.Keys.ToHashSet() :
                ClientTables.Records(game.Tables("characterinfo").Take(1)).Keys.ToHashSet();
            for (int i = 0; i < archives.Length; ++i)
                if (archives[i].Index.Entries.ContainsKey(Header))
                    Read(archives[i].Extract(Header), i, archives, characters, baseKeys, result);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException
            or UnauthorizedAccessException or ArgumentException or OverflowException)
        {
            Console.Error.WriteLine($"Optional boss encounters unavailable: {e.Message}");
        }
        return result;
    }
}
