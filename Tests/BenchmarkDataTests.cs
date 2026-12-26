using System.IO.Compression;
using Pywel;

internal static class BenchmarkDataTests
{
    public static void Run(string temp)
    {
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("跑分数据测试失败 / Benchmark data test failed: " + detail);
        }

        const string cpu = "12th Gen Intel(R) Core(TM) i5-12400 CPU @ 2.50GHz";
        var card = new VideoCard(0, "NVIDIA GeForce RTX 4060 Ti", 0x10de, 0, 8192, true, true,
            1920, 1080, 120, 40, 59500);
        var machine = new DisplayHardware(cpu, 12, 32768, 2, [card], 0, 1920, 1080, 120, true, true, true);
        string folder = Path.Combine(temp, "benchmark-" + Guid.NewGuid().ToString("N"));
        string marks = Path.Combine(folder, "3DMark");

        // 即使离线，Get 也会查找真实文档。Get checks real Documents even offline.
        Directory.CreateDirectory(folder);
        var offline = new BenchmarkData.Results(BenchmarkData.LocalCpu(folder, cpu), BenchmarkData.LocalGpu(marks, card),
            null, null, new(true, true, true, false, false), false, false);
        Check(offline.Cpu == null && offline.Gpu == null, "无报告 / no reports");
        var advice = QualityAdvisor.Recommend(machine, card, offline, 1920, 1080, "desktop", "balanced", 60);
        Check(advice.CpuTier == 4 && advice.GpuTier == 3 && advice.Notes.Contains("cpuEstimate") &&
            advice.Notes.Contains("gpuEstimate"), "离线型号估算 / offline model estimates");

        const string page = """
            CPU-Z Benchmark 2017.1
            <div class="disp-tabcell pns"><span>Intel&reg; Core&trade; i5-12400</span><span>641</span></div>
            <div class="disp-tabcell pns"><span>AMD Ryzen 7 5800X</span><span>655</span></div>
            """;
        Check(BenchmarkData.PublicCpu(page, cpu) == 641, "英特尔型号规范化 / Intel normalization");
        Check(BenchmarkData.PublicCpu(page, "AMD Ryzen 7 5800X 8-Core Processor") == 655,
            "核心数后缀 / core count suffix");
        Check(BenchmarkData.PublicCpu(page, "Intel Core i5-12400F") == null &&
            BenchmarkData.PublicCpu(page.Replace("2017.1", "2015.1"), cpu) == null &&
            BenchmarkData.PublicCpu(page + page, cpu) == null, "型号、版本或重复行 / model, version or duplicate rows");

        const string title = "3DMark Steel Nomad";
        static string Row(string name, int score) =>
            $"<tr><td><a href='/hardware/gpu/test'>{name}</a></td><td><span class='bar-score'>{score}</span></td></tr>";
        string large = title + Row("NVIDIA RTX 4060 Ti 16 GB", 3400);
        string variants = large + Row("NVIDIA RTX 4060 Ti", 3100) + Row("NVIDIA RTX 4060 Ti 8GB", 3200);
        Check(BenchmarkData.PublicGpu(variants, card) == 3200 &&
            BenchmarkData.PublicGpu(variants, card with { MemoryMiB = 16384 }) == 3400 &&
            BenchmarkData.PublicGpu(large, card) == null, "显存版本匹配 / VRAM variant matching");
        Check(BenchmarkData.PublicGpu(variants, card with { MemoryMiB = 0 }) == 3100,
            "未知显存使用无标注项 / unmarked fallback for unknown VRAM");
        var desktop = card with { Name = "NVIDIA GeForce RTX 4060" };
        var laptop = desktop with { Name = desktop.Name + " Laptop GPU" };
        string mobile = title + Row("NVIDIA RTX 4060 (notebook)", 2100);
        Check(BenchmarkData.PublicGpu(mobile, desktop) == null && BenchmarkData.PublicGpu(mobile, laptop) == 2100 &&
            BenchmarkData.PublicGpu(mobile + Row(desktop.Name, 2600), desktop) == 2600,
            "区分笔记本与台式机 / notebook and desktop separation");

