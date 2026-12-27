using System.Diagnostics;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Pywel;

/// <summary>Read-only discovery. A launcher hint by itself never identifies an installation.</summary>
internal static class GameLocator
{
    const string SteamId = "3321460";
    const string Executable = "CrimsonDesert.exe";
    const int MaxManifest = 4 * 1024 * 1024;
    static readonly string[] Names = ["Crimson Desert", "CrimsonDesert", "Crimson Desert Enhanced"];
    static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
    internal enum Origin { Current, Running, Steam, Epic, Registry, Folder }
    internal sealed record Location(string Path, Origin Source, bool Dlc);
    internal sealed record Sources(string[] Steam, string[] Registered, string[] Drives,
        string? Epic = null, string[]? Running = null);

    static bool Unavailable(Exception ex) => ex is IOException or UnauthorizedAccessException
        or ArgumentException or SecurityException or NotSupportedException;

    static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            path = path.Trim().Trim('"');
            return Path.IsPathFullyQualified(path) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) : null;
        }
        catch (Exception ex) when (Unavailable(ex)) { return null; }
    }

    public static bool Same(string? a, string? b) =>
        Normalize(a) is { } first && IgnoreCase.Equals(first, Normalize(b));

    static bool HasFile(string root, string relative)
    {
        try { return new FileInfo(Path.Combine(root, relative)) is { Exists: true, Length: > 0 }; }
        catch (Exception ex) when (Unavailable(ex)) { return false; }
    }

    public static string? Validate(string? path)
    {
        var root = Normalize(path);
        if (root == null) return null;
        string leaf = Path.GetFileName(root);
        if (IgnoreCase.Equals(leaf, "bin64") || IgnoreCase.Equals(leaf, "0008"))
            root = Path.GetDirectoryName(root);
        return root != null && HasFile(root, "0008/0.pamt") && HasFile(root, "bin64/" + Executable) ? root : null;
    }

    // The Steam library list may contain both old numbered entries and new nested "path" entries.
    // Match quoted key/value pairs only; never treat a library's app-size list as directories.
    static readonly Regex Pairs = new(
        @"//[^\r\n]*|""(?<key>[^""\r\n]+)""\s+""(?<value>(?:\\.|[^""\\\r\n])*)""",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    static string? ReadManifest(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length is <= 0 or > MaxManifest) return null;
            var bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
            return Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
        }
        catch (Exception ex) when (Unavailable(ex)) { return null; }
    }

    static IEnumerable<(string Key, string Value)> Entries(string path)
    {
        if (ReadManifest(path) is not { } text) yield break;
        foreach (Match match in Pairs.Matches(text))
            if (match.Groups["key"].Success)
                yield return (match.Groups["key"].Value, match.Groups["value"].Value.Replace(@"\\", @"\"));
    }

    static string? SteamName(string apps)
    {
        string? directory = null;
        foreach (var (key, value) in Entries(Path.Combine(apps, $"appmanifest_{SteamId}.acf")))
        {
            if (IgnoreCase.Equals(key, "appid") && value != SteamId) return null;
            if (IgnoreCase.Equals(key, "installdir")) directory = value;
        }
        // Only a single child of steamapps/common can come from this manifest.
        return !string.IsNullOrWhiteSpace(directory) && directory.TrimEnd(' ', '.').Length == directory.Length
            && directory.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? directory : null;
    }

    internal static DateTimeOffset? SteamUpdate(string game)
    {
        var apps = Directory.GetParent(game)?.Parent?.FullName;
        if (apps == null || SteamName(apps) is not { } name || !Same(Path.Combine(apps,"common",name),game)) return null;
        foreach (var (key,value) in Entries(Path.Combine(apps,$"appmanifest_{SteamId}.acf")))
            if (IgnoreCase.Equals(key,"LastUpdated") && long.TryParse(value,out long unix) && unix is >0 and <253402300800)
                return DateTimeOffset.FromUnixTimeSeconds(unix);
        return null;
    }

    static string? EpicGame(string file)
    {
        if (ReadManifest(file) is not { } text) return null;
        try
        {
            using var json = JsonDocument.Parse(text);
            string? Get(string name) => json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            if (!Product(Get("DisplayName")) && !IgnoreCase.Equals(Path.GetFileName(Get("LaunchExecutable")), Executable))
                return null;
            return Get("InstallLocation");
        }
        catch (JsonException) { return null; }
    }

    static bool Product(string? name) => name != null &&
        (Names.Any(n => name.Contains(n, StringComparison.OrdinalIgnoreCase)) ||
         name.Contains("红色沙漠") || name.Contains("紅色沙漠") || name.Contains("赤血沙漠") || name.Contains("붉은사막"));

    static Sources SystemSources(CancellationToken cancel)
    {
        var steam = new HashSet<string>(IgnoreCase);
        var installs = new HashSet<string>(IgnoreCase);
        var running = new List<string>();
        var drives = new List<string>();
        static void Hint(HashSet<string> set, object? raw)
        {
            if (raw is string value && value.Length > 0) set.Add(value);
        }
        try
        {
            foreach (var p in Process.GetProcessesByName("CrimsonDesert"))
            using (p)
            {
                try
                {
                    if (p.MainModule?.FileName is { } path && Path.GetDirectoryName(path) is { } dir)
                        running.Add(dir);
                }
                catch (Exception ex) when (Unavailable(ex) || ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        catch (Exception ex) when (Unavailable(ex) || ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }

        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                using var registry = RegistryKey.OpenBaseKey(hive, view);
                using var client = registry.OpenSubKey(@"SOFTWARE\Valve\Steam");
                Hint(steam, client?.GetValue("SteamPath"));
                Hint(steam, client?.GetValue("InstallPath"));
                using var apps = registry.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (apps == null) continue;
                foreach (var key in apps.GetSubKeyNames())
                {
                    cancel.ThrowIfCancellationRequested();
                    try
                    {
                        using var app = apps.OpenSubKey(key);
                        if (app != null && (IgnoreCase.Equals(key, "Steam App " + SteamId) ||
                            Product(app.GetValue("DisplayName") as string)))
                            Hint(installs, app.GetValue("InstallLocation"));
                    }
                    catch (Exception ex) when (Unavailable(ex)) { }
                }
            }
            catch (Exception ex) when (Unavailable(ex)) { }
        }
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            string programFiles = Environment.GetFolderPath(folder);
            if (programFiles.Length != 0) steam.Add(Path.Combine(programFiles, "Steam"));
        }
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
                if (drive.DriveType is DriveType.Fixed or DriveType.Removable && drive.IsReady) drives.Add(drive.Name);
        }
        catch (Exception ex) when (Unavailable(ex)) { }
        var epic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        return new([..steam], [..installs], [..drives], epic, [..running]);
    }

    public static Location[] Find(string? current, CancellationToken cancel) =>
        Find(SystemSources(cancel), current, cancel);

    internal static Location[] Find(Sources sources, string? current = null, CancellationToken cancel = default)
    {
        var locations = new List<Location>();
        var visited = new HashSet<string>(IgnoreCase);
        var libraries = new HashSet<string>(IgnoreCase);
        var clients = new HashSet<string>(IgnoreCase);
        var local = sources.Drives.Select(Path.GetPathRoot).ToHashSet(IgnoreCase);

        // Avoid network shares and disconnected drives, even when an old launcher record mentions one.
        string? Local(string? path) => Normalize(path) is { } root && root.Length >= 3 && root[1] == ':' &&
            local.Contains(Path.GetPathRoot(root)) ? root : null;

        void Add(string? candidate, Origin source)
        {
            cancel.ThrowIfCancellationRequested();
            if (Local(candidate) is not { } path || !visited.Add(path)) return;
            if (Validate(path) is not { } game || locations.Any(row => IgnoreCase.Equals(row.Path, game))) return;
            locations.Add(new(game, source, HasFile(game, "dlc/dlc_01/0008/0.pamt")));
        }
        void Library(string? hint)
        {
            if (Local(hint) is not { } root || !libraries.Add(root)) return;
            string apps = Path.Combine(root, "steamapps");
            if (!Directory.Exists(apps)) return;
            string common = Path.Combine(apps, "common");
            if (SteamName(apps) is { } name) Add(Path.Combine(common, name), Origin.Steam);
            foreach (string standard in Names) Add(Path.Combine(common, standard), Origin.Steam);
        }
        void Steam(string? hint)
        {
            if (Local(hint) is not { } root || !clients.Add(root)) return;
            Library(root);
            foreach (var folder in new[] { "steamapps", "config" })
            foreach (var (key, value) in Entries(Path.Combine(root, folder, "libraryfolders.vdf")))
            {
                cancel.ThrowIfCancellationRequested();
                if (IgnoreCase.Equals(key, "path") || int.TryParse(key, out _)) Library(value);
            }
        }

        Add(current, Origin.Current);
        foreach (var bin in sources.Running ?? []) Add(bin, Origin.Running);
        foreach (var path in sources.Steam) Steam(path);
        foreach (var path in sources.Registered) Add(path, Origin.Registry);
        if (Local(sources.Epic) is { } manifests && Directory.Exists(manifests))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
                {
                    cancel.ThrowIfCancellationRequested();
                    Add(EpicGame(file), Origin.Epic);
                }
            }
            catch (Exception ex) when (Unavailable(ex)) { }
        }
        // Probe a fixed set of conventional paths. There is no recursive disk search.
        foreach (var drive in sources.Drives)
        {
            cancel.ThrowIfCancellationRequested();
            Steam(Path.Combine(drive, "Steam"));
            Library(Path.Combine(drive, "SteamLibrary"));
            foreach (var prefix in new[] { "", "Games", "Epic Games", "Program Files/Epic Games",
                         "Program Files/Pearl Abyss", "Pearl Abyss", "XboxGames" })
            {
                var parent = Path.Combine(drive, prefix);
                if (!Directory.Exists(parent)) continue;
                foreach (var name in Names)
                {
                    var game = Path.Combine(parent, name);
                    Add(game, Origin.Folder);
                    if (prefix == "XboxGames") Add(Path.Combine(game, "Content"), Origin.Folder);
                }
            }
        }
        return locations.ToArray();
    }
}
