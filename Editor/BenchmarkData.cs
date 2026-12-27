using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Pywel;

// Only these public, hardware-independent pages are requested. Match the PC's
// model locally. Never submit a hardware ID, a benchmark file, or the user's save.
internal static class BenchmarkData
{
    internal sealed record Score(int Value,string Test,string Source,string? Date=null);
    internal sealed record Support(bool SuperResolution,bool RayReconstruction,bool FrameGeneration,bool MultiFrame,bool Neural);
    internal sealed record Results(Score? Cpu,Score? Gpu,Score? PublicCpu,Score? PublicGpu,Support Support,bool OnlineDlss,bool Requested);
    internal const string CpuChart="https://valid.x86.fr/bench/1";
    internal const string GpuChart="https://benchmarks.ul.com/compare/best-gpus";
    internal const string DlssChart="https://www.nvidia.com/en-us/geforce/technologies/dlss/";
    const int MaxPage=3*1024*1024;
    static readonly HttpClient Client=new(new HttpClientHandler
    {
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.All
    }) { Timeout=TimeSpan.FromSeconds(9),MaxResponseContentBufferSize=MaxPage };
    static readonly Dictionary<string,(DateTime Time,string Text)> Cache=[];
    static readonly TimeSpan Timeout=TimeSpan.FromMilliseconds(400);

