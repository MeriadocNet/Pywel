using System.Security.Cryptography;
using System.Text.RegularExpressions;
using SharpCompress.Archives;
using SharpCompress.Common;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static class ModFiles
{
    public static readonly StringComparer Ignore = StringComparer.OrdinalIgnoreCase;
    public const string Disabled = ".disabled";
    public static string Strip(string name) => name.EndsWith(Disabled,StringComparison.OrdinalIgnoreCase) ? name[..^Disabled.Length] : name;
    public static string Hash(string path)
    {
        using var f=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(f));
    }
    public static bool Plain(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint)==0; }
        catch(Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }
    public static bool Folder(string path) => Directory.Exists(path) && Plain(path);
    public static bool FileAt(string path) => File.Exists(path) && Plain(path);
    public static bool Safe(string name)
    {
        if(name.Length is <1 or >450 || name.Contains('\\') || name.StartsWith('/'))return false;
        foreach(var part in name.Split('/'))
        {
            if(part.Length is <1 or >200 || part[^1] is ' ' or '.' || part.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                part.Any(c=>c is >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069') ||
                Regex.IsMatch(part,@"^(?:CON|AUX|PRN|NUL|COM[0-9¹²³]|LPT[0-9¹²³]|CONIN\$|CONOUT\$)\s*(?:\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
                return false;
        }
        return true;
    }
    public static InvalidDataException UnsafePath() => new(Pick("路径不安全、目标是链接或目录已失效，已停止操作。",
        "Unsafe path, linked destination or missing folder. Stopped."));
    public static string Under(string root,string relative)
    {
        if(!Safe(relative) || !Folder(root)) throw UnsafePath();
        var path=root;
        foreach(var part in relative.Split('/'))
        {
            path=Path.Combine(path,part);
            if((Path.Exists(path) && !Plain(path)) || new FileInfo(path).LinkTarget!=null)throw UnsafePath();
        }
        var full=Path.GetFullPath(path);
        if(!Ignore.Equals(Path.GetRelativePath(root,full).Replace('\\','/'),relative))
            throw UnsafePath();
        return full;
    }
    internal static string? Text(string path,int limit=2<<20)
    {
        try
        {
            if(!FileAt(path))return null;
            using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            if(f.Length>limit)return null;
            using var reader=new StreamReader(f,detectEncodingFromByteOrderMarks:true);
            return reader.ReadToEnd();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return null;}
    }
    public static void CheckNative(string file,bool dll)
    {
        using var input=File.OpenRead(file);
        try
        {
            using var pe=new System.Reflection.PortableExecutable.PEReader(input);
            var header=pe.PEHeaders.CoffHeader;
            if(header.Machine==System.Reflection.PortableExecutable.Machine.Amd64 &&
                pe.PEHeaders.PEHeader!=null && header.Characteristics.HasFlag(System.Reflection.PortableExecutable.Characteristics.Dll)==dll)
                return;
        }
        catch(BadImageFormatException){}
        throw new InvalidDataException(Pick("插件或加载器不是有效的 Windows x64 模块。","The plugin or loader is not a Windows x64 module."));
    }
}

internal static class ModArchive
{
    internal const long MaxDownload = 2L << 30;
    const long MaxTotal=4L<<30, MaxFile=1L<<30;
    const int MaxFiles=20000;
    internal sealed record Asset(string Name,string Temp,string Hash,long Size,DateTimeOffset? Modified);
    static InvalidDataException Invalid() => new(Pick("请选择完整、未加密的 ZIP、7z、RAR 或单个 ASI 文件。压缩包上限 2 GiB，解压上限 4 GiB。",
        "Choose a complete unencrypted ZIP, 7z, RAR or a single ASI file. Limit 2 GiB compressed and 4 GiB unpacked."));

    internal static Asset[] Extract(string source,string destination,CancellationToken cancel)
    {
        var info=new FileInfo(source);
        if(!ModFiles.FileAt(source) || info.Length is <1 or >MaxDownload)throw Invalid();
        Directory.CreateDirectory(destination);
        var names=new HashSet<string>(ModFiles.Ignore);
        var assets=new List<Asset>();
        long total=0;
        var buffer=new byte[131072];
        void Copy(Stream content,string name,long expected,DateTimeOffset? modified)
        {
            cancel.ThrowIfCancellationRequested();
            if(!ModFiles.Safe(name) || !names.Add(name))throw ModFiles.UnsafePath();
            if(expected is <0 or >MaxFile || expected+total>MaxTotal || names.Count>MaxFiles)throw Invalid();
            // Entries are always stored under numeric names. No archive-provided path is extracted directly.
            string temp=Path.Combine(destination,names.Count+".part");
            using var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long n=0;
            int read;
            while((read=content.Read(buffer))>0)
            {
                cancel.ThrowIfCancellationRequested();
                n+=read;
                if(n>expected || total+n>MaxTotal)throw Invalid();
                hash.AppendData(buffer,0,read);
                output.Write(buffer,0,read);
            }
            if(n!=expected)throw Invalid();
            total+=n;
            assets.Add(new(name,temp,Convert.ToHexString(hash.GetHashAndReset()),n,modified));
        }
        using var stream=info.OpenRead();
        if(ModFiles.Ignore.Equals(info.Extension,".asi"))
        {
            Copy(stream,info.Name,stream.Length,info.LastWriteTimeUtc);
            return assets.ToArray();
        }
        using var archive=ArchiveFactory.OpenArchive(stream);
        if(archive.Type is not (ArchiveType.Zip or ArchiveType.SevenZip or ArchiveType.Rar) || archive.IsEncrypted)throw Invalid();
        int count=0;
        void ExtractEntry(IEntry e,Func<Stream> open)
        {
            cancel.ThrowIfCancellationRequested();
            var name=(e.Key??"").Replace('\\','/');
            while(name.StartsWith("./",StringComparison.Ordinal))name=name[2..];
            if(++count>MaxFiles || e.IsEncrypted || e.IsSplitAfter) throw Invalid();
            int attr=e.Attrib??0;
            if(e.LinkTarget!=null || (attr & 0x400)!=0 || ((attr>>16)&0xF000)==0xA000 ||
                !ModFiles.Safe(e.IsDirectory ? name.TrimEnd('/') : name))throw ModFiles.UnsafePath();
            if(e.IsDirectory)return;
            using var entry=open();
            Copy(entry,name,e.Size,e.LastModifiedTime);
        }
        if(archive.IsSolid || archive.Type==ArchiveType.SevenZip)
        {
            using var reader=archive.ExtractAllEntries();
            while(reader.MoveToNextEntry())ExtractEntry(reader.Entry,()=>reader.OpenEntryStream());
        }
        else foreach(var entry in archive.Entries)ExtractEntry(entry,()=>entry.OpenEntryStream());
        if(assets.Count==0)throw Invalid();
        return assets.ToArray();
    }
}
