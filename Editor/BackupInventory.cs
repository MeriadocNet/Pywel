using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed class BackupInventory(string home,string local,string? current)
{
    internal static readonly int[] SlotIds=[0,1,2,100,101,102,103,104,105,106,107,108];
    static readonly StringComparer Ignore=StringComparer.OrdinalIgnoreCase;
    static readonly Regex Standard=new(@"^slot([0-2]|10[0-8])-([A-Fa-f0-9]{12})$",RegexOptions.IgnoreCase);
    static readonly Regex Legacy=new(@"^Before-Pywel-[\d.]+-(\d{8}(?:-\d{6})?)$",RegexOptions.IgnoreCase);
    static readonly Regex Stamp=new(@"^(\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d(?:_\d{3})?)(?:_[0-9a-fA-F]+)?(?:_reward)?$");
    internal static IOException Changed()=>new(Pick("备份、目标槽位或当前会话已变化，请刷新列表后重新选择。",
        "The backup, destination slot or session changed. Refresh the list and select again."));
    internal sealed record Snapshot(string Token,string Reference,string Name,int OriginId,string Profile,string SavedAt,
        string? GameDate,string Title,uint Quest,uint Mission,long Size,string Kind,string? Issue,bool Current,bool Interrupted);
    internal sealed record Target(int Id,string Name,bool Occupied,string? Issue,string? GameDate,string Title,uint Quest,uint Mission,long Size,bool Current);
    internal sealed record FilePair(string Fingerprint,long Size,SlotMetadata Info,string? Issue,long MainTicks=0,long LobbyTicks=0)
    {
        internal bool Matches(FilePair? other)=>other!=null&&Issue==null&&other.Issue==null&&
            Fingerprint==other.Fingerprint&&MainTicks==other.MainTicks&&LobbyTicks==other.LobbyTicks;
    }
    internal sealed record Source(Snapshot Item,string Folder,FilePair Files);
    internal sealed record Destination(Target Item,string Folder,FilePair? Files);
    readonly Dictionary<string,Source> sources=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> profiles=new(Ignore);
    internal string SaveRoot=>Path.Combine(local,"Pearl Abyss","CD","save");
    internal bool Running=>GameGuard.Running(SaveRoot);
    static string MainFile(string dir)=>Path.Combine(dir,"save.save");
    static string Companion(string dir)=>Path.Combine(dir,"lobby.save");
    static string Format(DateTime time)=>time.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture);
    static string Invalid=>Pick("文件不完整、读取失败或不是有效的 SAVE v2 文件对。","Incomplete, unreadable or invalid SAVE v2 pair.");
    internal static bool DirectorySafe(string path)
    {
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
            if(!dir.Exists || dir.Attributes.HasFlag(FileAttributes.ReparsePoint))return false;
        return true;
    }
    static bool Unreadable(Exception e)=>e is IOException or UnauthorizedAccessException or InvalidDataException
        or InvalidOperationException or ArgumentException or OverflowException or System.Security.SecurityException;
    static string[] Dirs(string folder)
    {
        try
        {
            if(!DirectorySafe(folder))return [];
            return Directory.EnumerateDirectories(folder).Where(ModFiles.Folder).ToArray();
        }
        catch(Exception e) when(Unreadable(e)){return [];}
    }
    static FilePair Pair(string folder,bool reward=false)
    {
        try
        {
            if(!DirectorySafe(folder))throw Changed();
            string main=MainFile(folder),lobby=Companion(folder);
            byte[] Check(string file,out long ticks)
            {
                if(!ModFiles.FileAt(file))throw Changed();
                using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
                ticks=File.GetLastWriteTimeUtc(stream.SafeFileHandle).Ticks;
                Span<byte> header=stackalloc byte[128];
                stream.ReadExactly(header);
                if(SaveContainer.CheckHeader(header,stream.Length).Version!=2)throw Changed();
                stream.Position=0;
                return SHA256.HashData(stream);
            }
            byte[] hashes=[..Check(main,out long mainTicks),..Check(lobby,out long lobbyTicks)];
            if(reward)
            {
                string marker=Path.Combine(folder,"pair.rg");
                if(!ModFiles.FileAt(marker)||new FileInfo(marker).Length!=64||!File.ReadAllBytes(marker).AsSpan().SequenceEqual(hashes))
                    throw Changed();
            }
            var meta=SlotMetadata.Beside(main);
            if(meta.GameDate==null)throw Changed();
            return new(Convert.ToHexString(hashes),new FileInfo(main).Length+new FileInfo(lobby).Length,meta,null,mainTicks,lobbyTicks);
        }
        catch(Exception e) when(Unreadable(e)){return new("",0,new(),Invalid);}
    }
    static DateTime Created(string dir,string? legacy)
    {
        string stamp=legacy??Stamp.Match(Path.GetFileName(dir)).Groups[1].Value;
        if(!DateTime.TryParseExact(stamp,["yyyy-MM-dd_HH-mm-ss_fff","yyyy-MM-dd_HH-mm-ss","yyyyMMdd-HHmmss","yyyyMMdd"],
            CultureInfo.InvariantCulture,DateTimeStyles.None,out var parsed))return Directory.GetCreationTime(dir);
        if(stamp.Length==8 && Directory.GetCreationTime(dir) is var created && created.Date==parsed.Date)return created;
        return parsed;
    }
    public object Scan()
    {
        sources.Clear();
        profiles.Clear();
        var groups=new Dictionary<string,string>(Ignore);
        foreach(string dir in Dirs(SaveRoot))
        {
            string label=Path.GetFileName(dir);
            if(label.StartsWith('.') || !ModFiles.Safe(label) || Ignore.Equals(label,"backups"))continue;
            profiles[label]=dir;
            foreach(int id in SlotIds)groups[Slot.BackupGroup(MainFile(Path.Combine(dir,"slot"+id)))]=label;
        }
        var sorted=new List<(DateTime At,Snapshot Entry)>();
        void Add(string folder,string profile,int id,string kind,string? legacy=null)
        {
            try
            {
                if(!DirectorySafe(folder))return;
                var files=Pair(folder,kind=="reward");
                var metadata=files.Info;
                string name="slot"+id,token=Guid.NewGuid().ToString("N");
                DateTime at=Created(folder,legacy);
                bool active=profiles.TryGetValue(profile,out var account) && Ignore.Equals(MainFile(Path.Combine(account,name)),current);
                string? issue=files.Issue;
                bool interrupted=false;
                if(File.Exists(Path.Combine(folder,Slot.MixedFile)))
                    issue=Pick("写入中断留下的混合文件，仅保留用于排查。","Mismatched files from an interrupted write. Kept for diagnosis only.");
                if(issue==null&&kind=="editor"&&account!=null&&ModFiles.FileAt(Path.Combine(folder,Slot.JournalFile)))
                {
                    var live=Pair(Path.Combine(account,name));
                    if(live.Issue==null)interrupted=Slot.Interrupted(folder,
                        Convert.FromHexString(files.Fingerprint),Convert.FromHexString(live.Fingerprint));
                }
                if(profile!=""&&!profiles.ContainsKey(profile))
                    issue=Pick("本机没有与该备份对应的游戏账号。","The original save profile is unavailable.");
                // UI identity only. A rescan always invalidates tokens and write tickets.
                string reference=Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
                    folder.ToLowerInvariant()+"\n"+files.Fingerprint)));
                var entry=new Snapshot(token,reference,name,id,profile,legacy?.Length==8 && at.TimeOfDay==TimeSpan.Zero?
                    at.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture):Format(at),metadata.GameDate,metadata.Title,
                    metadata.Quest,metadata.Mission,files.Size,kind,issue,active,interrupted);
                sources.Add(token,new(entry,folder,files));
                sorted.Add((at,entry));
            }
            catch(Exception e) when(Unreadable(e)){}
        }
        foreach(var group in Dirs(Path.Combine(home,"backups")))
        {
            string name=Path.GetFileName(group);
            if(Standard.Match(name) is {Success:true} match)
            {
                int id=int.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture);
                string profile=groups.GetValueOrDefault(name)??"";
                foreach(string folder in Dirs(group))
                    if(Stamp.IsMatch(Path.GetFileName(folder)))Add(folder,profile,id,"editor");
            }
            else if(Legacy.Match(name) is {Success:true} legacy)
            {
                // Both older layouts backed up entire profiles. Only ever copy the two slot files.
                var root=Path.Combine(group,"save");
                foreach(string account in Dirs(ModFiles.Folder(root)?root:group))
                foreach(int id in SlotIds)
                {
                    var folder=Path.Combine(account,"slot"+id);
                    if(ModFiles.Folder(folder))Add(folder,Path.GetFileName(account),id,"legacy",legacy.Groups[1].Value);
                }
            }
        }
        foreach(var account in Dirs(Path.Combine(local,"PywelEditor","RewardGuard")))
        foreach(int id in SlotIds)
        foreach(var folder in Dirs(Path.Combine(account,"slot"+id)))
            if(folder.EndsWith("_reward",StringComparison.OrdinalIgnoreCase)&&Stamp.IsMatch(Path.GetFileName(folder)))
                Add(folder,Path.GetFileName(account),id,"reward");
        return new {entries=sorted.OrderByDescending(s=>s.At).ThenBy(s=>s.Entry.OriginId).Select(s=>s.Entry).ToArray(),
            profiles=profiles.Keys.Order(Ignore).ToArray(),running=Running};
    }
    internal Source Get(string token)
    {
        if(!sources.TryGetValue(token,out var source)||source.Item.Issue!=null)throw Changed();
        return source;
    }
    internal string Account(Source source,string name)
    {
        if(name.Length==0 || source.Item.Profile!="" && !Ignore.Equals(source.Item.Profile,name) ||
            !profiles.TryGetValue(name,out var dir) || !DirectorySafe(dir))throw Changed();
        return dir;
    }
    static bool Occupied(string path)=>Path.Exists(path)||new FileInfo(path).LinkTarget!=null;
    internal Destination[] Choices(Source source,string account)
    {
        return SlotIds.Select(id=>{
            string folder=Path.Combine(account,"slot"+id);
            bool occupied=Occupied(folder);
            var pair=occupied?Pair(folder):null;
            var meta=pair?.Info??new();
            string? issue=pair?.Issue;
            if(source.Item.Profile=="" && (occupied||!Slot.IsManualSlot(id)))
                issue=Pick("无法识别原账号，仅可添加到空的手动槽位。","Unknown source profile. Select an empty manual slot.");
            return new Destination(new Target(id,"slot"+id,occupied,issue,meta.GameDate,meta.Title,meta.Quest,meta.Mission,
                pair?.Size??0,Ignore.Equals(MainFile(folder),current)),folder,pair);
        }).ToArray();
    }
    internal void Check(Source source,Destination dest)
    {
        if(source.Item.Issue!=null || dest.Item.Issue!=null || File.Exists(Path.Combine(source.Folder,Slot.MixedFile)) ||
            !Pair(source.Folder,source.Item.Kind=="reward").Matches(source.Files) ||
            !DirectorySafe(Path.GetDirectoryName(dest.Folder)!) || Occupied(dest.Folder)!=dest.Item.Occupied ||
            dest.Item.Occupied && !Pair(dest.Folder).Matches(dest.Files))throw Changed();
        // The backup root may not exist until the first write. Never follow a redirected archive folder.
        var root=Path.Combine(home,"backups");
        foreach(var path in new[]{root,Path.Combine(root,Slot.BackupGroup(MainFile(dest.Folder)))})
            if(Occupied(path)&&!DirectorySafe(path))throw Changed();
    }
}
