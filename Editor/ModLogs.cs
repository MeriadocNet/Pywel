using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Pywel.ModFiles;

namespace Pywel;

internal static class ModLogs
{
    const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    static readonly Regex Bad = new(@"\b(?:errors?|fatal|failed|failures?|panicked|incompatible|unsupported|corrupt(?:ed)?|mismatch|invalid|missing|unresolved|bad image|unable to load|not loaded|could not load|couldn't load|cannot load|not found|not compatible)\b|加载失败|挂载失败|无法加载|不兼容|错误|损坏|找不到|缺少",Opt);
    static readonly Regex Good = new(@"\b(?:loaded|success(?:ful(?:ly)?)?|enabled|mounted|recovered|switched on)\b|加载成功|已加载|已启用|挂载成功",Opt);
    static readonly Regex IgnoreLine = new(@"\b(?:no|0)\s+(?:errors?|failures?|failed|missing)\b|\berrors?\s*[:=]?\s*0\b|无错误|失败\s*[:：]\s*0|will be created on first mount",Opt);
    static readonly Regex Secret = new(@"\b(?:nxm|https?)://\S+|[a-z]:[\\/]+Users[\\/]+[^\\/]+|[^\s@]+@[^\s@]+|\b(?:api[ _-]?key|access[ _-]?token|token|key|password|authorization|cookie)[""']?\s*[:=].*$|\bbearer\s+\S+|[a-z0-9+_=-]{40,}",Opt|RegexOptions.Singleline);
    static readonly Regex RuntimeVersion = new(@"\bDmmRuntime\s+v?(\d+(?:\.\d+){1,4})",Opt);
    static readonly Regex Serve = new(@"^(?:\[[^\]]+\]\s*)?serve\s+(.+)$",Opt);
    static readonly Regex AssetName = new(@"(?<=/)[^/:""<>\r\n\t]{1,200}\.[a-z0-9_]{1,24}\b",Opt);
    static readonly Regex Module = new(@"\.asi\b",Opt);
    // UAL normally records "plugin <path>: error <code>" or "Unable to load <path>. Error: ...".
    // Match the complete subject, including spaces, so "New Mod.asi" cannot be mistaken for "Mod.asi".
    static readonly Regex Subject = new(@"\b(?:plugin\s+(?!load error:)|(?:(?:failed|unable) to load|cannot load|could not load)\s+(?:plugin\s+)?)(.+?\.asi)\b",Opt);
    static readonly Regex Loaded = new(@"\.asi:\s*(?:already )?loaded(?: early)?(?:,\s*calling InitializeASI)?\s*$",Opt);
    static readonly Regex DatePrefix = new(@"^\[?(\d{4}-\d\d-\d\d[T ]\d\d:\d\d:\d\d(?:\.\d+)?(?:Z|[+-]\d\d:\d\d)?)",Opt);
    const int TailLimit = 2 << 20;

    internal static string? Tail(string path)
    {
        try
        {
            if(!FileAt(path))return null;
            using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            long length=f.Length;
            if(length==0)return null;
            int count=(int)Math.Min(length,TailLimit);
            f.Position=length-count;
            byte[] data=new byte[count];
            f.ReadExactly(data);
            using var r=new StreamReader(new MemoryStream(data),Encoding.UTF8,true);
            if(length>count)r.ReadLine(); // A partial first row is not reliable evidence.
            return r.ReadToEnd();
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){return null;}
    }

