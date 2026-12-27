using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using static Pywel.ModFiles;

namespace Pywel;

internal sealed record ModBinding(string Title, string Version, int NexusId, string Group, long FileId,
    DateTimeOffset? Released, Dictionary<string,string> Files, bool SkipMatch=false,string[]? Paused=null,decimal? Position=null,
    bool Adult=false);
internal sealed record ModLibrary(string? DmmExe, Dictionary<string,ModBinding> Items)
{
    public static ModLibrary Empty() => new(null,new(Ignore));
}
internal sealed record DmmSite(string Folder,string Mods,string Version)
{
    static string? Local(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || !Path.IsPathFullyQualified(input) || input.Length<3 || input[1]!=':') return null;
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(input));
    }
    public static DmmSite? Check(string? exe,string game)
    {
        try
        {
            if(Local(exe) is not { } path || !Ignore.Equals(Path.GetFileName(path),"DMM.exe") ||
                !FileAt(path) || Path.GetDirectoryName(path) is not { } dir || !FolderAt(dir))return null;
            var version=FileVersionInfo.GetVersionInfo(path);
            if(version.ProductName?.Contains("Definitive Mod Manager",StringComparison.OrdinalIgnoreCase)!=true)return null;
            var text=Text(Path.Combine(dir,"config.json"),16<<20);
            if(text==null)return null;
            using var doc=JsonDocument.Parse(text);
            if(!doc.RootElement.TryGetProperty("gamePath",out var installed) || !GameLocator.Same(installed.GetString(),game) ||
               !doc.RootElement.TryGetProperty("modsPath",out var folder) || Local(folder.GetString()) is not { } mods ||
               !FolderAt(mods) || Path.GetDirectoryName(mods)==null || GameLocator.Same(mods,game) ||
               GameLocator.Same(mods,Path.Combine(game,"bin64")))return null;
            return new(dir,mods,version.ProductVersion??version.FileVersion??"");
        }
        catch(Exception ex) when(ex is JsonException or IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException){return null;}
    }
    static bool FolderAt(string path)=>ModFiles.Folder(path);
    public static DmmSite? Find(string game,string? preferred,string[] manifest)
    {
        if(Check(preferred,game) is { } configured)return configured;
        // Use manifest paths only as hints. The manager identity, selected game and store must all agree.
        var checkedDirs=new HashSet<string>(Ignore);
        foreach(var line in manifest)
        {
            string[] fields=line.Split('\t');
            if(fields.Length<3 || fields[0]!="file")continue;
            try
            {
                if(Local(fields[2]) is not { } source)continue;
                var m=Regex.Match(source,@"^(.+?\\)mods\\",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
                if(m.Success && checkedDirs.Add(m.Groups[1].Value) && checkedDirs.Count<=24 &&
                    Check(Path.Combine(m.Groups[1].Value,"DMM.exe"),game) is { } linked &&
                    source.StartsWith(linked.Mods+"\\",StringComparison.OrdinalIgnoreCase))return linked;
            }
            catch(ArgumentException){}
        }
        // The registered download handler can belong to another copy of DMM.
        try
        {
            if(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Classes\nxm\shell\open\command","","") is string cmd)
            {
                var match=Regex.Match(cmd,"^\\s*\"?([^\"\\r\\n]+?DMM\\.exe)(?:\"|\\s|$)",RegexOptions.IgnoreCase);
                if(match.Success && Check(match.Groups[1].Value,game) is { } registered)return registered;
            }
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Security.SecurityException){}
        foreach(var dir in new[]{game,Path.Combine(game,"DMM"),Path.Combine(game,"bin64","DMM")})
            if(Check(Path.Combine(dir,"DMM.exe"),game) is { } found)return found;
        return null;
    }
}

internal sealed class ModItem
{
    public required string Key {get;init;}
    public required string Name {get;set;}
    public required string Kind {get;init;}
    public required string Path {get;init;}
    public required string Version {get;set;}
    public required DateTimeOffset Modified {get;init;}
    public DateTimeOffset? Released {get;set;}
    public DateTimeOffset Date=>Released??Modified;
    public bool Stale {get;set;}
    public bool Disabled {get;init;}
    public bool Conflict {get;set;}
    public int NexusId {get;set;}
    public bool Adult {get;set;}
    public bool Locked {get;set;}
    public bool Managed {get;set;}
    public string? DmmSource {get;set;}
    public string? RegisteredName {get;set;}
    public string[] Aliases {get;set;}=[];
    public string? RegisteredAuthor {get;set;}
    public string? DmmPlugin {get;set;}
    public bool MultiplePlugins {get;set;}
    public bool SkipMatch {get;set;}
    public string? Error {get;set;}
    public string? ErrorLog {get;set;}
    public bool CanToggle=>!Conflict && Kind!="manager";
    public string Digest {get;set;}="";
    public string Filename=>System.IO.Path.GetFileName(ModFiles.Strip(Path));
}
internal sealed record ModReport(string Game, DateTimeOffset GameDate, bool Steam, DmmSite? Dmm, ModItem[] Items,
    string[] Logs, string[] OtherErrors, bool Running, bool DmmRunning, NexusClient.Account? Account);

internal static class ModInventory
{
    internal static bool IsLoader(FileVersionInfo v) => string.Join(" ",v.ProductName,v.FileDescription,v.OriginalFilename)
        .Replace('-',' ').Replace(" ","").Contains("UltimateASILoader",StringComparison.OrdinalIgnoreCase);
    // Official x64 builds append a commit hash to ProductVersion (e.g. 10.1.4.0-9870df8).
    internal static string LoaderVersion(FileVersionInfo version) =>
        !string.IsNullOrWhiteSpace(version.FileVersion) && Regex.IsMatch(version.FileVersion,@"^\d+(\.\d+){1,3}$")?
            version.FileVersion:version.FileMajorPart>0 ?
            $"{version.FileMajorPart}.{version.FileMinorPart}.{version.FileBuildPart}.{version.FilePrivatePart}":
            version.ProductVersion??"";
    internal static bool DmmRunning()
    {
        var all=Process.GetProcessesByName("DMM");
        foreach(var p in all)p.Dispose();
        return all.Length!=0;
    }
    static IEnumerable<string> FilesIn(string dir,bool dirs=false)
    {
        try
        {
            if(!Folder(dir))return [];
            return (dirs ? Directory.EnumerateDirectories(dir) : Directory.EnumerateFiles(dir))
                .Where(Plain).Take(5000).ToArray();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return [];}
    }
    internal static string[] Manifest(string bin)
    {
        var dir=Path.Combine(bin,"dmm");
        if(!Folder(dir))return [];
        return Text(Path.Combine(dir,"manifest.tsv"),16<<20)?.Split('\n',StringSplitOptions.TrimEntries)??[];
    }
    public static ModReport Scan(string game,ModLibrary state,NexusClient.Account? account,bool running,DmmSite? site=null)
    {
        var bin=Path.Combine(game,"bin64");
        if(!Folder(bin) || !Folder(game))throw UnsafePath();
        var profile=LocalAssets.Profile.Inspect(game);
        var steam=GameLocator.SteamUpdate(game);
        var gameDate=steam??new DateTimeOffset(Math.Max(profile.client,Math.Max(profile.tables,profile.expansion)),TimeSpan.Zero);
        var manifest=Manifest(bin);
        var dmm=site??DmmSite.Find(game,state.DmmExe,manifest);
        var found=new Dictionary<string,ModItem>(Ignore);

        ModItem Add(string key,string path,string kind,string title,string version,int nexus=0)
        {
            key=Strip(key.Replace('\\','/'));
            if(found.TryGetValue(key,out var existing))
            {
                existing.Conflict=true;
                return existing;
            }
            var item=new ModItem{Key=key,Name=title,Version=version,Path=path,Kind=kind,NexusId=nexus,
                Modified=File.GetLastWriteTimeUtc(path),Disabled=path.EndsWith(Disabled,StringComparison.OrdinalIgnoreCase)};
            found.Add(key,item);
            return item;
        }
        void Plugins(string dir)
        {
            foreach(var file in FilesIn(dir))
            {
                string name=Path.GetFileName(Strip(file));
                bool runtime=Ignore.Equals(name,"DmmRuntime.asi") || Ignore.Equals(name,"DmmRuntime.dll");
                bool asi=Ignore.Equals(Path.GetExtension(name),".asi");
                bool loader=Ignore.Equals(dir,bin) && name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase) &&
                    RewardGuard.Loaders.Contains(Path.GetFileNameWithoutExtension(name),Ignore);
                if(!runtime && !asi && !loader)continue;
                FileVersionInfo? v=null;
                try { v=FileVersionInfo.GetVersionInfo(file); }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){}
                if(loader && (v==null || !IsLoader(v)))continue;
                string kind=runtime?"runtime":loader?"loader":Ignore.Equals(name,RewardGuard.Name)?"guard":"asi";
                string title=loader?"Ultimate ASI Loader":runtime?"DMM Runtime":
                    string.IsNullOrWhiteSpace(v?.ProductName)?Path.GetFileNameWithoutExtension(name):v.ProductName;
                Add("bin/"+Path.GetRelativePath(bin,file),file,kind,title,loader?LoaderVersion(v!):v?.ProductVersion??v?.FileVersion??"");
            }
        }
        foreach(var folder in RewardGuard.Folders)
        {
            string dir=Path.Combine(bin,folder);
            Plugins(dir);
            if(folder.Length!=0)foreach(var child in FilesIn(dir,true)) Plugins(child);
        }
        if(dmm!=null)
        {
            Add("manager/DMM.exe",Path.Combine(dmm.Folder,"DMM.exe"),"manager","Definitive Mod Manager",dmm.Version,NexusClient.DmmId);
            var registered=DmmRegistration.ConfigNames(dmm);
            // An ASI can be renamed independently in bin64 or DMM. Require an exact content match.
            var installed=found.Values.Where(x=>x.Kind=="asi").ToArray();
            foreach(var plugin in installed)plugin.Digest=Hash(plugin.Path);
            var deployed=installed.ToLookup(x=>x.Digest);
            foreach(var dir in FilesIn(dmm.Mods,true))
            {
                var name=Path.GetFileName(dir);
                if(name.StartsWith('_')||name.StartsWith('.'))continue;
                var all=FilesIn(dir).ToArray();
                var configNames=registered.GetValueOrDefault(name)??[];
                string meta=Path.Combine(dir,"mod.json");
                if(!FileAt(meta))meta+=Disabled;
                bool descriptor=FileAt(meta);
                DmmRegistration.Read(meta,out var registration,true);
                if(!descriptor)
                {
                    var patches=all.Where(f=>Strip(f).EndsWith(".json",StringComparison.OrdinalIgnoreCase)
                        && DmmRegistration.Read(f,out _)).ToArray();
                    if(patches.Length==1)
                    {
                        meta=patches[0];
                        DmmRegistration.Read(meta,out registration);
                    }
                }
                var libraryFiles=all.Where(f=>Strip(f).EndsWith(".asi",StringComparison.OrdinalIgnoreCase)).ToArray();
                bool matched=false;
                foreach(var source in libraryFiles)
                {
                    var filename=Path.GetFileName(Strip(source));
                    var plugins=deployed[Hash(source)].ToArray();
                    if(plugins.Length>1)plugins=plugins.Where(p=>Ignore.Equals(p.Filename,filename)).ToArray();
                    if(plugins is not [var plugin])continue;
                    if(plugin.DmmSource!=null){plugin.Conflict=true;continue;}
                    registration.Apply(plugin,dir,filename,configNames,libraryFiles.Length>1);
                    plugin.Conflict|=Path.Exists(source.EndsWith(Disabled,StringComparison.OrdinalIgnoreCase)?Strip(source):source+Disabled);
                    matched=true;
                }
                if(!matched && FileAt(meta))
                {
                    var item=Add("lib/"+name+"/"+Path.GetFileName(Strip(meta)),meta,"data",name,"");
                    registration.Apply(item,dir,null,configNames,false);
                    item.Conflict=FileAt(Strip(meta))&&FileAt(Strip(meta)+Disabled);
                }
            }
        }
        foreach(var item in found.Values)
        {
            if(item.Digest=="" && (item.Kind!="manager" || state.Items.ContainsKey(item.Key)))item.Digest=Hash(item.Path);
            if(state.Items.TryGetValue(item.Key,out var bound))
            {
                item.SkipMatch=bound.SkipMatch;
                if(bound.NexusId>0||bound.SkipMatch)item.NexusId=bound.NexusId;
                item.Adult=bound.Adult&&item.NexusId>0;
                if(bound.Files.TryGetValue(item.Key,out var digest) && digest==item.Digest)
                {
                    item.Managed=true;
                    item.Released=bound.Released;
                    if(bound.Title.Length>0 && item.RegisteredName==null)item.Name=bound.Title;
                    if(bound.Version.Length>0)item.Version=bound.Version;
                }
                else if(bound.Files.Count>0)item.Conflict=true;
            }
            item.Stale=item.Date.LocalDateTime.Date<gameDate.LocalDateTime.Date;
        }
        var rows=found.Values.OrderBy(x=>x.Kind is "manager" or "loader" or "runtime" ? 0:1).ThenBy(x=>x.Name,Ignore).ToArray();
        var diagnostics=ModLogs.Analyze(bin,dmm,rows,manifest);
        return new(game,gameDate,steam!=null,dmm,rows,diagnostics.Logs,diagnostics.Other,running,DmmRunning(),account);
    }
}
