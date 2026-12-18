using System.Buffers.Binary;
using System.Text.Json;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static class Strongholds
{
    const string Block = "FactionSaveData";
    const uint Greymanes = 1000000;

    sealed record Occupation(uint key, uint faction, uint knowledge, byte subtype, uint[] allies);
    sealed record Place(uint knowledge, bool ruin, Occupation? occupation);
    internal sealed record Choice(uint value, string label);
    internal sealed record Row(uint key, uint knowledge, string name, bool ruin, bool discovered,
        bool occupied, string enemy, Choice[] events, uint eventKey);
    internal sealed record View(Row[] rows);

    static InvalidDataException Invalid() => new(Pick("据点记录与游戏目录不匹配，请更新本地目录并重新打开存档。",
        "The stronghold record does not match the game catalog. Refresh local data and reopen the save."));

    static Dictionary<uint, T> Load<T>(string home, string name)
    {
        using var stream = File.OpenRead(Path.Combine(home, "catalog", name + ".json"));
        return JsonSerializer.Deserialize<Dictionary<uint, T>>(stream) ?? throw Invalid();
    }

    static Dictionary<uint, SaveField> Records(byte[] raw, ParcLayout layout)
    {
        if (!layout.Blocks.Any(b => b.Name == Block)) return [];
        var list = SaveRecords.Read(raw, layout, Block).Fields.Named("_factionNodeElementSaveDataList");
        // Despite its name, _ownerFactionKey stores the node key here.
        return list.Elements("FactionNodeElementSaveData").ToDictionary(row =>
            (uint)row.ChildFields.Named("_ownerFactionKey").Scalar(raw, "FactionNodeKey", 4));
    }

    static uint Number(byte[] raw, SaveField row, string name, string type, int size)
    {
        var field = row.ChildFields.Named(name);
        if (field.TypeName != type || field.MetaSize != size || field.MetaKind is not (0 or 2)) throw Invalid();
        return field.Present ? (uint)field.Scalar(raw, type, size) : 0;
    }

    // Require an exact initial blockade or the game's liberated representation.
    // Leave timed recaptures and player-triggered events under game control.
    static bool Matches(byte[] raw, SaveField row, uint key, Occupation? ev)
    {
        bool occupied = ev != null;
        var allies = row.ChildFields.Named("_subBlockadingFactionKeyList");
        if (allies is not { TypeName: "FactionKey", MetaKind: 3, MetaSize: 4 }) return false;
        byte[] expected = ev?.allies is { Length: > 0 } list ? RecordLists.ArrayBytes(list) : [1];
        return row.ChildFields.Named("_factionState").Present && row.ChildFields.Named("_blockSubType").Present &&
            Number(raw, row, "_factionState", "FactionNodeStateType", 1) == (occupied ? 0u : 2u) &&
            Number(raw, row, "_blockadingFactionKey", "FactionKey", 4) == (ev?.faction ?? Greymanes) &&
            Number(raw, row, "_blockadingNodeKey", "FactionNodeKey", 4) == (occupied ? key : 0) &&
            Number(raw, row, "_isBlock", "bool", 1) == (occupied ? 1u : 0u) &&
            Number(raw, row, "_blockSubType", "FactionBlockSubType", 1) == (ev?.subtype ?? 1) &&
            Number(raw, row, "_blockEventKey", "uint32", 4) == (ev?.key ?? 0) &&
            Number(raw, row, "_isBlockByPlayer", "bool", 1) == 0 &&
            Number(raw, row, "_useBlockDay", "bool", 1) == 0 &&
            Number(raw, row, "_blockEndDay", "uint32", 4) == 0 &&
            Number(raw, row, "_isProtected", "bool", 1) == 0 &&
            raw.AsSpan(allies.StartOffset, allies.EndOffset - allies.StartOffset).SequenceEqual(expected);
    }

    static bool Compatible(byte[] raw, SaveField row, uint key, Occupation ev) =>
        ev.key > 0 && ev.faction > 0 && ev.faction != Greymanes && ev.allies != null && ev.subtype <= 3 &&
        Matches(raw, row, key, Number(raw, row, "_isBlock", "bool", 1) == 1 ? ev : null);

    static bool Supported(Place place) => place is not null && KnowledgeCatalog.Shared.LevelCounts.ContainsKey(place.knowledge) &&
        !(DlcContent.Hidden && DlcContent.Shared.Knowledge.Contains(place.knowledge));

    public static View Read(SaveDocument d, string home)
    {
        var places = Load<Place>(home, "strongholds");
        var names = Load<string>(home, Pick("knowledge", "knowledge-en"));
        var known = d.ReadKnowledge();
        List<Row> rows = [];
        foreach (var (key, record) in Records(d.blob, d.Layout))
        {
            if (!places.TryGetValue(key, out var place) || !Supported(place)) continue;
            string name = names.GetValueOrDefault(place.knowledge) ?? $"#{key}";
            var ev = place.occupation;
            string enemy = ev == null ? "" : names.GetValueOrDefault(ev.knowledge) ?? $"#{ev.faction}";
            Choice[] events = ev != null && Compatible(d.blob, record, key, ev) ? [new(ev.key, enemy)] : [];
            rows.Add(new(key, place.knowledge, name, place.ruin, known.GetValueOrDefault(place.knowledge) > 0,
                Number(d.blob, record, "_isBlock", "bool", 1) == 1, enemy, events,
                Number(d.blob, record, "_blockEventKey", "uint32", 4)));
        }
        return new([.. rows]);
    }

    public static void Apply(SaveDocument d, string home, JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object ||
            !a.TryGetProperty("key", out var k) || k.ValueKind != JsonValueKind.Number || !k.TryGetUInt32(out uint key) ||
            !a.TryGetProperty("value", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetUInt32(out uint value) ||
            !a.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String ||
            !Load<Place>(home, "strongholds").TryGetValue(key, out var place) || !Supported(place) ||
            !Records(d.blob, d.Layout).TryGetValue(key, out var row)) throw Invalid();
        if (kind.GetString() == "discover" && value <= 1)
        {
            // Some places are hidden from the journal tree but do have native
            // knowledge and level records. Only accept places in the current catalog.
            if ((d.ReadKnowledge().GetValueOrDefault(place.knowledge) > 0) == (value == 1)) return;
            d.EditKnowledgeKeys([place.knowledge], value == 1 ? KnowledgeAction.Learn : KnowledgeAction.Unlearn, 1);
            return;
        }
        if (kind.GetString() != "occupation" || place.occupation is not { } ev ||
            value != 0 && value != ev.key || !Compatible(d.blob, row, key, ev))
            throw new InvalidDataException(Pick("无法为该据点设置此占领事件。", "This occupation event is unavailable for the selected site."));
        if (Number(d.blob, row, "_blockEventKey", "uint32", 4) == value) return;
        SetOccupation(d, row, key, value == 0 ? null : ev);
    }

    static void SetOccupation(SaveDocument d, SaveField row, uint key, Occupation? ev)
    {
        // Replace just the changing fields and the row mask. The existing
        // conqueror, quest progress, worker lists and nested records stay intact.
        bool occupied = ev != null;
        int offset = row.StartOffset + 2;
        byte[] mask = d.blob.AsSpan(offset, row.ChildMaskByteCount).ToArray();
        List<(int Start, int End, byte[] Value)> edits = [(offset, offset + mask.Length, mask)];
        void Set(string name, byte[]? data)
        {
            var f = row.ChildFields.Named(name);
            int index = f.FieldIndex, bit = 1 << (index % 8);
            mask[index / 8] = (byte)(data != null ? mask[index / 8] | bit : mask[index / 8] & ~bit);
            if (!f.Present && data == null) return;
            // Absent scalars share their insertion point with the next field.
            byte[] bytes = data ?? (f.MetaKind == 3 ? [1] : []);
            var previous = edits[^1];
            if (f.StartOffset == previous.End)
                edits[^1] = (previous.Start, f.EndOffset, [.. previous.Value, .. bytes]);
            else edits.Add((f.StartOffset, f.EndOffset, bytes));
        }
        static byte[] Encode(uint n)
        {
            byte[] bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, n);
            return bytes;
        }
        Set("_factionState", [(byte)(occupied ? 0 : 2)]);
        Set("_blockadingFactionKey", Encode(ev?.faction ?? Greymanes));
        Set("_blockadingNodeKey", occupied ? Encode(key) : null);
        Set("_isBlock", occupied ? [1] : null);
        Set("_blockSubType", [ev?.subtype ?? 1]);
        Set("_blockEventKey", ev == null ? null : Encode(ev.key));
        Set("_subBlockadingFactionKeyList", ev?.allies is { Length: > 0 } list ? RecordLists.ArrayBytes(list) : null);
        byte[] candidate = RecordLists.Relocate(d.blob, edits, n => new byte[n]);
        d.Transact(candidate, [Block], (layout, _) =>
        {
            if (!Records(candidate, layout).TryGetValue(key, out var updated) || !Matches(candidate, updated, key, ev)) throw Invalid();
        });
    }
}