    static DateTimeOffset Stamp(string value,DateTimeOffset fallback)
    {
        // UAL uses seconds since start, and DMM often records a time without a date.
        // Never guess today's date for those logs.
        return DatePrefix.Match(value) is {Success:true} m && DateTimeOffset.TryParse(m.Groups[1].Value,
            CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out var date)?date:fallback;
    }
    static IEnumerable<(string Message,string Level,DateTimeOffset When)> Lines(string text,bool activity,DateTimeOffset stamp)
    {
        if(!activity)
        {
            foreach(var line in text.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
                if(line.Length<=2048)yield return (line,"",Stamp(line,stamp));
            yield break;
        }
        JsonDocument? d=null;
        try{d=JsonDocument.Parse(text);}
        catch(JsonException){ }
        if(d==null)yield break; // Never expose raw JSON (it may include credentials or other metadata).
        using(d)
        {
            if(d.RootElement.ValueKind!=JsonValueKind.Array)yield break;
            foreach(var row in d.RootElement.EnumerateArray())
            {
                if(row.ValueKind!=JsonValueKind.Object || !row.TryGetProperty("message",out var msg) ||
                    msg.ValueKind!=JsonValueKind.String || msg.GetString() is not { Length:>0 and <=2048 } message)continue;
                var level=row.TryGetProperty("level",out var severity)?severity.ToString().ToLowerInvariant():"";
                var when=row.TryGetProperty("timestamp",out var time)?Stamp(time.ToString(),stamp):stamp;
                yield return (message,level,when);
            }
        }
    }

    static IEnumerable<string> Logs(string bin,DmmSite? manager,ModItem[] items)
    {
        var files=new HashSet<string>(Ignore);
        void Find(string dir,params string[] names)
        {
            if(!Folder(dir))return;
            foreach(var name in names)
            {
                string path=Path.Combine(dir,name);
                if(FileAt(path))files.Add(path);
            }
        }
        Find(Path.Combine(bin,"dmm"),"DmmRuntime.log");
        Find(bin,"DmmRuntime.log","asiloader.log","asi-loader.log","Ultimate-ASI-Loader.log",
            "Ultimate-ASI-Loader-x64.log","asiloader.txt","dinput8.log","winmm.log","version.log");
        if(manager!=null)
        {
            Find(Path.Combine(manager.Folder,"logs"),"activity.json","latest.log","dmm.log","stderr.log","panic.log");
            Find(manager.Folder,"DMM.log");
        }
        foreach(var loader in items.Where(i=>i.Kind=="loader"))Find(bin,Path.ChangeExtension(loader.Filename,".log"));
        return files.OrderBy(File.GetLastWriteTimeUtc);
    }

    static string Normalize(string path)=>path.Replace('\\','/').Replace("//","/");
    // A DMM virtual path can be shared by several plugins. Keep ambiguity instead of picking the first.
    static Dictionary<string,List<(string Path,ModItem Owner)>> Resources(ModItem[] rows,string[] manifest)
    {
        var folders=rows.Where(r=>!string.IsNullOrWhiteSpace(r.DmmSource))
            .ToLookup(r=>Normalize(r.DmmSource!).TrimEnd('/'),Ignore);
        var index=new Dictionary<string,List<(string,ModItem)>>(Ignore);
        if(folders.Count==0)return index;
        foreach(var line in manifest)
        {
            if(line.Length>4096)continue;
            var fields=line.Split('\t');
            if(fields.Length<3 || fields[0]!="file")continue;
            string src=Normalize(fields[2]),path=Normalize(fields[1]).Trim('/');
            string leaf=Path.GetFileName(path);
            if(leaf.Length==0)continue;
            for(int at=src.LastIndexOf('/');at>0;at=src.LastIndexOf('/',at-1))
            {
                string folder=src[..at];
                if(!folders.Contains(folder))continue;
                if(!index.TryGetValue(leaf,out var list))index[leaf]=list=[];
                foreach(var owner in folders[folder])list.Add((path,owner));
                break;
            }
        }
        return index;
    }

    static bool Contains(string text,string key)
    {
        static bool Part(char c)=>char.IsLetterOrDigit(c)||c is '_' or '-' or '.';
        int start=0;
        while(key.Length>0 && text.IndexOf(key,start,StringComparison.OrdinalIgnoreCase) is >=0 and var at)
        {
            int end=at+key.Length;
            if((at==0||!Part(text[at-1])) &&
                (end==text.Length||!Part(text[end])||text[end]=='.'&&(end+1==text.Length||!Part(text[end+1]))))return true;
            start=at+1;
        }
        return false;
    }

    // Require a unique owner. Explicit plugin paths beat filenames, filenames beat display-name aliases.
    static string[] Names(ModItem row) => new[]{row.RegisteredName,row.Name,Path.GetFileName(row.DmmSource),
            row.DmmPlugin,Path.GetFileNameWithoutExtension(row.DmmPlugin),
            row.Kind is "asi" or "runtime" or "guard"?Path.GetFileNameWithoutExtension(row.Filename):null}
        .Concat(row.Aliases).OfType<string>().Select(s=>s.Trim()).Where(s=>s.Length is >=2 and <=240 &&
            !Ignore.Equals(s,"mod") && !Ignore.Equals(s,"mod.json") && !Ignore.Equals(s,"dmm") &&
            !Ignore.Equals(s,"asi") && !Ignore.Equals(s,"plugins")).Distinct(Ignore).ToArray();

    static string Redact(string message)
    {
        var clean=Secret.Replace(message,"…").Trim();
        return clean.Length>280?clean[..280]+"…":clean;
    }

    internal static (string[] Logs,string[] Other) Analyze(string bin,DmmSite? manager,ModItem[] items,string[] manifest)
    {
        var native=items.Where(r=>r.Kind!="data").ToArray();
        var aliases=items.SelectMany(r=>Names(r).Select(n=>(Owner:r,Name:n))).ToArray();
        var resources=Resources(items,manifest);
        var unmatched=new Queue<string>();
        var read=new List<string>();
        var events=new Dictionary<(ModItem Owner,string Scope),(DateTimeOffset Time,int Order,string? Error,string Log)>();
        int order=0;

        ModItem? Resolve(string msg,string? served,bool dmm,out string? resource)
        {
            resource=null;
            var normalized=Normalize(msg);
            if(served==null)
            {
                bool plugin=Module.IsMatch(msg);
                string? subject=plugin && Subject.Match(normalized) is { Success:true } found ?
                    Path.GetFileName(found.Groups[1].Value.TrimStart(' ','"','\'','[')):null;
                bool Filename(string name)=>subject!=null?Ignore.Equals(subject,name):Contains(normalized,name);
                var exact=native.Where(r=>(!plugin || r.Filename.EndsWith(".asi",StringComparison.OrdinalIgnoreCase))
                    && Filename(r.Filename)).Take(2).ToArray();
                if(exact.Length==1)return exact[0];
                if(exact.Length>1)
                {
                    var paths=native.Where(r=>Contains(normalized,Normalize(r.Path))).Take(2).ToArray();
                    return paths is [var path]?path:null;
                }
                if(plugin)
                {
                    // A DMM log may use the library's name before the user renamed the installed DLL.
                    if(!dmm)return null;
                    var registered=aliases.Where(a=>a.Name.EndsWith(".asi",StringComparison.OrdinalIgnoreCase)
                        && Filename(a.Name)).Select(a=>a.Owner).Distinct().Take(2).ToArray();
                    return registered is [var local]?local:null;
                }
            }
            if(resources.Count>0 && normalized.Contains('/'))
            {
                var leaves=served!=null?[Path.GetFileName(Normalize(served))]:AssetName.Matches(normalized).Select(m=>m.Value);
                ModItem? match=null;
                foreach(string leaf in leaves)
                {
                    if(!resources.TryGetValue(leaf,out var candidates))continue;
                    foreach(var (path,owner) in candidates)
                    {
                        if(!Contains(normalized,path))continue;
                        if(match!=null && (owner!=match || !Ignore.Equals(resource,path)))return null;
                        match=owner;
                        resource=path;
                    }
                }
                if(match!=null)return match;
            }
            // Unknown files must not be blamed on the loader that printed the message.
            if(served!=null)return null;
            var hits=aliases.Where(a=>Contains(msg,a.Name)).ToArray();
            var owners=hits.Where(a=>!hits.Any(b=>b.Name.Length>a.Name.Length && Contains(b.Name,a.Name)))
                .Select(a=>a.Owner).Distinct().Take(2).ToArray();
            return owners is [var target]?target:null;
        }

        foreach(var file in Logs(bin,manager,items))
        {
            var text=Tail(file);
            if(string.IsNullOrWhiteSpace(text))continue;
            string log=Path.GetFileName(file);
            if((Ignore.Equals(log,"latest.log")||Ignore.Equals(log,"panic.log")) &&
                !text.Contains("DMM",StringComparison.OrdinalIgnoreCase))continue;
            read.Add(log);
            DateTimeOffset stamp=File.GetLastWriteTimeUtc(file);
            bool runtimeLog=Ignore.Equals(log,"DmmRuntime.log");
            bool dmmLog=runtimeLog||Ignore.Equals(log,"DMM.log")||!Ignore.Equals(Path.GetDirectoryName(file),bin);
            if(runtimeLog && items.FirstOrDefault(x=>x.Kind=="runtime") is { } runtime && stamp>=runtime.Modified &&
                runtime.Version=="" && RuntimeVersion.Matches(text).LastOrDefault() is { } ver)
                runtime.Version=ver.Groups[1].Value;

            foreach(var (msg,level,when) in Lines(text,Ignore.Equals(log,"activity.json"),stamp))
            {
                string? served=runtimeLog && Serve.Match(msg) is {Success:true} m ? m.Groups[1].Value.Trim():null;
                bool explicitError=level is "error" or "fatal" or "failed" or "danger";
                if(!explicitError && IgnoreLine.IsMatch(msg))continue;
                bool bad=explicitError || level!="success" && served==null && !Loaded.IsMatch(msg) && Bad.IsMatch(msg);
                if(!bad && served==null && !Good.IsMatch(msg))continue;
                var target=Resolve(msg,served,dmmLog,out var asset);
                if(target==null)
                {
                    if(bad)
                    {
                        if(unmatched.Count==12)unmatched.Dequeue();
                        unmatched.Enqueue(log+"  ·  "+Redact(msg));
                    }
                    continue;
                }
                if(when<target.Modified || target.Disabled)continue;
                // A successful mount is not proof that the ASI loaded. Serving one resource
                // successfully does not clear errors for unrelated resources in the same mod.
                var key=(target,asset?.ToUpperInvariant()??(dmmLog?"DMM":"ASI"));
                if(events.TryGetValue(key,out var prior) && prior.Time>when)continue;
                events[key]=(when,order++,bad?Redact(msg):null,log);
            }
        }
        foreach(var item in items){item.Error=null;item.ErrorLog=null;}
        foreach(var entry in events.Where(e=>e.Value.Error!=null).OrderBy(e=>e.Value.Time).ThenBy(e=>e.Value.Order))
        {
            entry.Key.Owner.Error=entry.Value.Error;
            entry.Key.Owner.ErrorLog=entry.Value.Log;
        }
        return (read.ToArray(),unmatched.ToArray());
    }
}
