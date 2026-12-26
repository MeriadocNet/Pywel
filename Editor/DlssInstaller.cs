using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed class DlssInstaller(string home,string local)
{
    internal sealed record Notice(string File,int Percent);
    internal sealed record Component(string Name,string Version,string Digest,string Source,string? LocalFile,
        string Url,int Bytes,bool Owned,int Length);
    internal sealed record Plan(string Ticket,int Adapter,string Bin,string[] Conflicts,string[] Warnings,Component[] Files,
        bool Ready,bool Installed,bool Removable,bool Running);
    Plan? pending;
    string? selected;
    static StringComparer Paths=>StringComparer.OrdinalIgnoreCase;
    static IOException Changed()=>new(Pick("组件、驱动或游戏目录已变化。请重新检查。","The components, driver or game directory changed. Check again."));
    static bool Link(string path)=>(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;
    static void CheckGame(string bin)
    {
        string exe=Path.Combine(bin,"CrimsonDesert.exe");
        if(!File.Exists(exe)||Link(bin)||Link(exe)||Link(Directory.GetParent(bin)!.FullName))throw Changed();
    }
    string Record(string bin)
    {
        var id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(bin).ToUpperInvariant())))[..24];
        return Path.Combine(local,"PywelEditor","DLSS5",id+".json");
    }
    string[] Owned(string bin)
    {
        string record=Record(bin);
        if(!File.Exists(record))return [];
        if(Link(record)||Link(Path.GetDirectoryName(record)!)||new FileInfo(record).Length is <=0 or >2048)throw Changed();
        var names=JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(record))??throw Changed();
        if(names.Length is 0 or >3||names.Distinct(Paths).Count()!=names.Length||
            names.Any(name=>!DlssPackage.All.Any(p=>p.FileName==name)))throw Changed();
        return names;
    }

    public Plan Inspect(int adapter,string? folder)
    {
        pending=null;
        string bin=Path.Combine(PerformanceService.Game(home).game,"bin64");
        selected=folder;
        var hw=DisplayProbe.Detect(bin);
        var card=hw.Cards.FirstOrDefault(c=>c.Index==(adapter<0?hw.Preferred:adapter))??throw Changed();
        return pending=InspectAt(bin,card,hw.Dlss,folder);
    }

    internal Plan InspectAt(string bin,VideoCard card,bool native,string? folder)
    {
        CheckGame(bin);
        var owned=Owned(bin);
        var conflicts=new List<string>();
        var warnings=new List<string>();
        if(card.Rtx!=50||card.Vendor!=0x10de)conflicts.Add(Pick("此安装方案仅支持 GeForce RTX 50 系列。","This installer requires a GeForce RTX 50 GPU."));
        if(card.Driver<61500)conflicts.Add(Pick("此方案要求检测到 615.00 或更新的 NVIDIA 驱动。","This profile requires a detected NVIDIA driver of 615.00 or newer."));
        if(!native)conflicts.Add(Pick("未检测到游戏原生的 DLSS 超分辨率组件。","The game's native DLSS Super Resolution files are missing."));
        foreach(string file in new[]{"d3d12.dll","d3d11.dll","ReShade64.dll","ReShade32.dll","OptiScaler.dll","ReShade64.json"})
            if(File.Exists(Path.Combine(bin,file)))conflicts.Add(file);
        foreach(var other in Directory.EnumerateFiles(bin,"*.addon64").Take(100))
            if(!Paths.Equals(Path.GetFileName(other),DlssPackage.Reno.FileName))conflicts.Add(Path.GetFileName(other));
        foreach(string file in new[]{"ReShade.ini","winmm.dll","version.dll","dinput8.dll","DmmRuntime.asi","CrimsonCoop.asi"})
            if(File.Exists(Path.Combine(bin,file)))warnings.Add(file);
        var paths=new[]{folder,Path.Combine(home,"tools","dlss5")}.OfType<string>()
            .Where(f=>Directory.Exists(f)&&!Link(f)&&!Paths.Equals(f,bin)).Distinct(Paths).ToArray();
        var parts=new List<Component>();
        bool intact=true;
        foreach(var package in DlssPackage.All)
        {
            string file=Path.Combine(bin,package.FileName);
            bool mine=owned.Contains(package.FileName);
            string type="download";
            string? source=null;
            if(File.Exists(file)||Directory.Exists(file))
            {
                if(package.Valid(file))type="present";
                else
                {
                    type="conflict";
                    conflicts.Add(package.FileName);
                    if(mine)intact=false;
                }
            }
            else
            {
                foreach(string dir in paths)
                {
                    foreach(string name in new[]{package.EntryName,package.FileName}.Distinct(Paths))
                    {
                        string path=Path.Combine(dir,name);
                        if(!File.Exists(path))continue;
                        if(package.Valid(path)){source=path;break;}
                        if(folder==dir)warnings.Add(Pick("已忽略校验不符的来源文件 ","Ignored an unverified source file ")+name);
                    }
                    if(source!=null)break;
                }
                if(source!=null)type="local";
                if(owned.Length>0)conflicts.Add(Pick("部分已安装文件缺失，请先卸载再重装。","Some managed files are missing. Uninstall before reinstalling."));
            }
            parts.Add(new(package.FileName,package.Version,package.Digest,type,source,package.Url,
                type=="download"?package.ArchiveLength:0,mine,package.Length));
        }
        bool running=GameGuard.Running(Path.Combine(bin,"CrimsonDesert.exe"));
        bool complete=parts.All(p=>p.Source=="present");
        return new(Guid.NewGuid().ToString("N"),card.Index,bin,conflicts.Distinct().ToArray(),warnings.ToArray(),parts.ToArray(),
            !complete&&!running&&conflicts.Count==0,complete,!running&&owned.Length>0&&intact,running);
    }

    public async Task Finish(string ticket,bool remove,IProgress<Notice> progress,CancellationToken stop)
    {
        if(pending is not {} p||p.Ticket!=ticket)throw Changed();
        pending=null;
        var current=Inspect(p.Adapter,selected);
        pending=null;
        if(!Paths.Equals(current.Bin,p.Bin)||!current.Files.SequenceEqual(p.Files)||!current.Warnings.SequenceEqual(p.Warnings))
            throw Changed();
        if(remove)Remove(current);
        else
        {
            // A download may take minutes. Detect a newly installed competing
            // proxy, a concurrent game update or a changed GPU before publishing.
            var install=PerformanceService.Game(home);
            void Recheck()
            {
                if(PerformanceService.Game(home)!=install)throw Changed();
                var latest=Inspect(p.Adapter,selected);
                pending=null;
                if(!latest.Ready||!Paths.Equals(latest.Bin,current.Bin)||!latest.Files.SequenceEqual(current.Files)||
                    !latest.Warnings.SequenceEqual(current.Warnings))throw Changed();
            }
            await Install(current,progress,stop,Recheck).ConfigureAwait(false);
        }
    }

    static void CheckIdle(string bin)
    {
        CheckGame(bin);
        if(GameGuard.Running(Path.Combine(bin,"CrimsonDesert.exe")))
            throw new IOException(Pick("请完全退出游戏再操作。","Close the game before continuing."));
    }

    internal async Task Install(Plan plan,IProgress<Notice> progress,CancellationToken stop,Action? recheck=null)
    {
        if(!plan.Ready)throw Changed();
        CheckIdle(plan.Bin);
        string receipt=Record(plan.Bin);
        var root=Path.GetDirectoryName(receipt)!;
        Directory.CreateDirectory(root);
        if(Link(root))throw Changed();
        string entry=receipt+"."+Guid.NewGuid().ToString("N")+".tmp";
        var staged=new List<(DlssPackage Part,string Temp,string Destination)>();
        var added=new List<(DlssPackage Part,string Target)>();
        try
        {
            // Publish the loader last so an interrupted download cannot activate a partial setup.
            foreach(var package in DlssPackage.All.Reverse())
            {
                var item=plan.Files.Single(f=>f.Name==package.FileName);
                if(item.Source=="present")continue;
                string tmp=Path.Combine(plan.Bin,".pywel-"+Guid.NewGuid().ToString("N")+".tmp");
                string dest=Path.Combine(plan.Bin,package.FileName);
                staged.Add((package,tmp,dest));
                progress.Report(new(package.FileName,0));
                await package.Stage(item.LocalFile,tmp,value=>progress.Report(new(package.FileName,value)),stop).ConfigureAwait(false);
                progress.Report(new(package.FileName,100));
            }
            stop.ThrowIfCancellationRequested();
            recheck?.Invoke();
            CheckIdle(plan.Bin);
            if(File.Exists(receipt)||staged.Count==0)throw Changed();
            foreach(var part in DlssPackage.All)
                if(!staged.Any(x=>x.Part==part)&&!part.Valid(Path.Combine(plan.Bin,part.FileName)))throw Changed();
            using(var stream=new FileStream(entry,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream,staged.Select(x=>x.Part.FileName).ToArray());
                stream.Flush(true);
            }
            foreach(var (part,tmp,dest) in staged)
            {
                stop.ThrowIfCancellationRequested();
                if(!part.Valid(tmp))throw Changed();
                File.Move(tmp,dest,false);
                added.Add((part,dest));
            }
            if(added.Any(x=>!x.Part.Valid(x.Target)))throw Changed();
            File.Move(entry,receipt,false);
        }
        catch
        {
            foreach(var (part,target) in added.AsEnumerable().Reverse())
                if(part.Valid(target))File.Delete(target);
            throw;
        }
        finally
        {
            foreach(var item in staged)if(File.Exists(item.Temp))File.Delete(item.Temp);
            if(File.Exists(entry))File.Delete(entry);
        }
    }
    internal void Remove(Plan plan)
    {
        if(!plan.Removable)throw Changed();
        CheckIdle(plan.Bin);
        string receipt=Record(plan.Bin);
        var recorded=Owned(plan.Bin);
        if(recorded.Length==0||!recorded.ToHashSet().SetEquals(plan.Files.Where(f=>f.Owned).Select(f=>f.Name)))throw Changed();
        var moved=new List<(string File,string Temp)>();
        try
        {
            foreach(var package in DlssPackage.All.Where(p=>recorded.Contains(p.FileName)))
            {
                string target=Path.Combine(plan.Bin,package.FileName);
                if(!File.Exists(target))continue;
                if(!package.Valid(target))throw Changed();
                string tmp=Path.Combine(plan.Bin,".pywel-"+Guid.NewGuid().ToString("N")+".tmp");
                File.Move(target,tmp,false);
                moved.Add((target,tmp));
                if(!package.Valid(tmp))throw Changed();
            }
            File.Delete(receipt);
        }
        catch
        {
            foreach(var item in moved.AsEnumerable().Reverse())File.Move(item.Temp,item.File,false);
            throw;
        }
        foreach(var item in moved)File.Delete(item.Temp);
    }
}
