using System.Diagnostics;

namespace Pywel;

internal static class LocalAssets
{
    static readonly string[] Required =
    [
        "catalog/items.json", "catalog/equipment.json", "catalog/knowledge.json", "catalog/knowledge-groups.json",
        "catalog/quests.json", "catalog/missions.json", "catalog/stages.json", "catalog/points.json",
        "catalog/nexus.json", "catalog/skill-tree.json", "world/ground.bin", "world/height.bin",
        "world/pywel.webp", "world/pywel-thumb.webp", "world/nodes.json", "world/regions.json"
    ];

    public static bool Ready(string home) =>
        Required.All(path => new FileInfo(Path.Combine(home, path)) is { Exists: true, Length: > 0 });

    public static async Task Build(string home, string game, Action<string> status)
    {
        var steps = new (string Tool, string Label, string Output)[]
        {
            ("Catalog", "物品、装备属性与任务", "catalog"),
            ("SkillTree", "角色技能树", ""),
            ("GroundTiles", "世界地图与地形高度", "world"),
            ("Nodes", "地图标记与地区", "world")
        };
        for (int i = 0; i < steps.Length; i++)
        {
            var (tool, label, output) = steps[i];
            status($"正在生成{label}　（{i + 1} / {steps.Length}）");
            var start = new ProcessStartInfo(Path.Combine(home, "tools", tool + ".exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = home,
                RedirectStandardError = true, RedirectStandardOutput = true,
                ArgumentList = { game, Path.Combine(home, output) }
            };
            using var process = Process.Start(start) ?? throw new IOException($"无法启动 {tool}。");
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
        if (!Ready(home)) throw new InvalidDataException("生成的资源文件不完整。");
    }
}
