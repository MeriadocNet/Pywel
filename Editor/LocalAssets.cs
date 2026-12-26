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

    static bool Complete(string home) =>
        Required.All(path => new FileInfo(Path.Combine(home, path)) is { Exists: true, Length: > 0 });

    // Stored outside the two WebView mappings. A game patch or a DLC install/removal
    // invalidates the whole set, including overlays which replace existing IDs.
    internal sealed record Profile(string game, long tables, long expansion, long client)
    {
        public bool HasDlc => expansion > 0;
        public static Profile Inspect(string game)
        {
            long Stamp(string file) => File.Exists(Path.Combine(game, file))
                ? File.GetLastWriteTimeUtc(Path.Combine(game, file)).Ticks : 0;
            return new(game, Stamp("0008/0.pamt"), Stamp("dlc/dlc_01/0008/0.pamt"), Stamp("bin64/CrimsonDesert.exe"));
        }
    }
    static string Index(string home) => Path.Combine(home, "pywel-assets.json");
    public static string Root(string home, bool dlc) => dlc ? Path.Combine(home, "expansion") : home;
    public static Profile? Installed(string home)
    {
        try
        {
            var previous = JsonSerializer.Deserialize<Profile>(File.ReadAllBytes(Index(home)));
            if (previous != null && Path.IsPathFullyQualified(previous.game))
            {
                var current = Profile.Inspect(previous.game);
                if (current.tables > 0) return current;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or ArgumentException or UnauthorizedAccessException) { }
        return null;
    }
    static bool SameGame(string home, Profile current) =>
        Complete(home) && (!current.HasDlc || Complete(Root(home, true))) && File.Exists(Index(home)) &&
        JsonSerializer.Deserialize<Profile>(File.ReadAllBytes(Index(home))) == current;

    static bool HasCatalogIndex(string home, bool checkImages=true)
    {
        var marker = Path.Combine(home, "catalog", "item-images", "version.txt");
        return (!checkImages || File.Exists(marker) && File.ReadAllText(marker).Trim() == "4") &&
            new FileInfo(Path.Combine(home, "catalog", "craft-manuals.json")) is { Exists:true, Length:>0 } &&
            new FileInfo(Path.Combine(home, "catalog", "play-guides.json")) is { Exists:true, Length:>0 } &&
            new FileInfo(Path.Combine(home, "catalog", "dye-groups.json")) is { Exists:true, Length:>0 } &&
            new FileInfo(Path.Combine(home, "catalog", "housing-objects.json")) is { Exists:true, Length:>0 } &&
            new FileInfo(Path.Combine(home, "catalog", "boss-encounters.json")) is { Exists:true, Length:>0 } &&
            new FileInfo(Path.Combine(home, "catalog", "boss-points.json")) is { Exists:true, Length:>0 } &&
            new FileInfo(Path.Combine(home, "catalog", "knowledge-details.json")) is { Exists:true, Length:>0 } &&
            new FileInfo(Path.Combine(home, "catalog", "knowledge-hidden.json")) is { Exists:true, Length:>0 } &&
            new FileInfo(Path.Combine(home, "catalog", "npc-relations.json")) is { Exists: true, Length: > 0 } &&
            new FileInfo(Path.Combine(home, "catalog", "npc-outfits.json")) is { Exists: true, Length: > 0 };
    }

    public static bool Ready(string home)
    {
        var current = Installed(home);
        if (current == null || !SameGame(home, current)) return false;
        // Source builds may use thumbnails alone. Both modes always need the
        // action catalogs even if the portable generator is absent.
        bool images=File.Exists(Path.Combine(home,"tools","Catalog.exe"));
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
        var profile = Profile.Inspect(game);
        if (profile.tables == 0) throw new FileNotFoundException("0008/0.pamt");
        // A matching installation only needs a catalog refresh when upgrading
        // from builds without multi-group search. Its existing maps and skill data stay valid.
        bool catalogOnly = Installed(home) != null && SameGame(home, profile);
        if (!catalogOnly) File.Delete(Index(home));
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
            var target = Root(home, pass == 1);
            if (catalogOnly && HasCatalogIndex(target)) continue;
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
        static bool Built(string path) => Complete(path) && HasCatalogIndex(path);
        if (!Built(home) || profile.HasDlc && !Built(Root(home, true)) || profile != Profile.Inspect(game))
            throw new InvalidDataException(Lang.Pick("生成的资源不完整，或游戏在准备期间更新。", "Generated resources are incomplete or the game updated during setup."));
        File.WriteAllBytes(Index(home), JsonSerializer.SerializeToUtf8Bytes(profile));
    }
}
