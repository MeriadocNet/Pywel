using System.Diagnostics;
using System.Text.Json;

namespace Pywel;

internal static class LocalAssets
{
    static readonly string[] Required =
    [
        "catalog/items.json", "catalog/item-layouts.json", "catalog/equipment-slots.json", "catalog/animal-skills.json", "catalog/mercenary-levels.json", "catalog/equipment.json", "catalog/knowledge.json", "catalog/knowledge-groups.json",
        "catalog/research.json", "catalog/kuku.json", "catalog/royal.json", "catalog/strongholds.json",
        "catalog/cargo.json", "catalog/warehouses.json",
        "catalog/characters.json", "catalog/dlc-manuals.json",
        "catalog/quests.json", "catalog/missions.json", "catalog/stages.json", "catalog/points.json",
        "catalog/knowledge-en.json", "catalog/stages-en.json", "catalog/nexus.json", "catalog/skill-tree.json", "world/ground.bin", "world/height.bin",
        "world/pywel.webp", "world/pywel-thumb.webp", "world/nodes.json", "world/regions.json"
    ];

    static readonly string[] ExtraCatalog =
    [
        "catalog/craft-manuals.json", "catalog/play-guides.json", "catalog/dye-groups.json",
        "catalog/housing-objects.json", "catalog/boss-encounters.json", "catalog/boss-points.json",
        "catalog/knowledge-details.json", "catalog/knowledge-hidden.json", "catalog/npc-relations.json",
        "catalog/npc-outfits.json"
    ];
    const string ImageMarker = "catalog/item-images/version.txt";
    static bool Nonempty(string root, string file) =>
        new FileInfo(Path.Combine(root, file)) is { Exists: true, Length: > 0 };
    static bool Complete(string home, bool catalogOnly=false) =>
        Required.All(path => catalogOnly && (path.StartsWith("world/") || path=="catalog/skill-tree.json") || Nonempty(home, path));

    // Stored outside the two WebView mappings. A game patch or a DLC install/removal
    // invalidates the whole set, including overlays which replace existing IDs.
    internal sealed record Profile(string game, long tables, long expansion, long client)
    {
        public bool HasDlc => expansion > 0;
        public static Profile Inspect(string game)
        {
            long Stamp(string file) => new FileInfo(Path.Combine(game, file)) is { Exists:true, Length:>0 } info
                ? info.LastWriteTimeUtc.Ticks : 0;
            return new(game, Stamp("0008/0.pamt"), Stamp("dlc/dlc_01/0008/0.pamt"), Stamp("bin64/CrimsonDesert.exe"));
        }
    }
    static string Index(string home) => Path.Combine(home, "pywel-assets.json");
    public static string Root(string home, bool dlc) => dlc ? Path.Combine(home, "expansion") : home;
    public static bool HasGenerator(string home) => File.Exists(Path.Combine(home, "tools", "Catalog.exe"));
    public static string? RecordedGame(string home)
    {
        try
        {
            var previous = JsonSerializer.Deserialize<Profile>(File.ReadAllBytes(Index(home)));
            if (previous != null && Path.IsPathFullyQualified(previous.game)) return previous.game;
        }
        catch (Exception ex) when (ex is IOException or JsonException or ArgumentException or UnauthorizedAccessException) { }
        return null;
    }
    public static Profile? Installed(string home)
    {
        if (RecordedGame(home) is not { } game) return null;
        // A partial uninstall can leave the .pamt behind. Source builds may use extracted tables alone.
        if (HasGenerator(home) && GameLocator.Validate(game) == null) return null;
        var profile = Profile.Inspect(game);
        return profile.tables > 0 ? profile : null;
    }
    static bool SameGame(string home, Profile current) =>
        Complete(home) && (!current.HasDlc || Complete(Root(home, true))) && File.Exists(Index(home)) &&
        JsonSerializer.Deserialize<Profile>(File.ReadAllBytes(Index(home))) == current;

    static bool HasCatalogIndex(string home, bool checkImages=true)
    {
        var marker = Path.Combine(home, ImageMarker);
        return (!checkImages || File.Exists(marker) && File.ReadAllText(marker).Trim() == "4") &&
            ExtraCatalog.All(path => Nonempty(home, path));
    }

    public static bool Ready(string home)
    {
        var current = Installed(home);
        if (current == null || !SameGame(home, current)) return false;
        // Source builds may use thumbnails alone. Both modes always need the
        // action catalogs even if the portable generator is absent.
        bool images=HasGenerator(home);
        return HasCatalogIndex(home,images) && (!current.HasDlc || HasCatalogIndex(Root(home, true),images));
    }

    public static bool UseDlc(string home, bool available) =>
        available && (!File.Exists(Path.Combine(home, "pywel-mode.txt")) ||
            File.ReadAllText(Path.Combine(home, "pywel-mode.txt")).Trim() != "base");

