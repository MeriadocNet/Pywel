using System.Buffers.Binary;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    // Unlike a field gauge, the topics belong to a CharacterKey. A zero
    // occupies a real empty slot. Preserve it and the game's refresh time.
    internal sealed record TopicRow(uint Key, uint[] Keys, int Start, bool Supported);

    internal IReadOnlyList<TopicRow> ReadTopics()
    {
        if (!Layout.Blocks.Any(b => b.Name == FriendRoot)) return [];
        var field = SaveRecords.Read(blob, Layout, FriendRoot).Fields.FirstOrDefault(f => f.Name == "_shareKnowledgeDataList");
        if (field is not { Present: true, MetaKind: 6 }) return [];
        List<TopicRow> result = [];
        var seen = new HashSet<uint>();
        var duplicate = new HashSet<uint>();
        foreach (var row in field.ListElements)
        {
            if (row.ChildTypeName != "ShareKnowledgeSaveData" ||
                row.ChildFields.FirstOrDefault(f => f.Name == "_characterKey") is not
                    { Present: true, TypeName: "CharacterKey", MetaKind: 0, MetaSize: 4 } id ||
                row.ChildFields.FirstOrDefault(f => f.Name == "_knowledgeKeyList") is not
                    { Present: true, TypeName: "KnowledgeKey", MetaKind: 3, MetaSize: 4 } list) continue;
            uint key = (uint)id.Scalar(blob, "CharacterKey", 4);
            if (!seen.Add(key)) duplicate.Add(key);
            int start = list.StartOffset;
            if (list.EndOffset - start < 5 || blob[start] != 0) continue;
            int n = BinaryPrimitives.ReadInt32LittleEndian(blob.AsSpan(start + 1, 4));
            if (n is <= 0 or > 256 || list.EndOffset - start != 5L + 4L * n) continue;
            uint[] topics = Enumerable.Range(0, n)
                .Select(i => BinaryPrimitives.ReadUInt32LittleEndian(blob.AsSpan(start + 5 + i * 4, 4))).ToArray();
            var used = topics.Where(k => k != 0).ToArray();
            bool supported = n == 16 && used.Distinct().Count() == used.Length &&
                row.ChildFields.Any(f => f.Name == "_refreshFieldTime" && f.TypeName == "uint64" && f.MetaSize == 8) &&
                SavedGameVersion(blob, Layout) is >= 0x020700 and <= 0x020703;
            result.Add(new(key, topics, start + 5, supported));
        }
        return result.Where(row => !duplicate.Contains(row.Key)).ToArray();
    }

    internal static bool VisibleJournalEntry(uint id) => KnowledgeCatalog.Shared.ItemPaths.ContainsKey(id) &&
        (!DlcContent.Hidden || !DlcContent.Shared.Knowledge.Contains(id));

    internal void ReplaceTopic(uint key, int slot, uint previous, uint replacement)
    {
        DlcContent.Refuse(DlcContent.Shared.Characters.Contains(key));
        var row = ReadTopics().SingleOrDefault(r => r.Key == key);
        if (row == null || !row.Supported || key is 0 or 1 or 4 or 6 ||
            slot < 0 || slot >= row.Keys.Length || row.Keys[slot] != previous ||
            !VisibleJournalEntry(previous) || !VisibleJournalEntry(replacement) || row.Keys.Contains(replacement))
            throw InvalidData();
        Edit([CreatePatch(row.Start + slot * 4, BitConverter.GetBytes(replacement))]);
    }
}
