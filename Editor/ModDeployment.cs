using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Pywel.ModFiles;
using static CDSE.Core.Saves.Lang;
using Asset = Pywel.ModArchive.Asset;

namespace Pywel;

internal sealed partial class ModManager
{
    static readonly string[] ConfigFiles=[".ini",".cfg",".toml",".yaml",".yml"];
    static readonly string[] PluginFolders=["plugins","scripts","mods","update"];
    static readonly string[] PluginData=[".ini",".cfg",".toml",".yaml",".yml",".json",".xml",".txt",".png",".dds",".webp",".jpg",
        ".ttf",".otf",".bin",".dat",".csv",".pak",".wav",".png",".bmp",".res",".mo",".po"];
    static InvalidDataException Unsupported()=>new(Pick(
        "无法安全确定包内文件的安装位置。请选择单个 ASI 插件包，或交由 DMM 处理含有多种方案的安装包。",
        "No unambiguous installation layout. Choose one ASI plugin or use DMM for multi-option packages."));
    static string Ext(string name)=>Path.GetExtension(name).ToLowerInvariant();
    static bool Doc(string name)
    {
        var leaf=Path.GetFileName(name);
        return leaf.StartsWith("readme",StringComparison.OrdinalIgnoreCase) ||
            leaf.StartsWith("license",StringComparison.OrdinalIgnoreCase) || leaf.StartsWith("third_party",StringComparison.OrdinalIgnoreCase) ||
            leaf.StartsWith("说明",StringComparison.Ordinal) || name.StartsWith("__MACOSX/",StringComparison.OrdinalIgnoreCase) ||
            Ext(name) is ".md" or ".pdf" || leaf is ".DS_Store" or "Thumbs.db";
    }
    static Asset[] Normalize(Asset[] input)
    {
        var files=input.Where(a=>!Doc(a.Name)).ToArray();
        if(files.Length==0)throw Unsupported();
        while(files[0].Name.IndexOf('/') is >0 and var slash)
        {
            var p=files[0].Name[..slash];
            if(Ignore.Equals(p,"bin64") || PluginFolders.Contains(p,Ignore) || Regex.IsMatch(p,@"^\d{4}$") ||
                !files.All(a=>a.Name.StartsWith(p+"/",StringComparison.OrdinalIgnoreCase)))break;
            files=files.Select(a=>a with{Name=a.Name[(p.Length+1)..]}).ToArray();
        }
        return files.Select(a=>a.Name.StartsWith("bin64/",StringComparison.OrdinalIgnoreCase) ?
            a with{Name=a.Name[6..]}:a).ToArray();
    }
    static string LibraryName(string title)
    {
        var s=new string(title.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c).Take(105).ToArray()).Trim().TrimEnd('.');
        if(!Safe(s) || s[0] is '.' or '_')throw Unsupported();
        return s;
    }
    static bool DataFile(string name) => Regex.IsMatch(name,@"(?:^|/)(?:\d{4}|character|gamedata|ui|texture|sound|effect|actionchart)/",RegexOptions.IgnoreCase) ||
        Ext(name) is ".json" or ".dds" or ".pac" or ".pab" or ".papp" or ".xml" or ".pac_xml" or ".pam" or ".prefab";

    string AddPackage(Plan plan,ModReport scan,Asset[] input,string title,string version,int nexusId,
        NexusClient.Release? release,ModItem? selected,bool loader=false)
    {
        if(selected?.Conflict==true)throw Conflict(selected.Key);
        var assets=Normalize(input);
        var targets=new Dictionary<string,Asset>(Ignore);
        void Target(string key,Asset asset)
        {
            if(!Safe(key)||!targets.TryAdd(key,asset))throw Conflict(key);
        }
        string main;
        if(loader)
        {
            if(selected!=null && selected.Kind!="loader" || assets.Length!=1)throw Unsupported();
            main=selected?.Key??"bin/winmm.dll";
            Target(main,assets[0]);
        }
        else if(nexusId==NexusClient.DmmId)
        {
            if(plan.Site==null || selected?.Kind!="manager")throw new IOException(Pick("请先在管理器中指定 DMM.exe。","Select DMM.exe in the manager first."));
            var app=assets.SingleOrDefault(a=>Ignore.Equals(Path.GetFileName(a.Name),"DMM.exe"))??throw Unsupported();
            CheckNative(app.Temp,false);
            var info=FileVersionInfo.GetVersionInfo(app.Temp);
            if(info.ProductName?.Contains("Definitive Mod Manager",StringComparison.OrdinalIgnoreCase)!=true)throw Unsupported();
            main="manager/DMM.exe";
            Target(main,app);
            plan.Notes.Add(Pick("仅更新 DMM 主程序，保留配置。重开 DMM 并重新挂载以同步运行插件。",
                "Only the DMM executable will be updated. Reopen DMM and remount to refresh the runtime."));
        }
        else
        {
            if(assets.Any(a=>BlockedExtensions.Contains(Ext(a.Name),Ignore)||Ext(a.Name) is ".dll" or ".disabled" || !Safe(a.Name)))throw Unsupported();
            var plugins=assets.Where(a=>Ext(a.Name)==".asi").ToArray();
            if(plugins.Length>1)throw Unsupported();
            var plugin=plugins.SingleOrDefault();
            bool needsLibrary=plugin==null || assets.Any(a=>Regex.IsMatch(a.Name,@"(?:^|/)\d{4}/") ||
                Ignore.Equals(Path.GetFileName(a.Name),"mod.json") && assets.Any(x=>Ext(x.Name)==".json" && !Ignore.Equals(x.Name,a.Name)));
            string? library=selected?.DmmSource!=null ? Path.GetFileName(selected.DmmSource) : needsLibrary?LibraryName(title):null;
            if(library!=null && plan.Site==null)
                throw new IOException(Pick("此包包含 DMM 数据文件。请先指定已配置的 DMM.exe。","This package needs DMM. Choose a configured DMM.exe first."));
            if(plugin!=null)
            {
                CheckNative(plugin.Temp,true);
                var filename=Path.GetFileName(plugin.Name);
                if(Ignore.Equals(filename,RewardGuard.Name) || Ignore.Equals(filename,"DmmRuntime.asi"))throw Unsupported();
                if(selected!=null)
                {
                    if(selected.Kind!="asi")throw Conflict(filename);
                    if(!Ignore.Equals(filename,selected.Filename))
                    {
                        bool matchesLibrary=Ignore.Equals(selected.DmmPlugin,filename);
                        bool renamedSingle=selected.DmmPlugin!=null && !selected.MultiplePlugins && release!=null &&
                            selected.RegisteredName!=null && selected.NexusId==release.ModId;
                        if(!matchesLibrary&&!renamedSingle)throw Conflict(filename);
                        plan.Notes.Add(Pick($"保留自定义文件名。{filename} → {selected.Filename}",
                            $"Keep the custom file name. {filename} → {selected.Filename}"));
                    }
                }
                string[] parts=plugin.Name.Split('/');
                if(parts.Length>1 && (!PluginFolders.Contains(parts[0],Ignore) || parts.Length>3))throw Unsupported();
                main=selected?.Key??"bin/"+plugin.Name;
                Target(main,plugin);
                var stem=Path.GetFileNameWithoutExtension(filename);
                if(release==null)
                {
                    var meta=FileVersionInfo.GetVersionInfo(plugin.Temp);
                    version=meta.ProductVersion??meta.FileVersion??"";
                    title=string.IsNullOrWhiteSpace(meta.ProductName)?stem:meta.ProductName;
                }
                if(library!=null)Target("lib/"+library+"/"+(selected?.DmmPlugin??filename),plugin);
                foreach(var extra in assets.Where(a=>a!=plugin))
                {
                    if(Ignore.Equals(extra.Name,"mod.json") || (needsLibrary && DataFile(extra.Name)))continue;
                    if(!PluginData.Contains(Ext(extra.Name),Ignore))throw Unsupported();
                    string normalized=extra.Name;
                    if(parts.Length>1 && normalized.StartsWith(plugin.Name[..^filename.Length],StringComparison.OrdinalIgnoreCase))
                        normalized=normalized[(plugin.Name.Length-filename.Length)..];
                    if(!normalized.Contains('/') && !Ignore.Equals(Path.GetFileNameWithoutExtension(normalized),stem) &&
                        !normalized.StartsWith(stem+".",StringComparison.OrdinalIgnoreCase))
                    {
                        if(Ext(normalized)==".txt")continue;
                        throw Unsupported();
                    }
                    if(normalized.Contains('/') && !normalized.StartsWith(stem+"/",StringComparison.OrdinalIgnoreCase))throw Unsupported();
                    Target(main[..(main.LastIndexOf('/')+1)]+normalized,extra);
                }
            }
            else
            {
                if(library==null || !assets.Any(a=>DataFile(a.Name)))throw Unsupported();
                main="lib/"+library+"/"+(selected?.Filename??"mod.json");
                if(selected!=null && (!Ignore.Equals(main,selected.Key)||selected.Kind!="data"))throw Conflict(main);
            }
            if(needsLibrary)
            {
                string prefix="lib/"+library+"/";
                foreach(var data in assets.Where(a=>a!=plugin))
                {
                    if(!DataFile(data.Name) && !PluginData.Contains(Ext(data.Name),Ignore))throw Unsupported();
                    Target(prefix+data.Name,data);
                }
                if(plugin==null && !Ignore.Equals(main,prefix+"mod.json") && !targets.ContainsKey(main))throw Unsupported();
                if(plugin==null && selected!=null && Ignore.Equals(main,prefix+"mod.json") && !targets.ContainsKey(main))
                {
                    // An asset-only update must not replace the original DMM registration with generated metadata.
                    Target(main,new("mod.json",selected.Path,selected.Digest,new FileInfo(selected.Path).Length,selected.Modified));
                }
                else if(!targets.ContainsKey(prefix+"mod.json") && (plugin==null || selected?.DmmSource==null) && (plugin!=null||Ignore.Equals(main,prefix+"mod.json")))
                {
                    var temp=Path.Combine(plan.Stage,Guid.NewGuid().ToString("N")+".meta");
                    Save(temp,new {modinfo=new {title,version,nexus_url=nexusId>0?NexusClient.Page(nexusId):""}});
                    Target(prefix+"mod.json",new("mod.json",temp,Hash(temp),new FileInfo(temp).Length,null));
                }
                plan.Notes.Add(Pick("数据文件将写入 DMM 模组库。请在 DMM 中启用并重新挂载，游戏原始资源不会被覆盖。",
                    "Data files go to the DMM library. Enable and mount them in DMM. No original game archives will be replaced."));
            }
        }
        var existing=scan.Items.FirstOrDefault(x=>Ignore.Equals(x.Key,main));
        if(selected!=null && !Ignore.Equals(main,selected.Key))throw Conflict(main);
        if(existing!=null && selected==null)
            throw new IOException(Pick($"已安装 {existing.Name}。请从该条目选择更新或导入替换。",
                $"{existing.Name} is installed. Update or import from its existing row."));
        if(existing?.NexusId>0 && nexusId>0 && existing.NexusId!=nexusId)throw Conflict(main);
        var prior=plan.Next.Items.GetValueOrDefault(main);
        var paused=new HashSet<string>(prior?.Paused??[],Ignore);
        var written=new Dictionary<string,string>(Ignore);
        var changes=new List<Operation>();
        var mirror=selected is {Kind:"asi",DmmSource:not null,DmmPlugin:not null}?
            "lib/"+Path.GetFileName(selected.DmmSource)+"/"+selected.DmmPlugin:null;
        foreach(var (key,asset) in targets)
        {
            bool primary=Ignore.Equals(key,main), copy=Ignore.Equals(key,mirror);
            bool patch=selected?.Kind=="data" && key.StartsWith("lib/") && key.Count(c=>c=='/')==2 && Ext(key)==".json";
            bool entry=primary || Ext(key)==".asi" || patch;
            bool disabled=entry && selected?.Disabled==true;
            // A DMM copy or an optional patch may have been disabled independently of the main file.
            // Only remember new companions created in the disabled state during this deployment.
            if(copy||patch&&!primary)
            {
                if(FileAt(Resolve(key+Disabled,plan.Site)))disabled=true;
                else if(copy)disabled=false;
                else if(disabled)paused.Add(key);
            }
            string actual=disabled?key+Disabled:key;
            var to=Resolve(actual,plan.Site);
            if(entry && Path.Exists(Counterpart(actual,plan.Site)))throw Conflict(key);
            if(Directory.Exists(to) || plan.Changes.Any(c=>Ignore.Equals(c.Key,actual)))throw Conflict(key);
            string old=FileAt(to)?Hash(to):"";
            if(copy && (old=="" || old!=selected?.Digest))throw Conflict(key);
            if(primary && selected is {Digest.Length:>0} && old!=selected.Digest)throw Conflict(key);
            if(old!="" && ConfigFiles.Contains(Ext(key),Ignore))
            {
                if(!plan.Notes.Any(n=>n.Contains(".ini")))plan.Notes.Add(Pick("保留已有 .ini、.cfg、.toml 和 YAML 配置。","Keeping existing .ini, .cfg, .toml and YAML settings."));
                continue;
            }
            if(old!="")
            {
                bool owned=prior?.Files.TryGetValue(key,out var digest)==true && old==digest;
                if(!owned && prior?.Files.ContainsKey(key)==true)throw Conflict(key);
                if(!owned && !copy && !(primary&&selected!=null))
                {
                    if(old!=asset.Hash)throw Conflict(key);
                    // Identical, pre-existing assets may belong to another mod. Do not claim them.
                    continue;
                }
            }
            written.Add(key,asset.Hash);
            if(old!=asset.Hash)
                changes.Add(new(actual,old,asset.Hash,asset.Temp,(release?.Uploaded??asset.Modified??DateTimeOffset.UtcNow).UtcTicks));
        }
        if(changes.Count==0)throw new InvalidOperationException(Pick("所选文件与已安装内容相同。","The same files are already installed."));
        if(selected?.Disabled==true)plan.Notes.Add(Pick("更新后仍保持禁用。","The mod stays disabled after the update."));
        if(release?.Uploaded?.LocalDateTime.Date < scan.GameDate.LocalDateTime.Date)
            plan.Notes.Add(Pick($"{title} 早于游戏更新，可能损坏。",$"{title} predates the game update and may be incompatible."));
        plan.Changes.AddRange(changes);
        plan.Affected.Add(main);
        plan.Next.Items[main]=new(title,version,nexusId,release?.Group??"",release?.FileId??0,release?.Uploaded,written,
            prior?.SkipMatch==true&&nexusId==0,paused.Count>0?paused.ToArray():null,release?.Position,nexus.KnownAdult(nexusId));
        plan.Names.Add(title+(version.Length>0?" · "+version:""));
        return main;
    }

    public Reservation Import(string file,string? target,CancellationToken token)
    {
        var scan=Inspect();
        var plan=Begin(scan);
        try
        {
            var selected=string.IsNullOrEmpty(target)?null:Item(scan,target);
            if(selected?.Kind is "loader" or "runtime" or "guard")throw Unsupported();
            if(selected!=null)nexus.RequireApproved(selected.NexusId);
            var assets=ModArchive.Extract(file,Path.Combine(plan.Stage,"input"),token);
            AddPackage(plan,scan,assets,selected?.Name??Path.GetFileNameWithoutExtension(file),"",selected?.NexusId??0,null,selected);
            return plan.View();
        }
        catch{ CancelPlan();throw; }
    }
}
