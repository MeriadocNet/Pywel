using System.Security.Cryptography;
using System.Text.RegularExpressions;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// All application paths are native. The WebView can only identify a backup
// returned by this instance, never supply a file name, XML or a target path.
internal sealed class GraphicsStore(string local)
{
    internal string PathName { get; }=Path.Combine(local,"Pearl Abyss","CD","save","user_engine_option_save.xml");
    internal string Backups { get; }=Path.Combine(local,"PywelEditor","GraphicsBackups");
    internal sealed record Backup(string Id,string Time);
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    static IOException Changed()=>new(Pick("画质设置已变动。请重新检测后再应用。","Graphics settings changed. Detect again before applying."));
    static void EnsureFolder(string path)
    {
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException(Pick("跳过了重定向的设置目录。","Redirected settings directories are not supported."));
    }

    static byte[] ReadFile(string path)
    {
        var file=new FileInfo(path);
        if(!file.Exists)throw new FileNotFoundException(Pick("找不到游戏画质配置。请先启动游戏，保存设置并退出。",
            "Graphics configuration not found. Launch the game, save settings and exit first."));
        EnsureFolder(file.DirectoryName!);
        if(file.Length is <=0 or >GameGraphics.MaxSize||(file.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new IOException(Pick("配置大小异常或文件是链接，已停止。","Unexpected file size or link. No changes made."));
        using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(input.Length is <=0 or >GameGraphics.MaxSize)throw Changed();
        var bytes=new byte[(int)input.Length];
        input.ReadExactly(bytes);
        return bytes;
    }
    public byte[] Read()=>ReadFile(PathName);

    public Backup[] List()
    {
        if(!Directory.Exists(Backups))return [];
        EnsureFolder(Backups);
        return new DirectoryInfo(Backups).EnumerateFiles("*.xml")
            .Where(f=>f.Length is >0 and <=GameGraphics.MaxSize && (f.Attributes&FileAttributes.ReparsePoint)==0 &&
                Regex.IsMatch(f.Name,@"^\d{8}-\d{6}-\d{7}-[A-F0-9]{64}\.xml$"))
            .OrderByDescending(f=>f.Name,StringComparer.Ordinal).Take(50)
            .Select(f=>new Backup(f.Name,f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"))).ToArray();
    }
    public byte[] ReadBackup(string id)
    {
        var backup=List().FirstOrDefault(b=>b.Id==id)??throw Changed();
        byte[] bytes=ReadFile(Path.Combine(Backups,backup.Id));
        if(!id.EndsWith("-"+Hash(bytes)+".xml",StringComparison.Ordinal))
            throw new IOException(Pick("备份校验失败。","Backup integrity check failed."));
        return bytes;
    }
    static void WriteNew(string path,byte[] bytes)
    {
        using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        output.Write(bytes);
        output.Flush(true);
    }
    void Idle()
    {
        if(GameGuard.Running(PathName))throw new IOException(Pick("请先完全退出红色沙漠，避免游戏覆盖更改。","Close Crimson Desert before writing settings."));
    }

    public string? Commit(byte[] baseline,byte[] replacement)
    {
        Idle();
        if(!Read().SequenceEqual(baseline))throw Changed();
        if(replacement.SequenceEqual(baseline))return null;
        if(replacement.Length is 0 or >GameGraphics.MaxSize)throw Changed();
        Directory.CreateDirectory(Backups);
        EnsureFolder(Backups);
        string name=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff",System.Globalization.CultureInfo.InvariantCulture)+"-"+Hash(baseline)+".xml";
        var backup=Path.Combine(Backups,name);
        WriteNew(backup,baseline);
        if(!ReadFile(backup).SequenceEqual(baseline))throw Changed();
        string tmp=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";
        string previous=tmp+".previous";
        try
        {
            WriteNew(tmp,replacement);
            if(!ReadFile(tmp).SequenceEqual(replacement)||!Read().SequenceEqual(baseline))throw Changed();
            Idle();
            File.Replace(tmp,PathName,previous);
            try
            {
                if(!ReadFile(previous).SequenceEqual(baseline)||!Read().SequenceEqual(replacement))throw Changed();
            }
            catch
            {
                // Keep the real previous bytes even if another process wrote in
                // the last instant between the second check and the atomic swap.
                if(File.Exists(previous))File.Replace(previous,PathName,null);
                throw;
            }
            try{File.Delete(previous);}catch(IOException){ }catch(UnauthorizedAccessException){ }
            return backup;
        }
        finally
        {
            if(File.Exists(tmp))File.Delete(tmp);
        }
    }
}
