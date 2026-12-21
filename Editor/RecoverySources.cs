using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using CDSE.Core.Saves;

namespace Pywel;

// Resolve a comparison ID only against the list for the currently open save.
// A backup or another playthrough is evidence for comparison, never a write target.
internal static class RecoverySources
{
    internal sealed record Source(string Id, string Kind, string Slot, string Date, [property: JsonIgnore] string Path);

    static string FileDate(DateTime date) => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
    static bool Plain(FileSystemInfo entry) => entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) == 0;

    // Keep the set of account slots aligned with the editor's slot picker.
    static readonly string[] SlotNames = Enumerable.Range(0, 3).Concat(Enumerable.Range(100, 9))
        .Select(id => "slot" + id.ToString(CultureInfo.InvariantCulture)).ToArray();

    static Source? Describe(string path, string kind, string slot)
    {
        var main = new FileInfo(path);
        var dir = main.Directory!;
        var lobby = new FileInfo(Path.Combine(dir.FullName, "lobby.save"));
        // Do not follow junctions into unrelated save profiles or backup directories.
        for (var parent = dir; parent != null; parent = parent.Parent)
            if (!Plain(parent)) return null;
        if (!Plain(main) || (lobby.Exists || kind == "reward") && !Plain(lobby)) return null;
        if (kind == "reward")
        {
            var manifest = new FileInfo(Path.Combine(dir.FullName, "pair.rg"));
            if (!Plain(manifest) || manifest.Length != 64) return null;
        }

        // Skip truncated slots and fingerprint the container header without decompressing
        // every backup. A rotating slot can keep its displayed time after replacement.
        Span<byte> header = stackalloc byte[128];
        using (var stream = main.OpenRead())
        {
            stream.ReadExactly(header);
            SaveContainer.CheckHeader(header, stream.Length);
        }
        string stamp = FormattableString.Invariant($"{main.FullName.ToLowerInvariant()}|{main.LastWriteTimeUtc.Ticks}|{main.Length}|{Convert.ToHexString(header)}");
        if (lobby.Exists) stamp += FormattableString.Invariant($"|{lobby.LastWriteTimeUtc.Ticks}|{lobby.Length}");
        string id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp)))[..32];
        return new(id, kind, slot, SlotMetadata.Beside(path).GameDate ?? FileDate(main.LastWriteTime), main.FullName);
    }

    internal static Source[] List(Slot current)
    {
        var rows = new List<Source>();
        void Add(string dir, string kind, string slot)
        {
            try
            {
                if (Describe(Path.Combine(dir, "save.save"), kind, slot) is { } source) rows.Add(source);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
        }

        try
        {
            // Backups() restricts both Pywel and Reward Guard snapshots to this exact slot.
            foreach (string folder in current.Backups())
            {
                Add(folder, folder.EndsWith("_reward", StringComparison.OrdinalIgnoreCase) ? "reward" : "backup", current.Folder);
                if (rows.Count >= 32) break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        var file = new FileInfo(current.FileName);
        var profile = file.Directory?.Parent;
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pearl Abyss", "CD", "save");
        // Opening a standalone file or an exported copy must not scan sibling folders.
        if (profile?.Parent != null && profile.Parent.FullName.Equals(root, StringComparison.OrdinalIgnoreCase) &&
            file.Name.Equals("save.save", StringComparison.OrdinalIgnoreCase) &&
            SlotNames.Contains(current.Folder, StringComparer.OrdinalIgnoreCase) &&
            Plain(profile) && Plain(file.Directory!) && Plain(file))
        {
            foreach (string name in SlotNames)
                if (!name.Equals(current.Folder, StringComparison.OrdinalIgnoreCase))
                    Add(Path.Combine(profile.FullName, name), "slot", name);
        }
        string date = SlotMetadata.Read(current.Lobby).GameDate ?? FileDate(file.LastWriteTime);
        return rows.OrderBy(s => string.CompareOrdinal(s.Date, date) > 0)
            .ThenByDescending(s => s.Date, StringComparer.Ordinal).ThenBy(s => s.Kind == "slot").ToArray();
    }

    internal static SaveDocument Load(Source source)
    {
        void Check()
        {
            if (Describe(source.Path, source.Kind, source.Slot) != source)
                throw new IOException(Lang.Pick("对照存档已变化，请重新扫描。", "The comparison save changed. Scan again."));
        }
        Check();
        var file = SaveContainer.ReadFile(source.Path);
        if (source.Kind == "reward")
        {
            string dir = Path.GetDirectoryName(source.Path)!;
            RewardGuard.Verify(dir, file, SaveContainer.ReadFile(Path.Combine(dir, "lobby.save")));
        }
        var doc = new SaveDocument(source.Path, file, SaveContainer.Decode(file).Blob);
        if (!doc.Layout.Blocks.Any(b => b.Name == "InventorySaveData"))
            throw new InvalidDataException(Lang.Pick("对照存档缺少物品记录。", "Missing inventory in comparison save."));
        Check();
        return doc;
    }
}
