using System.Buffers.Binary;
using CDSE.Core.Catalogs;

// Research lives inside faction nodes. References are identified by both
// localized members, their owner, the node key and the knowledge condition.
internal static class ResearchCatalog
{
    internal record Project(uint Key, uint Id, uint Parent, uint[] Clues, string Description, string DescriptionEn);
    internal record Institute(uint Location, Project[] Projects);

    public static Dictionary<uint, Institute> Read(Dictionary<uint, ClientRecord> nodes,
        Dictionary<uint, string> knowledge, Dictionary<string, string> zh, Dictionary<string, string> en,
        Func<string, string> clean)
    {
        Dictionary<uint, Institute> result = [];
        foreach (var (node, record) in nodes)
        {
            var bytes = record.Bytes;
            uint U(int i) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.Span[i..]);
            // Two identical research keys precede a pair of name/description references.
            const uint first = 0x1900210, stride = 0x40000;
            var rows = new List<(int Start, int Conditions, string Title, string Detail)>();
            for (int i = record.Prefix + 4; i + 34 < bytes.Length; i++)
            {
                if (bytes.Span[i+8] != 0x21 || U(i) == 0 || U(i) != U(i+4)) continue;
                uint member = first + (uint)rows.Count * stride;
                if (U(i+9) != member) continue;
                var r = new ClientReader(bytes, i + 8);
                uint owner = U(i+13);
                string title = r.Reference(0x21, member, owner);
                string detail = r.Reference(0x21, member + 0x1900000, owner);
                r.Take(8);
                // Cloudcart research names the nearby airfield, not the host institute.
                if (!nodes.ContainsKey(r.U32())) throw new InvalidDataException("Unknown research site.");
                rows.Add((i, r.Position, title, detail));
            }
            if (rows.Count == 0) continue;
            if (U(rows[0].Start-4) != rows.Count) throw new InvalidDataException("Unsupported research list.");
            List<Project> projects = [];
            uint location = 0;
            for (int n = 0; n < rows.Count; n++)
            {
                var row = rows[n];
                int end = n+1 < rows.Count ? rows[n+1].Start : bytes.Length;
                List<uint> keys = [];
                // Only literal KnowledgeKey conditions (opcode 0x24, level 1).
                for (int i = row.Conditions+3; i+12 <= end; i++)
                    if (bytes.Span[i-3] == 3 && bytes.Span[i-2] == 0x24 && bytes.Span[i-1] == 0 &&
                        U(i+4) == 1 && knowledge.ContainsKey(U(i)) && !keys.Contains(U(i)))
                        keys.Add(U(i));
                uint key = keys.Single(k => knowledge[k] == clean(zh[row.Title]));
                if (keys.Count < 2 || key == keys[0] || projects.Any(p => p.Key == key) ||
                    (n > 0 && !projects.Any(p => p.Key == keys[0])))
                    throw new InvalidDataException("Unknown research prerequisite.");
                if (n == 0) location = keys[0];
                projects.Add(new(key, U(row.Start), n == 0 ? 0 : keys[0],
                    keys.Skip(1).TakeWhile(k => k != key).ToArray(),
                    clean(zh.GetValueOrDefault(row.Detail, "")), clean(en.GetValueOrDefault(row.Detail, ""))));
            }
            result.Add(node, new(location, projects.ToArray()));
        }
        if (result.Count == 0) throw new InvalidDataException("No research trees found.");
        return result;
    }
}
