using System.Buffers.Binary;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    private const string GuideBlock = "PlayGuideSaveData";

    private static uint[] PlayGuides(byte[] raw, ParcLayout layout, out SaveField field)
    {
        field = SaveRecords.Read(raw, layout, GuideBlock).Fields.Named("_playGuideKeyList");
        if (field is not { MetaKind: 3, MetaSize: 4, TypeName: "GameAdviceInfoKey" })
            throw new InvalidDataException("Unsupported Play Guide list.");
        int start = field.StartOffset, length = field.EndOffset - start;
        if (!field.Present && length == 1 && raw[start] == 1) return [];
        if (!field.Present || length < 5 || raw[start] != 0) throw new InvalidDataException("Invalid Play Guide header.");
        int count = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(start + 1));
        if (count < 0 || 5 + 4L * count != length) throw new InvalidDataException("Invalid Play Guide length.");
        return Enumerable.Range(0, count).Select(i => BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(start + 5 + i * 4))).ToArray();
    }

    public uint[] ReadPlayGuides() => PlayGuides(blob, Layout, out _);

    // The journal and the record of tips already shown are independent lists.
    // Preserve the order and contents of any entries unknown to this build.
    internal void SetPlayGuides(uint[] keys, bool register)
    {
        var before = PlayGuides(blob, Layout, out var f);
        var existing = before.ToHashSet();
        var selected = keys.ToHashSet();
        uint[] after = register ? [.. before, .. keys.Where(existing.Add)] : before.Where(k => !selected.Contains(k)).ToArray();
        if (before.SequenceEqual(after)) return;
        int at = Layout.Blocks.Single(b => b.Name == GuideBlock).Offset + 2 + f.FieldIndex / 8;
        int bit = 1 << (f.FieldIndex % 8);
        byte presence = (byte)(after.Length == 0 ? blob[at] & ~bit : blob[at] | bit);
        byte[] candidate = RecordLists.RewriteRegions(blob, EditBuffer, [
            (at, at + 1, _ => [presence]),
            (f.StartOffset, f.EndOffset, _ => after.Length == 0 ? [1] : RecordLists.ArrayBytes(after))
        ]);
        Transact(candidate, [GuideBlock], (layout, items) =>
        {
            if (!PlayGuides(candidate, layout, out _).SequenceEqual(after))
                throw new InvalidDataException("Play Guide verification failed.");
        });
    }
}
