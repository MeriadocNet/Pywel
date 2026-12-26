namespace Pywel;

// Estimate sustainable targets using the selected plan, including its final
// upscaler and frame-generation choices after memory-related fallbacks.
// This is a screening heuristic, not a measured FPS value or a frame cap.
internal static class TargetLimits
{
    internal sealed record Alternative(int Width, int Height, int Target);
    internal sealed record Assessment(string[] Reasons, Alternative? Suggestion, bool AutoBelowRange);
    // Nominal 16 GiB machines may report slightly less usable memory.
    const int RamFloor = 15360;

    // Windows commonly reports nominal 60 Hz as 59 for 59.94 Hz displays.
    internal static bool ExceedsRefresh(int hz, int fps) => hz > 1 && fps > (hz == 59 ? 60 : hz);
    static readonly int[] Targets = [120, 90, 60, 30];

    static string[] Reasons(DisplayHardware hw, VideoCard card, QualityAdvisor.Advice plan)
    {
        List<string> problems = [];
        // Conservative pixel throughput bands in millions of rendered pixels
        // per second. Charge some cost for output resolution even with DLSS.
        ReadOnlySpan<int> budgets = [67, 105, 155, 250, 390, 580];
        double output = (double)plan.Width * plan.Height / 1e6;
        double factor = plan.RasterScale / 100d;
        double work = output * (0.9 * factor * factor + 0.1);
        double native = plan.Target / (plan.Generation ? 1.5 : 1.0);
        int gpuNeed = plan.Target switch { 120 => plan.Generation ? 3 : 4, 90 => plan.Generation ? 2 : 3, 60 => 1, _ => 0 };
        int cpuNeed = plan.Target switch { 120 => plan.Generation ? 3 : 4, 90 => plan.Generation ? 2 : 3, 60 => 2, _ => 1 };
        if (plan.GpuTier < gpuNeed || work * native > budgets[plan.GpuTier]) problems.Add("gpu");
        if (plan.CpuTier < cpuNeed) problems.Add("cpu");
        // A tier that fit after reducing texture quality is still feasible.
        // Only call VRAM insufficient when even the final plan is over budget.
        if (card.MemoryMiB > 0 && plan.VramEstimate > plan.VramBudget) problems.Add("vram");
        if (hw.RamMiB is > 0 and < RamFloor) problems.Add("ram");
        return problems.ToArray();
    }

    internal static bool Fits(DisplayHardware hw, VideoCard card, QualityAdvisor.Advice plan)
        => Reasons(hw, card, plan).Length == 0;

    internal static Assessment Check(DisplayHardware hw, VideoCard gpu, BenchmarkData.Results scores,
        QualityAdvisor.Advice selected, QualityAdvisor.Advice automatic)
    {
        string[] issues = Reasons(hw, gpu, selected);
        bool below = !Fits(hw, gpu, automatic);
        Assessment Result(Alternative? alternative) => new(issues, alternative, below);
        if (issues.Length == 0 || issues.Contains("ram")) return Result(null);

        // Test a lower target at the same resolution first. Then keep the
        // original aspect ratio and try smaller even dimensions. No new probes.
        int[] heights = [selected.Height, 2160, 1440, 1080, 900, 720, 540, 480];
        foreach (int h in heights.Distinct().Where(n => n <= selected.Height))
        {
            int w = h == selected.Height ? selected.Width :
                (int)Math.Round((double)h * selected.Width / selected.Height / 2) * 2;
            if (w < 640) continue;
            foreach (int fps in Targets)
            {
                if (fps > selected.Target || h == selected.Height && fps == selected.Target ||
                    ExceedsRefresh(hw.Hertz, fps)) continue;
                var plan = QualityAdvisor.Recommend(hw, gpu, scores, w, h, "manual", selected.Goal, fps);
                if (Fits(hw, gpu, plan)) return Result(new(w, h, fps));
            }
        }
        return Result(null);
    }
}