        static string Cells(params string[] values) =>
            "<tr>" + string.Concat(values.Select(v => $"<td data-cell-value=\"{v}\"></td>")) + "</tr>";
        const string yes = "&lt;i class=&quot;fa-check&quot;&gt;&lt;/i&gt;";
        string partial = "<table>" + Cells("GeForce RTX 50 Series", "GeForce RTX 40 Series",
            "GeForce RTX 30 Series", "GeForce RTX 20 Series")
            + Cells("DLSS Super Resolution", yes, yes, yes, yes)
            + Cells("DLSS Ray Reconstruction", yes, yes, yes, yes)
            + Cells("DLSS Frame Generation", yes, yes, "-", "-")
            + Cells("DLSS Dynamic Multi Frame Generation", yes, "-", "-", "-");
        string table = partial + Cells("DLSS 3D-Guided Neural Rendering", yes, "-", "-", "-") + "</table>";
        var basic = new BenchmarkData.Support(true, true, false, false, false);
        Check(BenchmarkData.PublicCapabilities(table, 20) == basic && BenchmarkData.PublicCapabilities(table, 30) == basic &&
            BenchmarkData.PublicCapabilities(table, 40) == (basic with { FrameGeneration = true }) &&
            BenchmarkData.PublicCapabilities(table, 50) == new BenchmarkData.Support(true, true, true, true, true),
            "按代际读取功能 / capabilities by generation");
        Check(BenchmarkData.PublicCapabilities(table, 0) == null && BenchmarkData.PublicCapabilities(table, 60) == null &&
            BenchmarkData.PublicCapabilities(partial + "</table>", 40) == null, "缺失列或行 / missing column or row");

        string report = Path.Combine(folder, "cpuz_bench.txt");
        const string header = "CPU-Z Benchmark 17.01\r\nSpecification: Intel Core i5-12400\r\n";
        File.WriteAllText(report, header + "CPU Single-Thread Score: damaged");
        Check(BenchmarkData.LocalCpu(folder, cpu) == null, "损坏的单线程分数 / corrupt single-thread score");
        File.WriteAllText(report, header + "Multi Thread Score: 4800\r\nCPU Single-Thread Score: 643,7\r\n");
        Check(BenchmarkData.LocalCpu(folder, "Intel Core i5-12400F") == null, "本地处理器不匹配 / local CPU mismatch");
        Check(BenchmarkData.LocalCpu(folder, cpu) is { Value: 643, Test: "CPU-Z 1T", Source: "local", Date: not null },
            "本地单线程分数 / local single-thread score");

        Directory.CreateDirectory(marks);
        void WriteResult(string test, int id, string xml)
        {
            string path = Path.Combine(marks, $"3DMark-{test}-1-{id}.3dmark-result");
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            void Entry(string name, string content)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(content);
            }
            Entry("Arielle.xml", $"<info><item><name>adapter_name</name><value>{card.Name}</value></item></info>");
            Entry("Result.xml", xml);
        }
        File.WriteAllText(Path.Combine(marks, "3DMark-TimeSpy-1-1.3dmark-result"), "broken zip");
        WriteResult("SteelNomad", 2, "<results>");
        Check(BenchmarkData.LocalGpu(marks, card) == null, "损坏的压缩包与 XML / corrupt archive and XML");
        WriteResult("TimeSpy", 3, """
            <results>
              <result><passIndex>0</passIndex><TimeSpyPerformanceGraphicsScore>9999</TimeSpyPerformanceGraphicsScore></result>
              <result><passIndex>-1</passIndex><TimeSpyPerformanceGraphicsScore>13300</TimeSpyPerformanceGraphicsScore></result>
            </results>
            """);
        Check(BenchmarkData.LocalGpu(marks, desktop) == null, "本地显卡不匹配 / local GPU mismatch");
        Check(BenchmarkData.LocalGpu(marks, card) is { Value: 13300, Test: "Time Spy Graphics", Source: "local" },
            "备用图形分数 / Time Spy fallback");
        WriteResult("SteelNomad", 4, """
            <results><result><passIndex>-1</passIndex><SteelNomadDx12GraphicsScore>3333</SteelNomadDx12GraphicsScore></result></results>
            """);
        File.SetLastWriteTimeUtc(Path.Combine(marks, "3DMark-SteelNomad-1-4.3dmark-result"), DateTime.UtcNow.AddDays(-1));
        Check(BenchmarkData.LocalGpu(marks, card) is { Value: 3333, Test: "Steel Nomad DX12", Source: "local", Date: not null },
            "优先使用钢铁传奇 / prefer Steel Nomad over newer Time Spy");
    }
}
