using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// Only exact known packages. No remote manifests, no external installer, no
// execution or unbounded extraction. ReShade's self-extracting zip is data only.
internal sealed record DlssPackage(string FileName,string Version,string EntryName,int Length,string Digest,
    string Url,int ArchiveLength,string ArchiveDigest)
{
    internal const string Rhi="https://github.com/RankFTW/rhi-repo/releases/download/";
    public static readonly DlssPackage ReShade=new("dxgi.dll","ReShade 6.8.0 · Add-on","ReShade64.dll",5592064,
        "0CEE63F9C9F13F3AC909C5B4903F4DBB4B719A7AB3B4F13B0DEAF83C814B94F7",
        "https://reshade.me/downloads/ReShade_Setup_6.8.0_Addon.exe",4318424,
        "AFE4C8F13048306307983B8B3D41D5BF00A86820440B0E57DEA10950E1176445");
    public static readonly DlssPackage Reno=new("renodx-dlss5.addon64","RenoDX DLSS5 10.8.0","renodx-dlss5.addon64",7991808,
        "79871879324053D49931A9F8C1865FCB83E8146DF4A56B146D7A8A14CC7E70FE",
        Rhi+"renodx-dlss5-10.8.0/renodx-dlss5_10.8.0.zip",2635198,
        "FABA7814FA90B6B21786C98A45732DBE80F01FA36745C46324472E14AC0F440D");
    // This is the digest of the untouched NVIDIA-signed 310.9.16.0 binary.
    // In particular, the similarly named modified 310.9.16 build is not accepted.
    public static readonly DlssPackage Runtime=new("nvngx_dlssnr.dll","NVIDIA DLSS NR 310.9.16.0","nvngx_dlssnr.dll",266424944,
        "2BC19BC09A7B89DD44F73E2AC0108FCC586E2154BDD0830F242F4F040E28789F",
        Rhi+"dlssnr-310.9.16-nvidia/nvngx_dlssnr_310.9.16-nvidia.zip",184678049,
        "5277355F0578D36F2A25413D8C7FF4C6F9966CEA5BAD714305F23B20173E09F6");
    public static readonly DlssPackage[] All=[ReShade,Reno,Runtime];
    static readonly HttpClient Http=new(new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false})
        {Timeout=TimeSpan.FromSeconds(25)};
    const int BlockSize=128*1024;

    internal bool Valid(string file)
    {
        var info=new FileInfo(file);
        if(!info.Exists||info.Length!=Length||(info.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)return false;
        using var stream=File.OpenRead(file);
        return stream.Length==Length && Convert.ToHexString(SHA256.HashData(stream))==Digest;
    }

    InvalidDataException Invalid()=>new(Pick("文件校验失败，已中止安装。","Integrity check failed. Installation stopped.")+" "+Version);

    async Task Fetch(Stream storage,Action<int> progress,CancellationToken stop)
    {
        var location=new Uri(Url);
        for(int attempt=0;attempt<4;attempt++)
        {
            if(location.Scheme!="https"||!location.IsDefaultPort||location.UserInfo!=""||
                location.Host is not ("reshade.me" or "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                throw Invalid();
            using var request=new HttpRequestMessage(HttpMethod.Get,location);
            request.Headers.UserAgent.ParseAdd(PywelBuild.UserAgent + " (Windows; DLSS5)");
            using var response=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,stop).ConfigureAwait(false);
            if(response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                location=new Uri(location,response.Headers.Location??throw Invalid());
                continue;
            }
            response.EnsureSuccessStatusCode();
            if(response.Content.Headers.ContentLength is long len&&len!=ArchiveLength)throw Invalid();
            using var data=await response.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
            var buffer=new byte[BlockSize];
            int total=0,previous=-1;
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var idle=CancellationTokenSource.CreateLinkedTokenSource(stop);
            while(true)
            {
                idle.CancelAfter(TimeSpan.FromSeconds(40));
                int count=await data.ReadAsync(buffer.AsMemory(),idle.Token).ConfigureAwait(false);
                if(count==0)break;
                if(total+count>ArchiveLength)throw Invalid();
                hash.AppendData(buffer,0,count);
                await storage.WriteAsync(buffer.AsMemory(0,count),stop).ConfigureAwait(false);
                total+=count;
                int pct=(int)(total*100L/ArchiveLength);
                if(previous!=pct){progress(pct);previous=pct;}
            }
            if(total!=ArchiveLength||Convert.ToHexString(hash.GetHashAndReset())!=ArchiveDigest)throw Invalid();
            storage.Position=0;
            return;
        }
        throw Invalid();
    }

    internal async Task Stage(string? source,string file,Action<int> progress,CancellationToken stop)
    {
        using(var target=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,BlockSize,FileOptions.SequentialScan))
        {
            if(source!=null)
            {
                if(!Valid(source))throw Invalid();
                using var input=File.OpenRead(source);
                if(input.Length!=Length)throw Invalid();
                await input.CopyToAsync(target,BlockSize,stop).ConfigureAwait(false);
            }
            else
            {
                using var temp=new FileStream(Path.Combine(Path.GetTempPath(),Path.GetRandomFileName()),FileMode.CreateNew,
                    FileAccess.ReadWrite,FileShare.None,BlockSize,FileOptions.DeleteOnClose);
                await Fetch(temp,progress,stop).ConfigureAwait(false);
                // Pinned ReShade 6.8.0 add-on installer: embedded ZIP without
                // setup prefix or signing trailer. Only ReShade64.dll is used.
                using var payload=this==ReShade?EmbeddedZip(temp):null;
                using var archive=new ZipArchive((Stream?)payload??temp,ZipArchiveMode.Read,true);
                var entry=archive.GetEntry(EntryName);
                if(entry==null||entry.Length!=Length||archive.Entries.Count>64)throw Invalid();
                using var stream=entry.Open();
                await stream.CopyToAsync(target,BlockSize,stop).ConfigureAwait(false);
            }
            target.Flush(true);
        }
        stop.ThrowIfCancellationRequested();
        if(!Valid(file))throw Invalid();
    }

    static MemoryStream EmbeddedZip(Stream data)
    {
        data.Position=153088;
        byte[] chunk=new byte[4310459-153088];
        data.ReadExactly(chunk);
        return new(chunk,false);
    }
}
