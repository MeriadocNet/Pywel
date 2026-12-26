using Pywel;
using static Pywel.BenchmarkData;
using static Pywel.QualityAdvisor;

internal static class QualityAdvisorTests
{
    static readonly Support Full = new(true, true, true, true, true);
    static readonly VideoCard Top = Card("RTX 5090", 0x10de, 32768, 50);
    static VideoCard Card(string name, uint vendor, int memory, int rtx = 0) =>
        new(0, name, vendor, 0, memory, true, true, 1920, 1080, 144, rtx, 59597);
    static DisplayHardware Machine(VideoCard c) =>
        new("AMD Ryzen 9 9950X", 16, 32768, 2, [c], 0, 1920, 1080, 144, true, true, true);

    static Advice Plan(VideoCard c, int target = 60, int width = 1920, int height = 1080,
        string goal = "balanced", DisplayHardware? hw = null, Support? support = null,
        Score? cpu = null, Score? gpu = null) =>
        Recommend(hw ?? Machine(c), c, new(cpu, gpu, null, null, support ?? Full, false, false),
            width, height, "synthetic", goal, target);

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException($"画质建议 / QualityAdvisor — {detail}");
    }

    public static void Run()
    {
        Devices();
        var panel=Top with {MemoryMiB=512,Vendor=0x8086,Rtx=0,Name="Intel integrated"};
        var discrete=Top with{Index=3,Primary=false,Attached=false};
        Check(DisplayProbe.PreferredCard([panel,discrete])==discrete && DisplayProbe.PreferredCard([panel])==panel,
            "混合显卡 / Hybrid graphics");
        Check(Plan(Top,0) is {Target:120,Generation:true,Dynamic:true} &&
            Plan(Top,0,hw:Machine(Top) with{Hertz=90}).Target==90 &&
            Plan(Top,0,hw:Machine(Top) with{Hertz=60}).Target==60 &&
            Plan(Top,0,goal:"detail").Target==60 &&
            Plan(panel,0) is {Target:30,Quality:0,Generation:false},
            "自动目标适配 / Refresh and hardware aware auto target");
        foreach (var (device, hz, goal, estimate) in new[] {
            (panel, 60, "balanced", 30), (Top, 60, "balanced", 60), (Top, 90, "balanced", 90),
            (Top, 144, "balanced", 120), (Top, 144, "detail", 60) })
        foreach (int requested in new[] { 0, 30, 60, 90, 120 })
        {
            var (advice, auto, _) = Preview(Machine(device) with { Hertz = hz }, device,
                new(null, null, null, null, Full, false, false), 1920, 1080, "synthetic", goal, requested);
            Check(auto == estimate && advice.Target == (requested == 0 ? estimate : requested),
                "手动目标与自动估算独立 / Independent manual and automatic targets");
        }
        Feasibility();
        Capabilities();
        Benchmarks();
        Budgets();
        Targets();
    }

    static void Feasibility()
    {
        TargetLimits.Assessment Inspect(VideoCard card,int fps,int w=1920,int h=1080,int ram=32768,int threads=16,int hz=144)
        {
            var hw=Machine(card) with{RamMiB=ram,Threads=threads,Hertz=hz};
            var result=Preview(hw,card,new(null,null,null,null,Full,false,false),w,h,"manual","balanced",fps);
            if(result.Limits.Suggestion is {} lower)
            {
                var follow=Plan(card,lower.Target,lower.Width,lower.Height,hw:hw);
                Check(lower.Width<=w&&lower.Height<=h&&lower.Target<=fps&&TargetLimits.Fits(hw,card,follow),
                    "建议档位需重新通过检查 / Validate every fallback");
            }
            return result.Limits;
        }
        var slow=Card("NVIDIA GeForce GTX 1060",0x10de,6144);
        Check(Inspect(Top,120,3840,2160).Reasons.Length==0&&Inspect(Top,120,hz:60).Reasons.Length==0,
            "刷新率不足与硬件瓶颈分离 / Refresh warning independent of hardware");
        Check(Inspect(slow,60).Reasons.SequenceEqual(["gpu"]) &&
            Inspect(Top,120,threads:4).Reasons.SequenceEqual(["cpu"]) &&
            Inspect(Top with{MemoryMiB=2048},60).Reasons.SequenceEqual(["vram"]) &&
            Inspect(Top,60,ram:8192).Reasons.SequenceEqual(["ram"]),
            "分别判断显卡、处理器、显存和内存 / Separate GPU, CPU, VRAM, RAM limits");
        var all=Inspect(slow with{MemoryMiB=3072},120,3840,2160,8192,4);
        Check(all.Reasons.SequenceEqual(["gpu","cpu","vram","ram"])&&all.Suggestion==null&&all.AutoBelowRange,
            "同时声明多项不足 / All constraints at once");
        var tooHigh=Inspect(slow,120,3840,2160,threads:6);
        Check(tooHigh.Suggestion is {Width:1920,Height:1080,Target:30}&&tooHigh.AutoBelowRange,
            "分辨率与帧率一起调整 / Lower both dimensions and FPS");
        Check(Inspect(slow,120,2560,1080).Suggestion is {Width: <2560,Height:<1080} wide &&
            Math.Abs((double)wide.Width / wide.Height - 2560d / 1080) < .003, "宽高比 / Keep ultrawide aspect");
        Check(Inspect(Top,120,16384,16384).Reasons.Contains("gpu") &&
            Inspect(Top,120,16384,16384).Reasons.Contains("vram"), "极端分辨率 / Extreme resolution");
        Check(!Inspect(Top,60,ram:0).Reasons.Contains("ram") &&
            !Inspect(Top with{MemoryMiB=0},60).Reasons.Contains("vram"), "未知容量 / Unknown memory");
        var middle=Card("AMD Radeon RX 6600",0x1002,8192);
        var display=Machine(middle);
        var nominal=display with{Hertz=59};
        var model=Plan(middle,0,hw:nominal);
        Check(model.Target==60 && !model.Notes.Contains("refresh") &&
            Inspect(middle,120,hz:59).Suggestion is {Target:60}, "统一 59 Hz / Nominal 60 Hz");
        var compact=Card("NVIDIA GeForce RTX 3050 Ti Laptop GPU",0x10de,4096,30);
        var scaled=Plan(compact,30,2560,1536);
        Check(scaled.Scale=="59%" && scaled.VramEstimate<=scaled.VramBudget &&
            !Inspect(compact,30,2560,1536).Reasons.Contains("vram"),
            "低目标先尝试可用缩放 / Recheck supported DLSS scales");
        var unknown=Plan(Top with{MemoryMiB=0});
        Check(unknown.Notes.Contains("unknownVram") && !unknown.Notes.Any(n=>n is "vram" or "overBudget" or "shared"),
            "缺少显存报告 / Unknown VRAM is not a measurement");
        var input=new Results(null,null,null,null,Full,false,false);
        Check(Preview(display,middle,input,1920,1080,"manual","balanced",120).AutoTarget==60 &&
            Preview(display,middle,input,2560,1440,"manual","balanced",120).AutoTarget==30,
            "自动目标随分辨率改变 / Auto varies with resolution while manually targeting 120");
    }

    static void Devices()
    {
        var low = Plan(Card("Intel(R) UHD Graphics 770", 0x8086, 128));
        Check(low is { GpuTier: 0, Quality: 0, Textures: 0, VramBudget: 0, VramLimit: true,
            Dlss: false, Generation: false, RayTracing: false } && low.Notes.Contains("shared") &&
            low.Notes.Contains("overBudget"), "核显最低预算 / Integrated GPU minimum budget");
        var amd = Card("AMD Radeon RX 7900 XTX", 0x1002, 24576);
        Check(Plan(amd) is { GpuTier: 4, RayTracing: true, Enhanced: true, Dlss: false,
            Reconstruction: false, Generation: false, Scale: "Off" }, "AMD 光追 / AMD ray tracing");
        Check(ModelTier(amd with { Name = "AMD Radeon RX 6800M" }) == 2 &&
            ModelTier(Top with { Name = "RTX 5090 Laptop GPU" }) == 4 &&
            ModelTier(Top with { Name = "NVIDIA GeForce RTX 4050 Laptop GPU", Rtx = 40 }) == 1 &&
            ModelTier(Top with { Name = "NVIDIA GeForce RTX 3050 Ti Laptop GPU", Rtx = 30 }) == 1 &&
            ModelTier(Top with { Name = "NVIDIA GeForce RTX 2060 SUPER", Rtx = 20 }) == 2 &&
            ModelTier(Top with { Name = "RTX 4070 Ti Max-Q", Rtx = 40 }) == 3,
            "移动版降档 / Mobile GPU adjustment");

        var r20 = Card("RTX 2080 SUPER", 0x10de, 8192, 20);
        var r30 = Card("RTX 3090", 0x10de, 24576, 30);
        var r40 = Card("RTX 4090", 0x10de, 24576, 40);
        Check(Plan(r20) is { GpuTier: 3, Dlss: true, RayTracing: false, Reconstruction: false } &&
            !Plan(r20, 120).Generation, "RTX 20 功能限制 / RTX 20 feature limits");
        Check(Plan(r30, 90) is { GpuTier: 4, Dlss: true, Reconstruction: true, Generation: false },
            "RTX 30 光线重建 / RTX 30 ray reconstruction");
        Check(Plan(r40, 120) is { Generation: true, Dynamic: false } &&
            Plan(Top, 120) is { Generation: true, Dynamic: true, Reconstruction: true, Scale: "AA" },
            "区分帧生成和多帧生成 / Frame generation versus multi-frame generation");
    }

    static void Capabilities()
    {
        var hw = Machine(Top);
        Advice At120(DisplayHardware? machine = null, Support? flags = null) =>
            Plan(Top, 120, hw: machine, support: flags);
        foreach (int scheduling in new[] { 0, 1 })
        {
            var a = At120(hw with { Scheduling = scheduling });
            Check(a.Dlss && !a.Generation && !a.Dynamic && a.Notes.Contains("hags"),
                $"硬件调度未确认 / HAGS disabled or unknown ({scheduling})");
        }
        foreach (var a in new[] { At120(hw with { Dlss = false }), At120(flags: Full with { SuperResolution = false }) })
            Check(!a.Dlss && !a.Generation && !a.Dynamic && !a.Reconstruction && a.Notes.Contains("noDlss"),
                "超分辨率依赖 / Super resolution dependencies");
        foreach (var a in new[] { At120(hw with { FrameGeneration = false }), At120(flags: Full with { FrameGeneration = false }) })
            Check(a.Dlss && !a.Generation && !a.Dynamic, "帧生成受限 / Frame generation unavailable");
        foreach (var a in new[] { At120(hw with { RayReconstruction = false }), At120(flags: Full with { RayReconstruction = false }) })
            Check(a.RayTracing && !a.Reconstruction && a.Dynamic, "独立限制光线重建 / Independent reconstruction gate");
        Check(At120(flags: Full with { MultiFrame = false }) is { Generation: true, Dynamic: false },
            "多帧生成受限 / Multi-frame generation unavailable");
        var slow = At120(hw with { Hertz = 119 });
        Check(slow.Generation && !slow.Dynamic && slow.Notes.Contains("refresh") &&
            At120(hw with { Hertz = 120 }).Dynamic, "刷新率临界值 / Refresh threshold");
        var old = Plan(Top with { Driver = 59173 }, 120);
        Check(!old.Dlss && !old.Generation && old.Notes.Contains("driver") &&
            Plan(Top with { Driver = 59174 }, 120) is { Dlss: true, Generation: true, Dynamic: false } &&
            !Plan(Top with { Driver = 59596 }, 120).Dynamic, "驱动临界值 / Driver thresholds");
    }

    static void Benchmarks()
    {
        var baseline = Plan(Top);
        Check(baseline is { CpuTier: 5, GpuTier: 5 } && baseline.Notes.Contains("cpuEstimate") &&
            baseline.Notes.Contains("gpuEstimate"), "无跑分时按型号估算 / Model fallback without scores");
        void Bands(string test, params int[] thresholds)
        {
            for (int i = 0; i < thresholds.Length; i++)
            foreach (int delta in new[] { -1, 0 })
            {
                var score = new Score(thresholds[i] + delta, test, "synthetic");
                bool cpu = test == "CPU-Z 1T";
                var a = cpu ? Plan(Top, cpu: score) : Plan(Top, gpu: score);
                Check((cpu ? a.CpuTier : a.GpuTier) == i + 1 + delta &&
                    a.Notes.Contains("cpuEstimate") == !cpu && a.Notes.Contains("gpuEstimate") == cpu,
                    $"跑分分档 / Benchmark band {test} {score.Value}");
            }
        }
        Bands("CPU-Z 1T", 340, 430, 525, 625, 775);
        Bands("Steel Nomad DX12", 1100, 1900, 3200, 4900, 7500);
        Bands("Time Spy Graphics", 5100, 8000, 12500, 18000, 26000);
        Check(Plan(Top, gpu: new(8000, "Steel Nomad DX12", "synthetic")).GpuTier == 5 &&
            Plan(Top, gpu: new(8000, "Time Spy Graphics", "synthetic")).GpuTier == 2,
            "区分跑分单位 / Separate GPU scoring scales");
        var capped = Plan(Top, 120, hw: Machine(Top) with { Threads = 4 }, cpu: new(900, "CPU-Z 1T", "synthetic"));
        Check(capped is { CpuTier: 1, Quality: 2, Simulation: 0, Generation: false } &&
            capped.Notes.Contains("cpuLimit"), "线程数限制模拟与画质 / Thread ceiling limits simulation and quality");
        Check(!Plan(Top, 90, gpu: new(1899, "Steel Nomad DX12", "synthetic")).Generation &&
            Plan(Top, 90, gpu: new(1900, "Steel Nomad DX12", "synthetic")).Generation,
            "帧生成显卡门槛 / Frame generation GPU threshold");
    }

    static void Budgets()
    {
        var hw = Machine(Top);
        var ram = Plan(Top, 120, hw: hw with { RamMiB = 15359 });
        Check(!ram.Generation && ram.Quality == 1 && ram.Notes.Contains("ram") &&
            Plan(Top, 120, hw: hw with { RamMiB = 15360 }).Generation,
            "系统内存临界值 / System RAM threshold");
        var small = Plan(Top with { MemoryMiB = 3599 });
        Check(small.Quality == 0 && small.VramBudget == 3087 && small.Notes.Contains("shared") &&
            !Plan(Top with { MemoryMiB = 3600 }).Notes.Contains("shared"),
            "低显存预留空间 / Low VRAM reserve");

        // 显存不足时重新计算帧率代价 / Recompute the target cost after dropping frame generation.
        var tight = Top with { MemoryMiB = 7500 };
        var revised = Plan(tight, 120);
        var manual = Plan(tight, 120, support: Full with { FrameGeneration = false, MultiFrame = false });
        Check(revised is { VramBudget: 6600, VramLimit: true, Generation: false, Dynamic: false,
            RayTracing: false, Reconstruction: false } && revised.Notes.Count(n => n == "vram") == 1 &&
            revised.VramEstimate <= revised.VramBudget && revised.Quality == manual.Quality &&
            revised.Scale == manual.Scale && revised.VramEstimate == manual.VramEstimate,
            "显存不足时回退 / VRAM fallback");
    }

    static void Targets()
    {
        var amd = Card("RX 7900 XTX", 0x1002, 24576);
        Check(Plan(amd, 30).Quality == 5 && Plan(amd, 60).Quality == 4 &&
            Plan(amd, 90).Quality == 3 && Plan(amd, 120).Quality == 2,
            "原生帧率目标 / Native frame rate targets");
        Check(Plan(amd, goal: "speed") is { Quality: 3, Shadows: 2 } &&
            Plan(amd, goal: "detail") is { Quality: 5, Shadows: 5 },
            "性能和画质偏好 / Speed and detail preferences");
        Check(!Plan(Top, 60).Generation && Plan(Top, 90) is { Generation: true, Dynamic: false },
            "帧生成目标门槛 / Frame generation target threshold");
        var qhd = Plan(amd, 60, 2560, 1440);
        Check(qhd.Quality == 3 && qhd.Notes.Contains("resolution") && Plan(amd, 60, 3840, 2160).Quality == 1,
            "原生分辨率负载 / Native resolution cost");
        Check(Plan(Top, 60, 2560, 1440).Scale == "67%" &&
            Plan(Top, 60, 3840, 2160).Scale == "59%" &&
            Plan(Top, 60, 3840, 2160, "speed").Scale == "50%",
            "超分辨率比例 / Upscaling ratios");
        Check(Plan(amd, 30, 640, 480) is { Width: 640, Height: 480, ResolutionSource: "synthetic" } &&
            Plan(amd, 120, 16384, 16384).Notes.Contains("overBudget"),
            "有效分辨率边界 / Inclusive resolution limits");
        void Reject(int width, int height, int target = 60, string goal = "balanced")
        {
            try { Plan(amd, target, width, height, goal); }
            catch (ArgumentException) { return; }
            Check(false, $"应拒绝无效参数 / Expected invalid input rejection {width}x{height} {target} {goal}");
        }
        Reject(639, 480);
        Reject(640, 479);
        Reject(16385, 480);
        Reject(640, 16385);
        Reject(1920, 1080, 75);
        Reject(1920, 1080, goal: "unknown");
    }
}
