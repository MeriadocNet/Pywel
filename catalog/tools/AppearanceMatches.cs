using System.Buffers.Binary;
using System.Xml;
using System.Xml.Linq;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

// Visual references only. A shared prefab is not evidence of an owned item.
internal static class AppearanceMatches
{
    static string? Part(string type) => type switch
    {
        "Upperbody" => "_ub_",
        "Cloak" => "_cloak_",
        "Helm" => "_hel_",
        "Foot" => "_foot_",
        "Hand" => "_hand_",
        _ => null
    };

    static uint U32(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadUInt32LittleEndian(b);

    static void IndexItem(uint key, ReadOnlySpan<byte> tail, string part, Dictionary<uint, string> names,
        Dictionary<(string model, string prefab), uint> index)
    {
        // A worn model variant has unit scale, one prefab, two zero fields,
        // a counted model list and the same final marker as PlayerSlots.Models.
        ReadOnlySpan<byte> header = [0,0,128,63, 0,0,128,63, 0,0,128,63, 1,0,0,0];
        while (tail.IndexOf(header) is int at and >= 0)
        {
            tail = tail[(at + header.Length)..];
            if (tail.Length < 24 || !names.TryGetValue(U32(tail), out string? prefab)
                || !prefab.Contains(part, StringComparison.Ordinal)
                || U32(tail[4..]) != 0 || U32(tail[8..]) != 0) continue;
            uint count = U32(tail[12..]);
            if (count is 0 or > 16 || tail.Length < 20 + 4 * count) continue;
            var tags = tail.Slice(16, 4 * (int)count);
            if (U32(tail[(16 + tags.Length)..]) != 0xeac5e173) continue;
            int i = 0;
            while (i < tags.Length && names.ContainsKey(U32(tags[i..]))) i += 4;
            if (i != tags.Length) continue;
            for (i = 0; i < tags.Length; i += 4)
            {
                var pair = (names[U32(tags[i..])], prefab);
                // Two item IDs with this exact model/prefab pair are ambiguous.
                if (!index.TryAdd(pair, key) && index[pair] != key) index[pair] = 0;
            }
        }
    }

    static string[] Armor(GameArchive archive, string path)
    {
        using var stream = new MemoryStream(archive.Extract(path));
        using var xml = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1024 * 1024
        });
        var root = XDocument.Load(xml).Root;
        if (root?.Name != "Appearance" || root.Elements("Armor").Count() != 1) return [];
        var armor = root.Element("Armor")!;
        if (armor.HasAttributes) return [];
        // Skip Preview-only entries and any randomized or unfamiliar variants.
        return armor.Elements("Prefab")
            .Where(p => !p.HasElements && p.Attributes().Count() == 1 && p.Attribute("Name") != null)
            .Select(p => p.Attribute("Name")!.Value.ToLowerInvariant()).Distinct().ToArray();
    }

    internal static Dictionary<uint, uint[]> Build(GameFiles game, Dictionary<uint, ClientRecord> characters,
        Dictionary<uint, ClientRecord> items, Dictionary<uint, string> names)
    {
        var result = new Dictionary<uint, uint[]>();
        try
        {
            var archives = game.Layers("0009").Reverse().ToArray();
            var types = ClientTables.Records(game.Tables("equiptypeinfo"));
            var equipment = new HashSet<uint>();
            var parts = new Dictionary<uint, string>();
            var index = new Dictionary<(string model, string prefab), uint>();
            foreach (var (key, row) in items)
            {
                uint type = ClientTables.ItemU32(row, ClientTables.ItemEquipType);
                if (type == 0) continue;
                equipment.Add(key);
                if (!types.TryGetValue(type, out var def) || Part(def.Name) is not { } part) continue;
                parts[key] = part;
                IndexItem(key, row.Bytes.Span[ClientTables.Item(key, row).End..], part, names, index);
            }

            var cache = new Dictionary<string, string[]>();
            foreach (var (key, row) in characters)
            {
                try
                {
                    var (model, path, fixedItems) = CharacterGear.Read(row, names, equipment);
                    if (model.Length == 0 || !path.StartsWith("character/appearance/", StringComparison.Ordinal)
                        || !path.EndsWith(".app_xml", StringComparison.Ordinal)) continue;
                    if (!cache.TryGetValue(path, out var prefabs))
                    {
                        var source = archives.FirstOrDefault(a => a.Index.Entries.ContainsKey(path));
                        cache[path] = [];
                        if (source == null) continue;
                        cache[path] = prefabs = Armor(source, path);
                    }
                    var matches = new List<uint>();
                    foreach (string prefab in prefabs)
                    {
                        if (!index.TryGetValue((model, prefab), out uint item) || item == 0) continue;
                        string part = parts[item];
                        if (fixedItems.Any(i => parts.GetValueOrDefault(i) == part)) continue;
                        if (prefabs.Count(p => p.Contains(part, StringComparison.Ordinal)) != 1) continue;
                        matches.Add(item);
                    }
                    if (matches.Count != 0) result[key] = matches.ToArray();
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException or XmlException
                    or NotSupportedException or UnauthorizedAccessException or ArgumentException or OverflowException)
                {
                    // A damaged or unsupported appearance must not hide other NPCs.
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            Console.Error.WriteLine($"Optional character appearance hints unavailable: {ex.Message}");
        }
        return result;
    }
}