    static async Task<string> Fetch(string url)
    {
        lock(Cache)if(Cache.TryGetValue(url,out var cached)&&DateTime.UtcNow-cached.Time<TimeSpan.FromHours(6))return cached.Text;
        try
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            request.Headers.UserAgent.ParseAdd(PywelBuild.UserAgent + " (Windows; optional benchmark lookup)");
            using var response=await Client.SendAsync(request,HttpCompletionOption.ResponseContentRead,timeout.Token).ConfigureAwait(false);
            if(!response.IsSuccessStatusCode||response.Content.Headers.ContentLength>MaxPage)return "";
            string text=await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            if(text.Length>MaxPage)return "";
            lock(Cache)Cache[url]=(DateTime.UtcNow,text);
            return text;
        }
        catch(Exception e) when(e is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException or ArgumentException){return "";}
    }

    static string Model(string text,bool cpu)
    {
        text=WebUtility.HtmlDecode(text).ToUpperInvariant().Replace("(R)","").Replace("(TM)","").Replace("™","").Replace("®","");
        if(cpu)
        {
            text=Regex.Replace(text,@"^(?:\d+(?:ST|TH|RD|ND)\s+GEN\s+)|\s*@.*|\s+\d+-CORE\s+PROCESSOR.*|\s+WITH\s+RADEON.*|\bCPU\b|\bPROCESSOR\b","");
        }
        else
        {
            // UL calls a mobile GeForce e.g. "NVIDIA RTX 4060 (notebook)".
            // DXGI reports "NVIDIA GeForce RTX 4060 Laptop GPU".
            text=Regex.Replace(text,@"\b(?:GEFORCE|GPU)\b|\b\d+\s*GB\b","").Replace("NOTEBOOK","LAPTOP");
            text=Regex.Replace(text,@"(?<=\d)\s+GRAPHICS\s*$","");
        }
        return Regex.Replace(text,"[^A-Z0-9]","");
    }
    static int? MatchScore(IEnumerable<(string Name,int Score)> rows,string model,bool cpu,long memory=0)
    {
        string target=Model(model,cpu);
        if(target.Length<6)return null;
        var candidates=rows.Where(x=>x.Score>0&&Model(x.Name,cpu)==target).ToArray();
        if(!cpu)
        {
            // Prefer a tagged VRAM match. If none exists, only use an unmarked
            // result and never substitute the known 16 GB score for an 8 GB GPU.
            var variants=candidates.Select(c=>(c.Score,Capacity:Regex.Match(c.Name,@"\b(\d+)\s*GB\b",RegexOptions.IgnoreCase))).ToArray();
            var exact=variants.Where(x=>x.Capacity.Success&&int.TryParse(x.Capacity.Groups[1].Value,out int size)&&
                size==Math.Round(memory/1024.0)).ToArray();
            if(exact.Length>0)return exact.Length==1?exact[0].Score:null;
            var unmarked=variants.Where(x=>!x.Capacity.Success).ToArray();
            return unmarked.Length==1?unmarked[0].Score:null;
        }
        return candidates.Length==1?candidates[0].Score:null;
    }

    internal static int? PublicCpu(string html,string model)
    {
        if(!html.Contains("2017.1")||!html.Contains("CPU-Z Benchmark"))return null;
        var rows=Regex.Matches(html,@"class=[""']disp-tabcell pns[""']>\s*<span>([^<>]{1,160})</span>[^#]{0,300}?<span>(\d{2,4})</span>",
            RegexOptions.IgnoreCase,Timeout);
        return MatchScore(rows.Select(r=>(r.Groups[1].Value,int.Parse(r.Groups[2].Value))),model,true);
    }

    internal static int? PublicGpu(string html,VideoCard card)
    {
        if(!html.Contains("3DMark Steel Nomad",StringComparison.OrdinalIgnoreCase))return null;
        var rows=new List<(string,int)>();
        foreach(var row in html.Split("</tr>",StringSplitOptions.RemoveEmptyEntries))
        {
            if(row.Length>8000||!row.Contains("/hardware/gpu/"))continue;
            var name=Regex.Match(row,@"href=['""]/hardware/gpu/[^'""]+['""]>([^<>]{1,160})</a>",RegexOptions.IgnoreCase,Timeout);
            var score=Regex.Match(row,@"class=['""]bar-score['""]>\s*(\d{2,6})\s*</span>",RegexOptions.IgnoreCase,Timeout);
            if(name.Success&&score.Success)rows.Add((name.Groups[1].Value,int.Parse(score.Groups[1].Value)));
        }
        return MatchScore(rows,card.Name,false,card.MemoryMiB);
    }

    internal static Support? PublicCapabilities(string html,int generation)
    {
        if(generation==0)return null;
        foreach(var table in html.Split("</table>"))
        {
            int start=table.LastIndexOf("<table",StringComparison.OrdinalIgnoreCase);
            if(start<0||table.Length-start>60000||!table[start..].Contains("DLSS Super Resolution"))continue;
            int column=-1;
            var values=new Dictionary<string,bool>();
            foreach(var row in table[start..].Split("</tr>"))
            {
                var cells=Regex.Matches(row,@"data-cell-value=""([^""]{0,600})""",RegexOptions.IgnoreCase,Timeout)
                    .Select(m=>Regex.Replace(WebUtility.HtmlDecode(m.Groups[1].Value),@"\s+"," ").Trim()).ToArray();
                int index=Array.IndexOf(cells,$"GeForce RTX {generation} Series");
                if(index>=0){column=index+1;continue;}
                if(column<1||cells.Length<=column)continue;
                if(cells[column]=="-"||cells[column].Contains("fa-check"))values[cells[0]]=cells[column]!="-";
            }
            if(values.TryGetValue("DLSS Super Resolution",out bool sr) &&
               values.TryGetValue("DLSS Ray Reconstruction",out bool rr) &&
               values.TryGetValue("DLSS Frame Generation",out bool fg) &&
               values.TryGetValue("DLSS Dynamic Multi Frame Generation",out bool mfg) &&
               values.TryGetValue("DLSS 3D-Guided Neural Rendering",out bool nr))
                return new(sr,rr,fg,mfg,nr);
        }
        return null;
    }

    static XDocument XmlEntry(ZipArchive zip,string name)
    {
        var entry=zip.GetEntry(name);
        if(entry==null||entry.Length is <=0 or >1024*1024)throw new InvalidDataException();
        using var input=entry.Open();
        using var reader=XmlReader.Create(input,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1024*1024});
        return XDocument.Load(reader);
    }

    internal static Score? LocalGpu(string folder,VideoCard card)
    {
        if(!Directory.Exists(folder))return null;
        try
        {
            Score? spy=null;
            var files=new DirectoryInfo(folder).EnumerateFiles("*.3dmark-result").Where(f=>
                f.Length is >0 and <134217728 && (f.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))==0 &&
                Regex.IsMatch(f.Name,@"^3DMark-(?:SteelNomad|TimeSpy)-\d+-\d+\.3dmark-result$",RegexOptions.IgnoreCase))
                .OrderByDescending(f=>f.LastWriteTimeUtc).Take(64);
            foreach(var f in files)try
            {
                using var zip=ZipFile.OpenRead(f.FullName);
                if(zip.Entries.Count>100)continue;
                var info=XmlEntry(zip,"Arielle.xml");
                var models=info.Descendants().Where(n=>n.Element("name")?.Value=="adapter_name")
                    .Select(n=>n.Element("value")?.Value).Where(n=>!string.IsNullOrWhiteSpace(n)).Distinct().ToArray();
                if(models.Length!=1||Model(models[0]!,false)!=Model(card.Name,false))continue;
                var result=XmlEntry(zip,"Result.xml").Descendants("result").FirstOrDefault(r=>r.Element("passIndex")?.Value=="-1");
                if(result==null)continue;
                string date=f.LastWriteTime.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
                if(int.TryParse(result.Element("SteelNomadDx12GraphicsScore")?.Value,out int score)&&score is >0 and <=200000)
                    return new(score,"Steel Nomad DX12","local",date);
                if(spy==null&&int.TryParse(result.Element("TimeSpyPerformanceGraphicsScore")?.Value,out int graphics)&&graphics is >0 and <=500000)
                    spy=new(graphics,"Time Spy Graphics","local",date);
            }
            catch(Exception e) when(e is IOException or InvalidDataException or XmlException or UnauthorizedAccessException or ArgumentException){ }
            return spy;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){return null;}
    }

    internal static Score? LocalCpu(string folder,string cpu)
    {
        if(!Directory.Exists(folder)||Model(cpu,true).Length<6)return null;
        try
        {
            var names=new[]{Environment.MachineName+".txt","cpu-z.txt","cpuz.txt","cpuz_bench.txt"};
            foreach(var f in names.Select(k=>new FileInfo(Path.Combine(folder,k))).Where(f=>f.Exists&&f.Length is >0 and <4194304&&
                (f.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))==0).OrderByDescending(f=>f.LastWriteTimeUtc))
            {
                string text=File.ReadAllText(f.FullName);
                if(!text.Contains("CPU-Z",StringComparison.OrdinalIgnoreCase)||!text.Contains("17.01")||
                    !text.Split('\n').Any(line=>Model(Regex.Replace(line.Trim(),@"^(?:Specification|Name|Processor Name)\s*[:=]?\s*","",RegexOptions.IgnoreCase),true)==Model(cpu,true)))continue;
                var m=Regex.Match(text,@"(?im)^\s*(?:CPU\s+)?Single[ -]Thread(?:\s+Score)?[\s:=]+(\d{2,4})(?:[.,]\d+)?\s*$",RegexOptions.None,Timeout);
                if(m.Success)return new(int.Parse(m.Groups[1].Value),"CPU-Z 1T","local",f.LastWriteTime.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
            }
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or RegexMatchTimeoutException){ }
        return null;
    }

    public static async Task<Results> Get(DisplayHardware machine,VideoCard card,bool online)
    {
        string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var cpu=LocalCpu(docs,machine.Cpu);
        var gpu=LocalGpu(Path.Combine(docs,"3DMark"),card);
        Score? webCpu=null,webGpu=null;
        Support? nv=null;
        if(online)
        {
            var pages=await Task.WhenAll(Fetch(CpuChart),Fetch(GpuChart),card.Rtx==0?Task.FromResult(""):Fetch(DlssChart)).ConfigureAwait(false);
            try{ if(PublicCpu(pages[0],machine.Cpu) is int c)webCpu=new(c,"CPU-Z 1T","online"); }catch(RegexMatchTimeoutException){ }
            try{ if(PublicGpu(pages[1],card) is int g)webGpu=new(g,"Steel Nomad DX12","online"); }catch(RegexMatchTimeoutException){ }
            try{ nv=PublicCapabilities(pages[2],card.Rtx); }catch(RegexMatchTimeoutException){ }
        }
        int gen=card.Rtx;
        // Online data can narrow what we offer, never enable features on unsupported hardware.
        var support=new Support(machine.Dlss&&gen>=20&&nv?.SuperResolution!=false,
            machine.RayReconstruction&&gen>=20&&nv?.RayReconstruction!=false,
            machine.FrameGeneration&&gen>=40&&nv?.FrameGeneration!=false&&machine.Scheduling!=1,
            machine.FrameGeneration&&gen>=50&&nv?.MultiFrame!=false&&machine.Scheduling!=1,
            gen==50&&nv?.Neural!=false);
        return new(cpu??webCpu,gpu??webGpu,webCpu,webGpu,support,nv!=null,online);
    }
}
