using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static CDSE.Core.Saves.Lang;
using static Pywel.ModFiles;

namespace Pywel;

internal sealed partial class ModManager : IDisposable
{
    readonly string home,game,bin,store;
    readonly NexusClient nexus;
    readonly Func<bool> running;
    readonly Func<bool> dmmRunning;
    readonly DmmSite? fixture;
    readonly LocalAssets.Profile installation;
    public NexusClient Nexus => nexus;
    public ModManager(string home,string local,HttpMessageHandler? http=null,Func<bool>? running=null,
        DmmSite? fixture=null,Func<bool>? dmmRunning=null)
    {
        this.home=home;
        installation=PerformanceService.Game(home);
        game=GameLocator.Validate(installation.game)??throw UnsafePath();
        bin=Path.Combine(game,"bin64");
        this.running=running??(()=>GameGuard.Running(Path.Combine(bin,"CrimsonDesert.exe")));
        this.dmmRunning=dmmRunning??ModInventory.DmmRunning;
        this.fixture=fixture;
        string tag=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(game.ToUpperInvariant())))[..24];
        store=Path.Combine(local,"PywelEditor","Mods",tag);
        nexus=new(http);
        nexus.LoadAdultPreference(local);
    }
    public void Dispose(){CancelPlan();nexus.Dispose();}
    internal void RestoreAdultWarning()
    {
        nexus.RestoreAdultWarning();
        DiscardSelections();
    }
    internal void DiscardSelections()
    {
        suggestions=null;
        CancelPlan();
    }
    string Record=>Path.Combine(store,"library.json");
    string Last=>Path.Combine(store,"last.json");
    string StateHash=>FileAt(Record)?Hash(Record):"";
    static IOException Changed()=>new(Pick("文件或游戏目录已经改变。请刷新列表后重试。","Files or installation changed. Refresh and retry."));
    static IOException Conflict(string name)=>new(Pick($"存在同名或被其他程序修改的文件，已保留原文件。{name}",
        $"A file conflicts with another installation or was modified. Preserved {name}."));
    // JSON deserialization loses the case-insensitive comparer used for Windows paths.
    static ModLibrary NormalizeLibrary(ModLibrary? data)
    {
        if(data?.Items==null||data.Items.Values.Any(binding=>binding?.Files==null))throw new JsonException();
        return data with { Items=data.Items.ToDictionary(p=>p.Key,p=>p.Value with {Files=new(p.Value.Files,Ignore)},Ignore) };
    }
    ModLibrary Read()
    {
        if(!Path.Exists(Record))return ModLibrary.Empty();
        if(!FileAt(Record))throw UnsafePath();
        try
        {
            return NormalizeLibrary(JsonSerializer.Deserialize<ModLibrary>(Text(Record,24<<20)??""));
        }
        catch(Exception e) when(e is JsonException or ArgumentException)
        {throw new InvalidDataException(Pick("MOD 清单损坏，已停止写入。请检查 library.json。","Invalid mod library. Check library.json before writing."));}
    }
    static void Save<T>(string dest,T value)
    {
        var parent=Path.GetDirectoryName(dest)!;
        Directory.CreateDirectory(parent);
        if(!Folder(parent) || (Path.Exists(dest) && !FileAt(dest)))throw UnsafePath();
        string temp=Path.Combine(parent,Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(value));
            File.Move(temp,dest,true);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    void VerifyGame(bool write=false,bool dmm=false)
    {
        if(!Folder(game)||!Folder(bin)||LocalAssets.Installed(home)!=installation)throw Changed();
        if(write && running())throw new IOException(Pick("请先退出游戏，再管理 MOD 文件。","Close the game before modifying mods."));
        if(write && dmm && dmmRunning())throw new IOException(Pick("请先关闭 DMM，避免两个管理器同时写入。","Close DMM before changing its files."));
    }
    public ModReport Inspect()
    {
        VerifyGame();
        var scan=ModInventory.Scan(game,Read(),nexus.User,running(),fixture);
        ApplyContentFlags(scan);
        return scan;
    }
    void ApplyContentFlags(ModReport scan)
    {
        // Local packages may be used offline. Preserve their Nexus classification
        // independently of consent, which can expire between scans or logins.
        foreach(var item in scan.Items)if(item.Adult)nexus.MarkAdult(item.NexusId);
        foreach(var item in scan.Items)
        {
            item.Adult=nexus.KnownAdult(item.NexusId);
            item.Locked=nexus.LockedAdult(item.NexusId);
        }
    }
    string DisplayName(ModItem item)=>nexus.LockedAdult(item.NexusId)?$"Nexus Mods · #{item.NexusId}":item.Name;
    internal ModReport ForDisplay(ModReport scan)
    {
        // Use on the outgoing report only. Internal checks still need the real
        // registered title for DMM identity and package conflict detection.
        ApplyContentFlags(scan);
        foreach(var item in scan.Items.Where(i=>i.Locked))
        {
            item.Name=DisplayName(item);
            item.RegisteredName=item.RegisteredAuthor=null;
            item.Aliases=[];
        }
        return scan;
    }
    public ModReport SetDmm(string? file)
    {
        VerifyGame();
        if(file!=null && DmmSite.Check(file,game)==null)
            throw new IOException(Pick("请选择已配置为当前游戏目录的 DMM.exe。","Choose DMM.exe configured for this installation."));
        Save(Record,Read() with{DmmExe=file});
        CancelPlan();
        return Inspect();
    }
    static ModItem Item(ModReport scan,string key) => scan.Items.SingleOrDefault(i=>Ignore.Equals(i.Key,key))??throw Changed();
    public async Task<ModReport> Bind(string key,int id,CancellationToken ct)
    {
        var item=Item(Inspect(),key);
        if(item.Kind is "manager" or "runtime" or "loader" or "guard" || id<0)throw UnsafePath();
        if(id!=0)await nexus.AllowedDetail(id,ct);
        VerifyGame();
        var state=Read();
        SetLink(state,item,id);
        Save(Record,state);
        CancelPlan();
        return Inspect();
    }

    // Resolve only names produced by the inventory or the restricted archive mapper.
    static readonly string[] BlockedExtensions=[".exe",".com",".bat",".cmd",".lnk",".scr",".msi",".ps1",".vbs",".js",".hta",".url",".reg",".pamt",".paz",".paver",".papgt",".save",".sys",".cpl"];
    string Resolve(string key,DmmSite? site)
    {
        if(!Safe(key))throw UnsafePath();
        if(key=="manager/DMM.exe" && site!=null)return Under(site.Folder,"DMM.exe");
        var parts=key.Split('/',2);
        if(parts.Length!=2)throw UnsafePath();
        var leaf=Strip(parts[1]);
        if(BlockedExtensions.Contains(Path.GetExtension(leaf),Ignore) || leaf.EndsWith(Disabled,StringComparison.OrdinalIgnoreCase))throw UnsafePath();
        return parts[0] switch
        {
            "bin"=>Under(bin,parts[1]),
            "lib" when site!=null && parts[1].Contains('/')=>Under(site.Mods,parts[1]),
            _=>throw UnsafePath()
        };
    }
    // The DMM executable itself is not a toggleable plugin. Never permit a second .exe target.
    internal string? Counterpart(string key,DmmSite? site)
    {
        string plain=Strip(key);
        if(Ext(plain) is not (".asi" or ".dll") &&
            !(plain.StartsWith("lib/") && plain.Count(c=>c=='/')==2 && Ext(plain)==".json"))return null;
        return Resolve(plain==key?key+Disabled:plain,site);
    }

    // Attempt every undo in reverse order even if Windows has locked one of the targets.
    internal sealed class Rollback
    {
        readonly Stack<(string Path,Action Undo)> steps=new();
        public void Add(string path,Action undo)=>steps.Push((path,undo));
        public void Run(Exception cause,string? recovery=null)
        {
            List<string> paths=[];
            List<Exception> errors=[cause];
            while(steps.TryPop(out var step))
            {
                try { step.Undo(); }
                catch(Exception error){paths.Add(step.Path);errors.Add(error);}
            }
            if(paths.Count==0)return;
            var message=Pick($"操作失败，有 {paths.Count} 项未能自动还原。请检查以下文件。",
                $"Operation failed. Could not restore {paths.Count} entries. Check these files.");
            if(recovery!=null)message+="\n"+Pick("恢复清单","Recovery manifest")+" · "+recovery;
            throw new IOException(message+"\n"+string.Join("\n",paths.Take(12)),new AggregateException(errors));
        }
    }
    public ModReport Toggle(string key,bool disable,string expectedHash)
    {
        var scan=Inspect();
        var item=Item(scan,key);
        if(!item.CanToggle || item.Disabled==disable || Hash(item.Path)!=expectedHash)throw Changed();
        if(!disable)nexus.RequireApproved(item.NexusId);
        VerifyGame(true,item.DmmSource!=null || item.Kind=="runtime");
        var state=Read();
        var binding=state.Items.GetValueOrDefault(item.Key);
        var keys=new List<string>{item.Key};
        bool Paired(string path)=>disable||binding?.Paused?.Contains(path,Ignore)==true;
        if(item.DmmSource!=null && scan.Dmm is { } site)
        {
            var folder="lib/"+Path.GetFileName(item.DmmSource)+"/";
            if(item.Kind=="asi")
            {
                var mirror=folder+(item.DmmPlugin??item.Filename);
                var existing=Resolve(mirror+(disable?"":Disabled),site);
                if(Paired(mirror)&&FileAt(existing)&&Hash(existing)==expectedHash)keys.Add(mirror);
            }
            if(item.Kind=="data")
            {
                foreach(var file in Directory.EnumerateFiles(item.DmmSource))
                {
                    string name=Path.GetFileName(file);
                    if(name.EndsWith(Disabled,StringComparison.OrdinalIgnoreCase)==disable)continue;
                    var other=folder+Strip(name);
                    if(Ignore.Equals(item.Key,other) || Path.GetExtension(Strip(name)).ToLowerInvariant() is not (".json" or ".asi"))continue;
                    if(Paired(other))keys.Add(other);
                }
            }
        }
        var paths=keys.Select(k=>(From:Resolve(k+(disable?"":Disabled),scan.Dmm),To:Resolve(k+(disable?Disabled:""),scan.Dmm))).ToArray();
        foreach(var pair in paths)
            if(!FileAt(pair.From)||Path.Exists(pair.To))throw Conflict(Path.GetFileName(pair.To));
        var undo=new Rollback();
        try
        {
            foreach(var p in paths)
            {
                File.Move(p.From,p.To,false);
                undo.Add(p.To,()=>File.Move(p.To,p.From,false));
            }
            if(item.Kind=="data"||item.Kind=="asi"&&item.DmmSource!=null)
            {
                binding??=new(item.Name,item.Version,item.Adult?item.NexusId:0,"",0,null,new(Ignore),Adult:item.Adult);
                state.Items[item.Key]=binding with {Paused=disable?keys.ToArray():null};
                Save(Record,state);
            }
        }
        catch(Exception failure)
        {
            undo.Run(failure);
            throw;
        }
        CancelPlan();
        return Inspect();
    }

    internal sealed record Operation(string Key,string Before,string After,string? Temp,long Ticks);
    internal sealed class Plan(string staging,string stateHash,ModLibrary next,DmmSite? site)
    {
        public readonly string Ticket=Guid.NewGuid().ToString("N");
        public readonly string Stage=staging,PreviousHash=stateHash;
        public readonly ModLibrary Next=next;
        public readonly DmmSite? Site=site;
        public readonly List<Operation> Changes=[];
        public readonly HashSet<string> Affected=new(Ignore);
        public readonly List<string> Notes=[];
        public readonly List<string> Names=[];
        public bool Restoring;
        public Reservation View()=>new(Ticket,Names.ToArray(),Notes.ToArray(),Changes.Count,Changes.Count(c=>c.Before!=""),
            Changes.Take(160).Select(c=>new PreviewFile(c.Key,c.Before==""?"add":c.After==""?"remove":"replace")).ToArray(),
            Changes.Any(c=>c.Key.StartsWith("lib/")),Changes.Any(c=>Path.GetExtension(Strip(c.Key)).ToLowerInvariant() is ".dll" or ".exe" or ".asi"));
    }
    internal sealed record PreviewFile(string Key,string Action);
    internal sealed record Reservation(string Ticket,string[] Names,string[] Notes,int Count,int Replacing,PreviewFile[] Files,bool Library,bool Native);
    sealed record SavedChange(string Key,string Before,string After,long Ticks,int Index);
    sealed record Backup(string Id,DateTimeOffset Created,ModLibrary State,SavedChange[] Changes,string? Library,string? Manager,
        string[]? Affected=null);
    Plan? pending;
    static void Clear(string path)
    {
        try
        {
            if(new DirectoryInfo(path) is {Exists:true} d && d.Name.StartsWith("stage-",StringComparison.Ordinal)
                && Guid.TryParseExact(d.Name[6..],"N",out _) && Folder(path))d.Delete(true);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
    }
    public void CancelPlan()
    {
        if(pending!=null)Clear(pending.Stage);
        pending=null;
    }
    Plan Begin(ModReport scan)
    {
        CancelPlan();
        var stage=Directory.CreateDirectory(Path.Combine(store,"stage-"+Guid.NewGuid().ToString("N")));
        if(!Folder(store)||!Folder(stage.FullName))throw UnsafePath();
        return pending=new(stage.FullName,StateHash,Read(),scan.Dmm);
    }
    public bool HasBackup=>FileAt(Last);
    IEnumerable<int> AdultTargets(Plan plan)
    {
        foreach(string key in plan.Affected)
        {
            if(!plan.Next.Items.TryGetValue(key,out var binding)||binding.NexusId<=0)continue;
            if(binding.Adult)nexus.MarkAdult(binding.NexusId);
            if(nexus.KnownAdult(binding.NexusId))yield return binding.NexusId;
        }
    }
    internal async Task<Reservation> ReviewRestore(CancellationToken ct)
    {
        var preview=RestorePlan();
        try
        {
            foreach(var id in AdultTargets(pending!).Distinct())
                if(!await nexus.ConfirmKnownAdult(id,ct))throw new NexusClient.AdultNotConfirmed();
            ct.ThrowIfCancellationRequested();
            return preview;
        }
        catch {CancelPlan();throw;}
    }
    public Reservation RestorePlan()
    {
        var scan=Inspect();
        var plan=Begin(scan);
        try { return RestorePlan(scan,plan); }
        catch { CancelPlan();throw; }
    }
    Reservation RestorePlan(ModReport scan,Plan plan)
    {
        var backup=JsonSerializer.Deserialize<Backup>(Text(Last,32<<20)??"")??throw Changed();
        if(!Guid.TryParseExact(backup.Id,"N",out _) || backup.Changes is not { Length:>0 })throw Changed();
        if(backup.Changes.Any(c=>c.Key.StartsWith("lib/") || c.Key.StartsWith("manager/")) &&
            (scan.Dmm==null|| !GameLocator.Same(backup.Library,scan.Dmm.Mods)|| !GameLocator.Same(backup.Manager,scan.Dmm.Folder)))throw Changed();
        foreach(var entry in backup.Changes)
        {
            string? old=entry.Before.Length==0?null:Under(store,$"backups/{backup.Id}/{entry.Index}.bak");
            if(old!=null && (!FileAt(old)||Hash(old)!=entry.Before))throw Changed();
            string target=Resolve(entry.Key,scan.Dmm);
            if((FileAt(target)?Hash(target):"")!=entry.After)throw Changed();
            plan.Changes.Add(new(entry.Key,entry.After,entry.Before,old,entry.Ticks));
        }
        var previous=NormalizeLibrary(backup.State);
        // Only roll back bindings changed by this deployment. An unrelated mod may since have been
        // linked to Nexus or disabled. Older manifests identify their owners through the changed files.
        if(backup.Affected!=null)plan.Affected.UnionWith(backup.Affected);
        else
        {
            var files=backup.Changes.Select(change=>Strip(change.Key)).ToHashSet(Ignore);
            foreach(var (key,binding) in previous.Items.Concat(plan.Next.Items))
                if(files.Contains(key)||binding.Files.Keys.Any(files.Contains))plan.Affected.Add(key);
        }
        foreach(var key in plan.Affected)
        {
            if(previous.Items.TryGetValue(key,out var binding))plan.Next.Items[key]=binding;
            else plan.Next.Items.Remove(key);
        }
        plan.Names.Add(Pick("还原上次部署","Restore last deployment")+" · "+backup.Created.LocalDateTime.ToString("g"));
        plan.Restoring=true;
        return plan.View();
    }

    static void CopyChecked(string source,string to,string hash,long ticks,bool replace)
    {
        string dir=Path.GetDirectoryName(to)!;
        Directory.CreateDirectory(dir);
        if(!Folder(dir))throw UnsafePath();
        string tmp=Path.Combine(dir,".pywel-"+Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            File.Copy(source,tmp,false);
            if(Hash(tmp)!=hash)throw Changed();
            if(ticks>0)File.SetLastWriteTimeUtc(tmp,new DateTime(ticks,DateTimeKind.Utc));
            File.Move(tmp,to,replace);
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public ModReport Commit(string ticket)
    {
        var plan=pending;
        if(plan==null || ticket!=plan.Ticket || plan.Changes.Count==0 || plan.PreviousHash!=StateHash)throw Changed();
        foreach(var modId in AdultTargets(plan))nexus.RequireApproved(modId);
        bool external=plan.Changes.Any(c=>!c.Key.StartsWith("bin/")||Ignore.Equals(Strip(c.Key),"bin/DmmRuntime.asi"));
        VerifyGame(true,external);
        var site=Inspect().Dmm;
        if(site!=plan.Site)throw Changed();
        var before=Read();
        string id=Guid.NewGuid().ToString("N");
        string backup=Under(store,"backups/"+id);
        var saved=new List<SavedChange>();
        var seen=new HashSet<string>(Ignore);
        string BackupFile(int i)=>Path.Combine(backup,i+".bak");
        void Verify(Operation c,string path)
        {
            if((FileAt(path)?Hash(path):"")!=c.Before || Directory.Exists(path) ||
                (c.Temp!=null && Hash(c.Temp)!=c.After))throw Changed();
            if(c.After!=""&&Path.Exists(Counterpart(c.Key,site)))throw Conflict(c.Key);
        }
        foreach(var c in plan.Changes)
        {
            string path=Resolve(c.Key,site);
            if(!seen.Add(path))throw Conflict(c.Key);
            Verify(c,path);
            int index=saved.Count;
            long ticks=c.Before==""?0:File.GetLastWriteTimeUtc(path).Ticks;
            if(c.Before!="")CopyChecked(path,BackupFile(index),c.Before,ticks,false);
            saved.Add(new(c.Key,c.Before,c.After,ticks,index));
        }
        var meta=new Backup(id,DateTimeOffset.UtcNow,before,saved.ToArray(),site?.Mods,site?.Folder,plan.Affected.ToArray());
        string manifest=Path.Combine(backup,"changes.json");
        Save(manifest,meta);
        int done=0;
        var undo=new Rollback();
        try
        {
            VerifyGame(true,external);
            if(plan.PreviousHash!=StateHash)throw Changed();
            foreach(var c in plan.Changes)
            {
                string path=Resolve(c.Key,site);
                Verify(c,path);
                if(c.Temp!=null)CopyChecked(c.Temp,path,c.After,c.Ticks,c.Before!="");
                else File.Delete(path);
                var step=saved[done++];
                undo.Add(path,()=>
                {
                    string target=Resolve(step.Key,site);
                    string current=FileAt(target)?Hash(target):"";
                    if(current==step.Before)return;
                    if(current!=step.After)throw Changed();
                    if(step.Before=="")File.Delete(target);
                    else CopyChecked(BackupFile(step.Index),target,step.Before,step.Ticks,step.After!="");
                });
            }
            if(plan.PreviousHash!=StateHash)throw Changed();
            Save(Record,plan.Next);
            undo.Add(Record,()=>
            {
                if(StateHash!=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(plan.Next))))throw Changed();
                if(plan.PreviousHash=="")File.Delete(Record);
                else Save(Record,before);
            });
            Save(Last,meta);
        }
        catch(Exception failure)
        {
            undo.Run(failure,manifest);
            throw;
        }
        finally {CancelPlan();}
        return Inspect();
    }
}
