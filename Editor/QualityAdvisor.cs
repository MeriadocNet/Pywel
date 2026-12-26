using System.Text.RegularExpressions;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// Quality levels are an engineering estimate, not measured game frame rates.
// Benchmarks stay in their own units. Never manufacture a score from a name.
internal static class QualityAdvisor
{
    internal static readonly string[] Levels=["Minimum","Low","Medium","High","Ultra","Cinematic"];
    internal sealed record Advice(int Width,int Height,string ResolutionSource,int Target,string Goal,int CpuTier,int GpuTier,
        int Quality,int Textures,int Simulation,int Shadows,int VramBudget,int VramEstimate,bool VramLimit,bool RayTracing,
        bool Enhanced,bool Reconstruction,bool Generation,bool Dynamic,bool Dlss,string Scale,string[] Notes)
    {
        internal int RasterScale { get; init; } = 100;
    }

    static int Band(int n,params int[] lower)=>lower.Count(i=>n>=i);

    // Offline fallback for GPUs, including mobile parts and brand variants.
    // Unknown or integrated parts get a conservative budget, even with lots of shared RAM.
    internal static int ModelTier(VideoCard c)
    {
        string name=c.Name.ToUpperInvariant().Replace("(R)","").Replace("(TM)","");
        bool mobile=Regex.IsMatch(name,@"\b(LAPTOP|MOBILE|MAX-Q)\b|\b\d{4}M(?:\b| XT)");
        int rank;
        var geforce=Regex.Match(name,@"\b(?:RTX|GTX)\s*(\d{4})");
        var radeon=Regex.Match(name,@"\bRX\s*(\d{3,4})");
        if(c.Vendor==0x10de && geforce.Success)
        {
            string product=geforce.Groups[1].Value;
            bool ti=name.Contains(" TI"),boost=ti||name.Contains(" SUPER");
            rank=product switch {
                "5090" or "5080" or "4090" => 5,
                "5070" when ti=>5,
                "5070" or "4080" or "3090"=>4,
                "4070" or "3080" when boost=>4,
                "5060" or "4060" or "2080" or "3060" when boost=>3,
                "4070" or "3080" or "3070"=>3,
                "5060" or "5050" or "4060" or "4050" or "3060" or "2080" or "2070" or "1080"=>2,
                "2060" when boost=>2,
                "3050" when ti=>2,
                "2060" or "3050" or "1660" or "1070"=>1,
                _=>0
            };
        }
        else if(c.Vendor==0x1002 && radeon.Success)
        {
            rank=radeon.Groups[1].Value switch {
                "9070" or "7900" or "6950" or "6900"=>4,
                "9060" or "7800" or "7700" or "6800"=>3,
                "7600" or "6750" or "6700" or "6650" or "6600" or "5700"=>2,
                "5600" or "590" or "580"=>1,
                _=>0
            };
        }
        else if(c.Vendor==0x8086 && Regex.IsMatch(name,@"\bARC\b"))
            rank=Regex.IsMatch(name,@"\b(B580|B570|A770|A750)\b")?2:1;
        else rank=c.MemoryMiB>=7500?2:c.MemoryMiB>=5000?1:0;
        return Math.Max(0,rank-(mobile?1:0));
    }

    internal static int CpuTier(DisplayHardware hw,BenchmarkData.Score? single)
    {
        int ceiling=Band(hw.Threads,4,6,8,12,16);
        if(single!=null)return Math.Min(ceiling,Band(single.Value,340,430,525,625,775));
        // Use the generation when available. A high core count alone does not imply high IPC.
        string name=hw.Cpu.ToUpperInvariant();
        var zen=Regex.Match(name,@"RYZEN\s+(?:[3579]\s+(?:PRO\s+)?)(\d)\d{3}");
        var core=Regex.Match(name,@"\bI[3579]-(\d{1,2})\d{3}");
        int family=zen.Success?Band(int.Parse(zen.Groups[1].Value),1,3,5,7,9):
            core.Success?Band(int.Parse(core.Groups[1].Value),4,8,10,12,14):
            name.Contains("CORE(TM) ULTRA")||name.Contains("CORE ULTRA")||name.Contains("RYZEN AI")?4:2;
        return Math.Min(ceiling,family);
    }