    public static void Select(string home, bool dlc)
    {
        if (!Ready(home) || dlc && Installed(home)?.HasDlc != true)
            throw new InvalidOperationException(Lang.Pick("游戏资源有变化，请重启编辑器。", "Game files changed. Restart the editor."));
        File.WriteAllText(Path.Combine(home, "pywel-mode.txt"), dlc ? "dlc" : "base");
    }

    public static async Task Build(string home, string game, Action<string> status)
    {
        game = GameLocator.Validate(game) ?? throw new InvalidDataException(
            Lang.Pick("游戏目录不完整，请重新选择。", "The game installation is incomplete. Choose another folder."));
        var profile = Profile.Inspect(game);
        if (profile.tables == 0) throw new FileNotFoundException("0008/0.pamt");
        // Keep the source files and the old profiles intact until generation succeeds,
        // including on a first run with leftover resources or a catalog-only upgrade.
        bool catalogOnly = Installed(home) != null && SameGame(home, profile);
        string token = Guid.NewGuid().ToString("N");
        string work = SetupFolder(home, token);
        try
        {
            await Generate(home, Path.Combine(work, "new"), profile, catalogOnly, status);
            status(Lang.Pick("正在切换本地资源…", "Switching local data…"));
            await Task.Run(() => Publish(home, token, profile, catalogOnly));
        }
        finally
        {
            // If rollback was incomplete the recovery tree must survive this attempt.
            try
            {
                if (Directory.Exists(work) && !Directory.Exists(Path.Combine(work, "old")))
                    Directory.Delete(SetupFolder(home, token), true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    static IOException UnsafePath() => new(Lang.Pick("资源路径无效或包含链接。", "Invalid asset path or link."));
    static void NoLink(string path)
    {
        if (new FileInfo(path).LinkTarget != null ||
            Path.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw UnsafePath();
    }
    static string SetupFolder(string home, string token)
    {
        if (token.Length != 32 || !Guid.TryParseExact(token, "N", out _)) throw UnsafePath();
        var root = Path.GetFullPath(home);
        var work = Path.GetFullPath(Path.Combine(root, ".pywel-setup-" + token));
        if (!GameLocator.Same(Path.GetDirectoryName(work), root)) throw UnsafePath();
        NoLink(work);
        return work;
    }

    // The source CLI accepts only the random identifier allocated by prepare.ps1.
    // It can never select an arbitrary source tree or destination for copying.
    internal static void PublishSource(string token)
    {
        var home = Directory.GetCurrentDirectory();
        if (!File.Exists(Path.Combine(home, "prepare.ps1")) ||
            !File.Exists(Path.Combine(home, "catalog/tools/Catalog.csproj")) ||
            !File.Exists(Path.Combine(home, "Editor/LocalAssets.cs"))) throw UnsafePath();
        var manifest = Path.Combine(SetupFolder(home, token), "profile.json");
        NoLink(manifest);
        if (new FileInfo(manifest) is not { Exists:true, Length:>0 and <=65536 }) throw UnsafePath();
        var profile = JsonSerializer.Deserialize<Profile>(File.ReadAllBytes(manifest));
        if (profile == null || string.IsNullOrWhiteSpace(profile.game) || !Path.IsPathFullyQualified(profile.game) ||
            profile.tables <= 0) throw UnsafePath();
        Publish(home, token, profile);
    }

    static readonly string[] AssetDirs = ["catalog", "world", "catalog/icons", "catalog/skill-icons", "catalog/item-images"];
    internal static IEnumerable<string> AssetNames => Required.Concat(ExtraCatalog).Append(ImageMarker);

    static bool GeneratedFile(string dir, string name)
    {
        if (dir is "catalog" or "world" || name=="version.txt")
            return AssetNames.Contains(dir + "/" + name, StringComparer.Ordinal);
        return name.EndsWith(".webp", StringComparison.Ordinal) && name.Length > 5 && name[..^5].All(char.IsAsciiDigit);
    }

    internal static void Publish(string home, string token, Profile profile, bool catalogOnly=false)
    {
        home = Path.GetFullPath(home);
        var work = SetupFolder(home, token);
        string staged = Path.Combine(work, "new"), old = Path.Combine(work, "old");
        NoLink(staged);
        NoLink(old);
        NoLink(Index(home));
        if (Path.Exists(old)) throw UnsafePath();
        var files = new List<string>();
        foreach (bool dlc in profile.HasDlc ? new[] { false, true } : new[] { false })
        {
            var source = Root(staged, dlc);
            NoLink(source);
            if (dlc) NoLink(Root(home, true));
            foreach (var dir in AssetDirs)
            {
                var from = Path.Combine(source, dir);
                NoLink(from);
                NoLink(Path.Combine(Root(home, dlc), dir));
                if (!Directory.Exists(from)) continue;
                foreach (var file in new DirectoryInfo(from).EnumerateFiles())
                {
                    if (file.Attributes.HasFlag(FileAttributes.ReparsePoint) || !GeneratedFile(dir, file.Name) || file.Length == 0)
                        throw new InvalidDataException(Lang.Pick("异常的资源文件。", "Invalid generated asset.") + " " + file.Name);
                    files.Add(Path.GetRelativePath(staged, file.FullName));
                }
            }
            if (!Complete(source, catalogOnly) || !HasCatalogIndex(source))
                throw new InvalidDataException(Lang.Pick("生成的资源不完整。", "Generated resources are incomplete."));
        }
        void CheckGame()
        {
            if (profile != Profile.Inspect(profile.game) || profile.tables <= 0)
                throw new InvalidDataException(Lang.Pick("准备期间游戏文件已更新，请重试。", "The game changed during setup. Retry."));
        }
        CheckGame();
        using (var output = new FileStream(Index(staged), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            JsonSerializer.Serialize(output, profile);
        // Only one writer may promote a set of assets. Withhold the previous index while
        // installing and release it only after a complete rollback or successful build.
        using var lease = new FileStream(Path.Combine(home, ".pywel-publishing.lock"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        if (catalogOnly && !SameGame(home, profile)) throw UnsafePath();
        var moved = new Stack<(string Target,string? Backup)>();
        Directory.CreateDirectory(old);
        try
        {
            if (File.Exists(Index(home))) File.Move(Index(home), Index(old));
            string? lastDir = null;
            foreach (var relative in files)
            {
                var file = Path.Combine(staged, relative);
                var target = Path.Combine(home, relative);
                var parent = Path.GetDirectoryName(target)!;
                if (parent != lastDir)
                {
                    Directory.CreateDirectory(parent);
                    NoLink(parent);
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(old, relative))!);
                    lastDir = parent;
                }
                string? backup = null;
                if (File.Exists(target))
                {
                    NoLink(target);
                    backup = Path.Combine(old, relative);
                    File.Replace(file, target, backup);
                }
                else File.Move(file, target);
                moved.Push((target, backup));
            }
            CheckGame();
            File.Move(Index(staged), Index(home));
        }
        catch (Exception failure)
        {
            if (!Rollback(home, old, moved))
                throw new IOException(Lang.Pick("部分资源未能还原。恢复文件保留在 ", "Some files could not be restored. Recovery copies are in ") + old, failure);
            CleanOld();
            throw;
        }
        CleanOld();

        void CleanOld()
        {
            try
            {
                NoLink(old);
                if (GameLocator.Same(Path.GetDirectoryName(old), SetupFolder(home, token))) Directory.Delete(old, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    internal static bool Rollback(string home, string old, Stack<(string Target,string? Backup)> moved)
    {
        bool complete = true;
        while (moved.TryPop(out var item))
        {
            try
            {
                if (item.Backup == null) File.Delete(item.Target);
                else File.Move(item.Backup, item.Target, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { complete = false; }
        }
        // A mixed installation must never look ready. Preserve the index beside any
        // still-locked files instead of putting it back over an incomplete rollback.
        if (complete && File.Exists(Index(old)))
        {
            try { File.Move(Index(old), Index(home)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { complete = false; }
        }
        return complete;
    }

    static async Task Generate(string home, string destination, Profile profile, bool catalogOnly, Action<string> status)
    {
        var game = profile.game;
        var steps = new (string Tool, string Label, string Output)[]
        {
            ("Catalog", Lang.Pick("物品、装备属性与任务", "Items, equipment and quests"), "catalog"),
            ("SkillTree", Lang.Pick("角色技能树", "Character skill trees"), ""),
            ("GroundTiles", Lang.Pick("世界地图与地形高度", "World map and terrain"), "world"),
            ("Nodes", Lang.Pick("地图标记与地区", "Map markers and regions"), "world")
        };
        if (catalogOnly) steps = [("Catalog", Lang.Pick("角色好感度、知识与装备目录", "NPC relationships, knowledge and equipment"), "catalog")];
        int count = profile.HasDlc ? 2 : 1;
        for (int pass = 0; pass < count; pass++)
        for (int i = 0; i < steps.Length; i++)
        {
            var (tool, label, output) = steps[i];
            var target = Root(destination, pass == 1);
            Directory.CreateDirectory(target);
            string mode = pass == 0 ? Lang.Pick("本体", "Base") : "DLC";
            status($"{mode} · {label}  ({pass * steps.Length + i + 1}/{count * steps.Length})");
            var start = new ProcessStartInfo(Path.Combine(home, "tools", tool + ".exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = home,
                RedirectStandardError = true, RedirectStandardOutput = true,
                ArgumentList = { game, Path.Combine(target, output) }
            };
            start.Environment["PYWEL_BASE_ONLY"] = pass == 0 ? "1" : "0";
            using var process = Process.Start(start) ?? throw new IOException(Lang.Pick($"无法启动 {tool}。", $"Could not start {tool}."));
            var errors = process.StandardError.ReadToEndAsync();
            var log = process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            string message = await errors;
            string outputText = await log;
            if (process.ExitCode != 0)
            {
                if (string.IsNullOrWhiteSpace(message)) message = outputText;
                throw new InvalidDataException($"{label}（{tool}）\n{message[..Math.Min(600, message.Length)]}");
            }
        }
    }
}
