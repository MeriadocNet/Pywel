using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using static CDSE.Core.Saves.Lang;
using static Pywel.ModFiles;

namespace Pywel;

internal sealed partial class ModManager
{
    internal sealed record Update(string Key,string Status,string Latest,string Reason,DateTimeOffset? Uploaded=null);
    internal sealed record Loader(string Version,string Link,string Digest,long Bytes,DateTimeOffset? Published);
    internal sealed record Progress(string Label,int Current,int Count,long Bytes=0,long Total=0,string? Mode=null);
    internal sealed record OnlineFile(NexusClient.Mod Mod,NexusClient.Release File);
    static readonly Loader Pinned=new(RewardGuard.LoaderVersion,RewardGuard.Source,RewardGuard.Digest,RewardGuard.LoaderArchiveBytes,null);
    public static int? Compare(string latest,string current)
    {
        static Version? Parse(string raw)
        {
            var s=raw.Trim().TrimStart('V','v');
            if(!Regex.IsMatch(s,@"^\d+(\.\d+){0,3}$"))return null;
            s+=string.Concat(Enumerable.Repeat(".0",3-s.Count(c=>c=='.')));
            return Version.TryParse(s,out var value)?value:null;
        }
        if(Ignore.Equals(latest.Trim(),current.Trim()) && current.Length>0)return 0;
        return Parse(latest) is { } a && Parse(current) is { } b ? a.CompareTo(b) : null;
    }
    // If GitHub rate limits the request, retain the known release and the bundled digest.
    internal static async Task<Loader> LoaderRelease(CancellationToken token,HttpMessageHandler? test=null)
    {
        try
        {
            using var http=new HttpClient(test??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})
                { Timeout=TimeSpan.FromSeconds(12), MaxResponseContentBufferSize=1<<20 };
            http.DefaultRequestHeaders.UserAgent.ParseAdd(PywelBuild.UserAgent);
            var data=await http.GetByteArrayAsync("https://api.github.com/repos/ThirteenAG/Ultimate-ASI-Loader/releases/latest",token);
            using var json=JsonDocument.Parse(data);
            var r=json.RootElement;
            string v=r.GetProperty("tag_name").GetString()?.TrimStart('v')??"";
            if(Compare(v,Pinned.Version) is not >0)return Pinned;
            string url=$"https://github.com/ThirteenAG/Ultimate-ASI-Loader/releases/download/v{v}/Ultimate-ASI-Loader_x64.zip";
            foreach(var asset in r.GetProperty("assets").EnumerateArray())
            {
                if(asset.GetProperty("browser_download_url").GetString()!=url ||
                   !asset.TryGetProperty("digest",out var sha))continue;
                var digest=sha.GetString()??"";
                long bytes=asset.GetProperty("size").GetInt64();
                if(bytes is >0 and <16777216 && Regex.IsMatch(digest,"^sha256:[0-9a-fA-F]{64}$"))
                    return new(v,url,digest[7..].ToUpperInvariant(),bytes,asset.GetProperty("updated_at").GetDateTimeOffset());
            }
        }
        catch(Exception e) when(!token.IsCancellationRequested && e is IOException or HttpRequestException or
            TaskCanceledException or KeyNotFoundException or JsonException or InvalidOperationException or FormatException){}
        return Pinned;
    }
    static bool Github(string url) => Uri.TryCreate(url,UriKind.Absolute,out var uri) &&
        uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="" &&
        uri.IdnHost is "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com";
    async Task PrepareLoader(Plan plan,ModReport scan,ModItem? item,Loader release,CancellationToken ct,Action<long,long>? progress)
    {
        if(item!=null && (item.Kind!="loader" || Compare(release.Version,item.Version) is not >0))
            throw new InvalidOperationException(Pick("没有可确认的新版加载器。","No verified newer loader is available."));
        if(item==null && scan.Items.Any(i=>i.Kind=="loader"))throw Changed();
        string path=Path.Combine(plan.Stage,"Ultimate-ASI-Loader_x64.zip");
        // Pinned and newer releases get the same redirect checks and idle timeout.
        await nexus.Fetch(release.Link,path,release.Bytes,Github,ct,progress);
        if(Hash(path)!=release.Digest)throw new InvalidDataException(Pick("加载器校验失败。","Loader checksum mismatch."));
        using var zip=ZipFile.OpenRead(path);
        var dll=zip.GetEntry("dinput8.dll")??throw Unsupported();
        if(dll.Length is <1 or >16777216)throw Unsupported();
        string staged=Path.Combine(plan.Stage,"loader.dll");
        await using(var stream=dll.Open())
        await using(var output=File.Create(staged))
            await NexusClient.CopyLimited(stream,output,dll.Length,ct);
        CheckNative(staged,true);
        var meta=FileVersionInfo.GetVersionInfo(staged);
        if(!ModInventory.IsLoader(meta)||Compare(release.Version,ModInventory.LoaderVersion(meta))!=0)throw Unsupported();
        AddPackage(plan,scan,[new("dinput8.dll",staged,Hash(staged),dll.Length,release.Published??dll.LastWriteTime)],
            "Ultimate ASI Loader",release.Version,0,null,item,true);
    }

    ModItem? DownloadTarget(ModReport scan,int id,string group,string? target)
    {
        if(!string.IsNullOrEmpty(target))
        {
            var item=Item(scan,target);
            return item.NexusId==id?item:throw Changed();
        }
        var candidates=scan.Items.Where(i=>i.NexusId==id).ToArray();
        if(candidates.Length<=1)return candidates.SingleOrDefault();
        var state=Read();
        candidates=candidates.Where(i=>group!=""&&state.Items.GetValueOrDefault(i.Key)?.Group==group).ToArray();
        if(candidates.Length!=1)throw new IOException(Pick("已安装该项目的多个变体。请从要替换的条目进入「查看文件」。",
            "Several variants are installed. Open Files from the specific installed mod to replace."));
        return candidates[0];
    }

    public async Task<object> Files(int id,string group,CancellationToken token,string? target=null)
    {
        var mod=await nexus.AllowedDetail(id,token);
        if(nexus.User==null)return new{mod,groups=Array.Empty<NexusClient.Group>(),versions=Array.Empty<NexusClient.Release>()};
        NexusClient.Group[] groups=[];
        NexusClient.Group? selected=null;
        try
        {
            groups=await nexus.Groups(mod,token);
            if(!mod.Updated.HasValue && groups.Length>0)mod=mod with {Updated=groups.Max(g=>g.Updated)};
            if(group==""&&!string.IsNullOrEmpty(target) && Read().Items.GetValueOrDefault(target) is {Group.Length:>0} link &&
                link.NexusId==id && groups.Any(g=>g.Id==link.Group))group=link.Group;
            selected=groups.FirstOrDefault(g=>g.Id==group);
            if(group!="" && selected==null)throw Changed();
            if(selected==null && mod.Primary>0)
            {
                var primary=await nexus.Primary(mod,token);
                selected=groups.FirstOrDefault(g=>g.Id==primary?.Group);
            }
            selected??=groups.FirstOrDefault();
            var item=DownloadTarget(Inspect(),id,selected?.Id??"",target);
            var versions=selected==null?[]:await nexus.Releases(mod,selected,token);
            return new{mod,groups,selected=selected?.Id,versions,targetKey=item?.Key};
        }
        catch(IOException ex) when(!token.IsCancellationRequested)
        {
            return new{mod,groups,selected=selected?.Id,versions=Array.Empty<NexusClient.Release>(),fileError=ex.Message};
        }
    }

    async Task<OnlineFile?> Latest(ModItem item,ModLibrary state,CancellationToken ct)
    {
        var mod=await nexus.AllowedDetail(item.NexusId,ct);
        var group=state.Items.GetValueOrDefault(item.Key)?.Group;
        NexusClient.Release? file;
        if(!string.IsNullOrEmpty(group))
        {
            var choice=(await nexus.Groups(mod,ct)).SingleOrDefault(g=>g.Id==group);
            if(choice==null)return null;
            file=(await nexus.Releases(mod,choice,ct)).FirstOrDefault();
        }
        else file=mod.MultipleMainFiles?null:await nexus.Primary(mod,ct);
        return file==null?null:new(mod,file);
    }
    internal static bool? Newer(ModItem item,ModBinding? known,NexusClient.Release file)
    {
        if(known is {FileId:>0} && known.Group==file.Group)
        {
            if(known.FileId==file.FileId)return false;
            if(known.Position is { } oldRank && file.Position is { } newRank && oldRank!=newRank)return newRank>oldRank;
            if(known.Released!=null && file.Uploaded!=null && file.Uploaded!=known.Released)return file.Uploaded>known.Released;
        }
        return Compare(file.Version,item.Version) switch { null=>null, >0=>true, _=>false };
    }
    async Task AddOnline(Plan plan,ModReport scan,OnlineFile online,ModItem? item,string? nxm,CancellationToken token,Action<long,long>? progress)
    {
        var f=online.File;
        string job=Path.Combine(plan.Stage,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(job);
        string archive=Path.Combine(job,"download");
        await nexus.Download(f,nxm,archive,token,progress);
        ModArchive.Asset[] files;
        if(f.ModId==NexusClient.DmmId && IsExecutable(archive))
            files=[new("DMM.exe",archive,Hash(archive),f.Size,f.Uploaded)];
        else files=ModArchive.Extract(archive,Path.Combine(job,"unpack"),token);
        AddPackage(plan,scan,files,online.Mod.Name,f.Version,f.ModId,f,item);

        static bool IsExecutable(string file)
        {
            using var stream=File.OpenRead(file);
            return stream.ReadByte()=='M'&&stream.ReadByte()=='Z';
        }
    }
    public async Task<Reservation> PrepareFile(int id,string group,long fileId,string? nxm,string? target,CancellationToken token,Action<Progress> report)
    {
        var scan=Inspect();
        var item=DownloadTarget(scan,id,group,target);
        var mod=await nexus.AllowedDetail(id,token);
        var set=(await nexus.Groups(mod,token)).SingleOrDefault(g=>g.Id==group)??throw Changed();
        var file=(await nexus.Releases(mod,set,token)).SingleOrDefault(f=>f.FileId==fileId)??throw Changed();
        var plan=Begin(scan);
        try
        {
            report(new(mod.Name,1,1));
            await AddOnline(plan,scan,new(mod,file),item,nxm,token,(n,total)=>report(new(mod.Name,1,1,n,total,nexus.TransferMode)));
            return plan.View();
        }
        catch{CancelPlan();throw;}
    }
    public async Task<Reservation> InstallLoader(CancellationToken ct,Action<Progress>? report=null)
    {
        var scan=Inspect();
        var plan=Begin(scan);
        try
        {
            await PrepareLoader(plan,scan,null,await LoaderRelease(ct),ct,
                (n,total)=>report?.Invoke(new("Ultimate ASI Loader",1,1,n,total,"single")));
            return plan.View();
        }
        catch{CancelPlan();throw;}
    }

    public async Task<object> Updates(string? key,bool download,CancellationToken ct,Action<Progress> report)
    {
        var scan=Inspect();
        var state=Read();
        var rows=string.IsNullOrEmpty(key)?scan.Items:[Item(scan,key)];
        var updates=new List<Update>();
        var skippedAdult=new HashSet<int>();
        Plan? plan=download?Begin(scan):null;
        Loader? loader=null;
        try
        {
            for(int i=0;i<rows.Length;i++)
            {
                ct.ThrowIfCancellationRequested();
                var row=rows[i];
                void Info(string status,string version="",string why="",DateTimeOffset? date=null)=>
                    updates.Add(new(row.Key,status,version,why,date));
                try
                {
                    report(new(DisplayName(row),i+1,rows.Length));
                    if(row.Conflict){Info("conflict","",Pick("文件冲突","File conflict"));continue;}
                    if(download && (row.DmmSource!=null || row.Kind=="manager") && dmmRunning())
                    {
                        Info("manual","",Pick("请先关闭 DMM。","Close DMM before updating."));continue;
                    }
                    if(row.Kind=="loader")
                    {
                        loader??=await LoaderRelease(ct);
                        var comparison=Compare(loader.Version,row.Version);
                        if(comparison==null){Info("select",loader.Version);continue;}
                        bool install=comparison>0;
                        if(install && plan!=null)await PrepareLoader(plan,scan,row,loader,ct,
                            (n,total)=>report(new(row.Name,i+1,rows.Length,n,total,"single")));
                        Info(install?"available":"current",loader.Version,loader==Pinned?
                            Pick("使用内置校验版本","Bundled verified version"):"GitHub",loader.Published);
                        continue;
                    }
                    if(row.NexusId<=0){Info(row.Kind is "guard" or "runtime"?"bundled":"unlinked");continue;}
                    if(skippedAdult.Contains(row.NexusId))throw new NexusClient.AdultNotConfirmed();
                    if(nexus.User==null)
                    {
                        var mod=await nexus.AllowedDetail(row.NexusId,ct);
                        Info(Compare(mod.Version,row.Version)>0?"login":"manual",mod.Version,Pick("连接 Nexus 后可核对安装文件。","Connect to compare the installed file."));
                        continue;
                    }
                    var latest=await Latest(row,state,ct);
                    if(latest==null){Info("select","",Pick("需要选择文件组。","Select a file group."));continue;}
                    var file=latest.File;
                    bool? newer=Newer(row,state.Items.GetValueOrDefault(row.Key),file);
                    if(newer!=true){Info(newer==null?"select":"current",file.Version,newer==null?
                        Pick("版本无法直接比较。","Versions cannot be compared."):"",file.Uploaded);continue;}
                    if(!file.CanDownload){Info("manual",file.Version,Pick("不支持管理器下载或扫描未通过。",
                        "Manager downloads unavailable or scan incomplete."),file.Uploaded);continue;}
                    if(plan!=null)
                    {
                        await AddOnline(plan,scan,latest,row,null,ct,(n,total)=>report(new(row.Name,i+1,rows.Length,n,total,nexus.TransferMode)));
                    }
                    Info("available",file.Version,"",file.Uploaded);
                }
                catch(NexusClient.AdultNotConfirmed e)
                {
                    skippedAdult.Add(row.NexusId);
                    Info("manual","",e.Message);
                }
                catch(NexusClient.AccessError e)
                {
                    ct.ThrowIfCancellationRequested();
                    var status=e.Status switch {401=>"login",403=>"manual",_=>"error"};
                    Info(status,"",e.Message);
                    if(e.Status is 401 or 429)
                    {
                        foreach(var skipped in rows.Skip(i+1))updates.Add(new(skipped.Key,status,"",e.Message));
                        break;
                    }
                }
                catch(OperationCanceledException) when(!ct.IsCancellationRequested)
                {
                    // A request-local timeout must not discard already verified updates in the batch.
                    Info("error","",Pick("此项请求超时，请稍后重试。","This request timed out. Try again later."));
                }
                catch(Exception e) when(!ct.IsCancellationRequested && e is IOException or InvalidDataException or InvalidOperationException or HttpRequestException or UnauthorizedAccessException or NotSupportedException)
                {
                    Info("error","",e is HttpRequestException?
                        Pick("网络请求失败，请稍后重试。","Network request failed. Try again later."):e.Message);
                }
            }
            ct.ThrowIfCancellationRequested();
            if(plan!=null)
            {
                foreach(var failed in updates.Where(x=>x.Status is "error" or "manual" or "login" or "select" or "conflict" or "unlinked"))
                    plan.Notes.Add(Pick("已跳过 ","Skipped ")+DisplayName(Item(scan,failed.Key))+" "+
                        (failed.Status=="unlinked"?Pick("未关联 Nexus","Not linked to Nexus"):failed.Reason));
                if(plan.Changes.Count==0){CancelPlan();plan=null;}
            }
            return new{updates,preview=plan?.View()};
        }
        catch{if(plan!=null)CancelPlan();throw;}
    }
}
