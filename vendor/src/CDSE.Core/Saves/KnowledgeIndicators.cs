namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    internal HashSet<uint> ReadKnowledgeIndicators() => Indicators(blob, Layout);

    static HashSet<uint> Indicators(byte[] raw, ParcLayout layout)
    {
        var list = SaveRecords.Read(raw, layout, "KnowledgeSaveData").Fields.Named("_list");
        return list.Elements("KnowledgeElementSaveData")
            .Where(r => r.ChildFields.FirstOrDefault(f => f.Name == "_isNewMark") is
                { Present: true, MetaKind: 0, MetaSize: 1, TypeName: "bool" } flag && flag.Scalar(raw, "bool", 1) == 1)
            .Select(row => (uint)row.ChildFields.Named("_key").Scalar(raw, "KnowledgeKey", 4)).ToHashSet();
    }

    // Seen entries normally omit the optional flag entirely. Only edit the
    // marker on existing, learned journal records. No level or source changes.
    internal void SetKnowledgeIndicators(uint[] keys, bool unread)
    {
        const string block = "KnowledgeSaveData", row = "KnowledgeElementSaveData";
        var type = Layout.Types[Layout.TypeIndex(row)];
        if (!type.Is(("_key", "KnowledgeKey", 0, 4), ("_level", "TLevel", 0, 4),
            ("_learnedFieldTime", "uint64", 0, 8), ("_isNewMark", "bool", 0, 1)))
            throw new InvalidDataException("Unsupported knowledge indicator schema.");
        var journal = SaveRecords.Read(blob, Layout, block);
        var before = KnowledgeLevels(blob, journal);
        if (keys.Any(k => !VisibleJournalEntry(k) || before.GetValueOrDefault(k) == 0))
            throw new InvalidDataException("Only learned journal entries support new-entry indicators.");
        var expected = Indicators(blob, Layout);
        var changes = keys.Where(k => unread ? expected.Add(k) : expected.Remove(k)).ToDictionary(k => k,
            _ => new Dictionary<string, ScalarValue> { ["_isNewMark"] = unread ? new("bool", 1, 1) : ScalarValue.Remove });
        if (changes.Count == 0) return;
        var candidate = RecordLists.Rewrite(blob, Layout, EditBuffer, new ListEdit(journal.Fields.Named("_list"), row, "_key", changes));
        Transact(candidate, [block], (layout, items) =>
        {
            var levels = KnowledgeLevels(candidate, SaveRecords.Read(candidate, layout, block));
            if (!Indicators(candidate, layout).SetEquals(expected) || levels.Count != before.Count ||
                levels.Any(p => !before.TryGetValue(p.Key, out var old) || old != p.Value))
                throw new InvalidDataException("Knowledge indicator verification failed.");
        });
    }
}
