using System.Diagnostics;

namespace Pywel;

internal static class LocalAssets
{
    static readonly string[] Required =
    [
        "catalog/items.json", "catalog/equipment.json", "catalog/knowledge.json", "catalog/knowledge-groups.json",
        "catalog/research.json", "catalog/kuku.json", "catalog/royal.json", "catalog/strongholds.json",
        "catalog/quests.json", "catalog/missions.json", "catalog/stages.json", "catalog/points.json",
        "catalog/knowledge-en.json", "catalog/stages-en.json", "catalog/nexus.json", "catalog/skill-tree.json", "world/ground.bin", "world/height.bin",
        "world/pywel.webp", "world/pywel-thumb.webp", "world/nodes.json", "world/regions.json"
    ];

    public static bool Ready(string home) =>
        Required.All(path => new FileInfo(Path.Combine(home, path)) is { Exists: true, Length: > 0 });

    public static async Task Build(string home, string game, Action<string> status)
    {
        var steps = new (string Tool, string Label, string Output)[]
        {
            ("Catalog", Lang.Pick("物品、装备属性与任务", "Items, equipment and quests"), "catalog"),
            ("SkillTree", Lang.Pick("角色技能树", "Character skill trees"), ""),
            ("GroundTiles", Lang.Pick("世界地图与地形高度", "World map and terrain"), "world"),
            ("Nodes", Lang.Pick("地图标记与地区", "Map markers and regions"), "world")
        };
        for (int i = 0; i < steps.Length; i++)
        {
            var (tool, label, output) = steps[i];
            status(Lang.Pick($"正在生成{label}　（{i + 1} / {steps.Length}）", $"Building {label} ({i + 1} / {steps.Length})"));
            var start = new ProcessStartInfo(Path.Combine(home, "tools", tool + ".exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = home,
                RedirectStandardError = true, RedirectStandardOutput = true,
                ArgumentList = { game, Path.Combine(home, output) }
            };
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
        if (!Ready(home)) throw new InvalidDataException(Lang.Pick("生成的资源文件不完整。", "The generated resources are incomplete."));
    }
}
