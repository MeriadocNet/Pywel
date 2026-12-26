namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    // The game keeps transient hint history separately from Play Guide unlocks.
    const string TipBlock = "ContentsMiscSaveData", TipRow = "ExecutedGameAdviceInfoKeySaveData";

    static uint[] TipHistory(byte[] raw, ParcLayout layout, out SaveField list)
    {
        list = SaveRecords.Read(raw, layout, TipBlock).Fields.Named("_executedGameAdviceInfoKeyList");
        if (list.MetaKind != 6 || list.TypeName != "ReflectObject" ||
            !list.Present && (list.EndOffset - list.StartOffset != 1 || raw[list.StartOffset] != 1))
            throw new InvalidDataException("Unsupported game advice history.");
        return list.Elements(TipRow).Select(row => checked((uint)row.ChildFields.Named("_key")
            .Scalar(raw, "GameAdviceInfoKey", 4))).ToArray();
    }

    internal uint[] ReadTipHistory() => TipHistory(blob, Layout, out _);

    internal void SetTipHistory(uint[] keys, bool shown)
    {
        var before = TipHistory(blob, Layout, out var field);
        var existing = before.ToHashSet();
        var selected = keys.ToHashSet();
        uint[] after = shown ? [.. before, .. keys.Where(existing.Add)] : before.Where(k => !selected.Contains(k)).ToArray();
        if (before.SequenceEqual(after)) return;

        int index = Layout.TypeIndex(TipRow);
        var type = Layout.Types[index];
        if (!type.Is(("_key", "GameAdviceInfoKey", 0, 4)))
            throw new InvalidDataException("Unsupported game advice row.");
        byte[] Encode(uint[] values, int start) => RecordLists.ListBytes(start, type, index,
            values.Select(k => new Dictionary<string, ReadOnlyMemory<byte>> { ["_key"] = BitConverter.GetBytes(k) }));
        if (field.Present && !Encode(before, field.StartOffset).AsSpan()
                .SequenceEqual(blob.AsSpan(field.StartOffset, field.EndOffset - field.StartOffset)))
            throw new InvalidDataException("Game advice history does not round-trip.");

        int mask = Layout.Blocks.Single(b => b.Name == TipBlock).Offset + 2 + field.FieldIndex / 8;
        int bit = 1 << (field.FieldIndex % 8);
        byte presence = (byte)(after.Length == 0 ? blob[mask] & ~bit : blob[mask] | bit);
        var candidate = RecordLists.RewriteRegions(blob, EditBuffer, [
            (mask, mask + 1, _ => [presence]),
            (field.StartOffset, field.EndOffset, start => after.Length == 0 ? [1] : Encode(after, start))
        ]);
        Transact(candidate, [TipBlock], (layout, items) =>
        {
            if (!TipHistory(candidate, layout, out _).SequenceEqual(after))
                throw new InvalidDataException("Game advice history verification failed.");
        });
    }
}