    // Keep the automatic estimate visible even with a manual target selected.
    // Both use the same hardware, resolution and score snapshot. No second probe.
    internal static (Advice Selected, int AutoTarget, TargetLimits.Assessment Limits) Preview(DisplayHardware hw, VideoCard gpu,
        BenchmarkData.Results scores, int width, int height, string source, string goal, int target)
    {
        var automatic = Recommend(hw, gpu, scores, width, height, source, goal, 0);
        var selected = target == 0 || target == automatic.Target
            ? automatic : Recommend(hw, gpu, scores, width, height, source, goal, target);
        return (selected, automatic.Target, TargetLimits.Check(hw, gpu, scores, selected, automatic));
    }

    public static Advice Recommend(DisplayHardware hw,VideoCard gpu,BenchmarkData.Results scores,
        int width,int height,string source,string goal,int target)
    {
        if(target==0)
        {
            // Auto targets are estimates, never a frame cap. Try higher targets only
            // when a realistic display, CPU and rendering budget support them.
            Advice At(int fps)=>Recommend(hw,gpu,scores,width,height,source,goal,fps);
            var baseline=At(60);
            if(TargetLimits.ExceedsRefresh(hw.Hertz,60) || hw.RamMiB is >0 and <15360)return At(30);
            bool higher=goal!="detail"&&baseline.CpuTier>=3&&baseline.GpuTier>=3&&hw.RamMiB>=15360;
            foreach(int fps in higher?new[]{120,90}:Array.Empty<int>())
            {
                if(hw.Hertz<=1||TargetLimits.ExceedsRefresh(hw.Hertz,fps))continue;
                var candidate=At(fps);
                if(!TargetLimits.Fits(hw,gpu,candidate) || candidate.Quality<2)continue;
                int need=fps==120?4:3;
                if(!candidate.Generation)need++;
                if(candidate.GpuTier>=need && (fps==90 || candidate.CpuTier>=4))return candidate;
            }
            return TargetLimits.Fits(hw,gpu,baseline)?baseline:At(30);
        }
        if(width is <640 or >16384 || height is <480 or >16384 || goal is not ("balanced" or "speed" or "detail") ||
           target is not (30 or 60 or 90 or 120))
            throw new ArgumentException(Pick("请确认分辨率和性能目标。","Check the resolution and performance target."));
        List<string> notes=[];
        int cpu=CpuTier(hw,scores.Cpu);
        int graphics=scores.Gpu switch {
            {Test:"Steel Nomad DX12"} n=>Band(n.Value,1100,1900,3200,4900,7500),
            {Test:"Time Spy Graphics"} n=>Band(n.Value,5100,8000,12500,18000,26000),
            _=>ModelTier(gpu)
        };
        if(scores.Cpu==null)notes.Add("cpuEstimate");
        if(scores.Gpu==null)notes.Add("gpuEstimate");
        if(gpu.MemoryMiB<=0)notes.Add("unknownVram");
        else if(gpu.MemoryMiB<3600)notes.Add("shared");
        if(hw.RamMiB<15360)notes.Add("ram");
        if(TargetLimits.ExceedsRefresh(hw.Hertz,target))notes.Add("refresh");
        double mp=(long)width*height/1e6;
        int pressure=mp switch {>10=>3,>5=>2,>2.5=>1,_=>0};
        // 591.74 is a conservative DLSS 4.5 driver floor for this profile.
        bool dlss=gpu.Vendor==0x10de && gpu.Rtx>=20 && hw.Dlss && scores.Support.SuperResolution && gpu.Driver>=59174;
        if(gpu.Rtx>=20&&!dlss)notes.Add(gpu.Driver<59174?"driver":"noDlss");
        if(dlss&&gpu.Rtx>=40&&hw.Scheduling!=2)notes.Add("hags");
        int speed=goal=="speed"?1:goal=="detail"?-1:0;
        int budget=Math.Max(0,(int)Math.Min(gpu.MemoryMiB*0.88,gpu.MemoryMiB-512));
        bool fg=dlss&&hw.FrameGeneration&&scores.Support.FrameGeneration&&hw.Scheduling==2&&gpu.Rtx>=40&&target>=90&&
            graphics>=2&&cpu>=2&&gpu.MemoryMiB>=7500&&hw.RamMiB>=15360;
        int frameCost=target switch{120 when !fg=>2,90 when !fg=>1,30=>-1,_=>0};
        int scale=100;
        if(dlss)
        {
            int load=pressure+frameCost+speed+(graphics<=2?1:0);
            scale=load switch
            {
                <=0 when graphics>=4 && mp<4=>100,
                >=3 when height>=1800=>50,
                >=2 when height>=1300=>59,
                _=>67
            };
        }
        double internalMp=mp*scale*scale/10000;
        int resCost=internalMp switch {>8=>3,>4.6=>2,>2.35=>1,_=>0};
        int rank=Math.Clamp(graphics-resCost-frameCost-speed,0,5);
        if(hw.RamMiB<15360)rank=Math.Min(rank,1);
        if(gpu.MemoryMiB<3600 || graphics==0)rank=0;
        if(cpu<rank-1){rank=cpu+1;notes.Add("cpuLimit");}
        if(pressure>0)notes.Add("resolution");
        int textureCap=Band((int)gpu.MemoryMiB,3600,5400,7500,10240,14500);
        int textures=Math.Min(textureCap,Math.Min(5,rank+1));
        bool rt=rank>=3 && graphics>=3 && gpu.MemoryMiB>=7500 &&
            (gpu.Rtx>=30 || gpu.Vendor==0x1002&&Regex.IsMatch(gpu.Name,@"\bRX\s*[679]\d{3}",RegexOptions.IgnoreCase));
        bool enhanced=rt&&rank>=4&&gpu.MemoryMiB>=11000;
        int Estimate() => 1900+new[]{720,1150,1850,2650,3750,5200}[textures]+rank*230+
            (int)Math.Ceiling(160*mp+220*internalMp)+(rt?850:0)+(enhanced?850:0)+(fg?650:0);
        // First cut optional effects, then texture pools, then geometry/simulation.
        bool limited=Estimate()>budget||textureCap<rank;
        if(Estimate()>budget)enhanced=false;
        if(Estimate()>budget)rt=false;
        if(Estimate()>budget&&fg)
        {
            // Recalculate without generated frames instead of retaining a
            // quality tier that assumed an unavailable frame-rate multiplier.
            var revised=Recommend(hw,gpu,scores with {Support=scores.Support with {FrameGeneration=false,MultiFrame=false}},
                width,height,source,goal,target);
            return revised with{VramLimit=true,Notes=revised.Notes.Append("vram").Distinct().ToArray()};
        }
        while(Estimate()>budget&&textures>0)textures--;
        while(Estimate()>budget&&rank>0)rank--;
        // The slower target may initially choose higher internal resolution.
        // Retry the same supported DLSS scales before rejecting it for memory.
        while(dlss && gpu.MemoryMiB>0 && Estimate()>budget && scale>50)
        {
            scale=scale>67?67:scale>59?59:50;
            internalMp=mp*scale*scale/10000;
        }
        if(limited && gpu.MemoryMiB>0)notes.Add("vram");
        if(Estimate()>budget && gpu.MemoryMiB>0)notes.Add("overBudget");
        int simulation=Math.Max(0,Math.Min(rank,cpu-(target>60&&!fg?1:0)));
        int shadows=Math.Max(0,rank-(goal=="speed"||mp>6&&rank<5?1:0));
        bool dynamic=fg&&scores.Support.MultiFrame&&gpu.Rtx==50&&target>=120&&hw.Hertz>=120&&gpu.Driver>=59597;
        return new(width,height,source,target,goal,cpu,graphics,rank,textures,simulation,shadows,budget,Estimate(),limited,
            rt,enhanced,rt&&dlss&&hw.RayReconstruction&&scores.Support.RayReconstruction,fg,dynamic,dlss,dlss?(scale==100?"AA":scale+"%"):"Off",notes.ToArray()){RasterScale=scale};
    }
}
