using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed record BrowserProxy(string Mode,string Server="")
{
    static ArgumentException Invalid()=>new(Pick(
        "请选择 HTTP、HTTPS 或 SOCKS5，分别填写主机名或 IP 和 1–65535 的端口。请勿填写账号、密码或完整网址。",
        "Choose HTTP, HTTPS or SOCKS5. Enter only a host or IP and a separate port from 1 to 65535. Omit credentials and URLs."));
    static IOException StorageError()=>new(Pick(
        "无法安全读取或保存内置网页的代理设置。请在管理设置中重新配置代理。",
        "Cannot safely read or save the built-in browser proxy settings. Reconfigure the proxy in Settings."));

    // Split only a literal scheme and an unambiguous port. Do not let URI
    // normalization silently discard embedded credentials, paths or arguments.
    internal static BrowserProxy FromFields(string scheme,string host,string port)
    {
        host=host.Trim();
        int marker=host.IndexOf("://",StringComparison.Ordinal);
        if(marker>=0)
        {
            scheme=host[..marker];
            host=host[(marker+3)..];
        }
        if(host.EndsWith('/'))host=host[..^1];
        int colon=host.LastIndexOf(':');
        // A complete IPv6 URL needs brackets. Bare IPv6 is valid in the host field
        // only when the port is entered separately.
        if(marker>=0&&colon!=host.IndexOf(':')&&!host.StartsWith('['))throw Invalid();
        if(colon>0&&(colon==host.IndexOf(':')||host[0]=='['&&host[colon-1]==']'))
        {
            port=host[(colon+1)..];
            host=host[..colon];
        }
        return Custom(scheme,host,port.Trim());
    }

    internal static BrowserProxy Custom(string scheme,string host,string port)
    {
        if(scheme is not {Length:>=4 and <=6} || scheme.ToLowerInvariant() is not ("http" or "https" or "socks5") ||
           host is not {Length:>0 and <=253} || port is not {Length:>0 and <=5} || port[0]=='0' ||
           !port.All(char.IsAsciiDigit)||!ushort.TryParse(port,NumberStyles.None,CultureInfo.InvariantCulture,out _))
            throw Invalid();
        if(host.Contains(':'))
        {
            if(host.StartsWith('[')&&host.EndsWith(']'))host=host[1..^1];
            if(!host.All(c=>char.IsAsciiHexDigit(c)||c is ':' or '.') ||
               !IPAddress.TryParse(host,out var ip)||ip.AddressFamily!=AddressFamily.InterNetworkV6)throw Invalid();
            host="["+ip+"]";
        }
        else
        {
            if(!host.All(c=>char.IsLetterOrDigit(c)||c is '-' or '.'))throw Invalid();
            // IPAddress also accepts shortened, hexadecimal and octal IPv4 forms.
            // Only canonical dotted decimal means the same thing to every URL parser.
            if(IPAddress.TryParse(host,out var ip))
            {
                if(ip.AddressFamily!=AddressFamily.InterNetwork||ip.ToString()!=host)throw Invalid();
            }
            else
            {
                try {host=new IdnMapping{UseStd3AsciiRules=true}.GetAscii(host).ToLowerInvariant();}
                catch(ArgumentException){throw Invalid();}
                var labels=host.Split('.');
                if(host.Length>253||labels.Any(s=>s.Length is 0 or >63||s[0]=='-'||s[^1]=='-'||
                    !s.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-'))||labels[^1].All(char.IsAsciiDigit)||
                    labels[^1].StartsWith("0x",StringComparison.Ordinal)&&labels[^1][2..].All(char.IsAsciiHexDigit))throw Invalid();
            }
        }
        return new("custom",$"{scheme.ToLowerInvariant()}://{host}:{port}");
    }

    // Validate again at use sites. A record constructed directly or loaded from disk
    // must never supply additional switches, a proxy list, a path or user information.
    string CheckedMode()
    {
        if(Mode is "off" or "system" && Server=="")return Mode;
        if(Mode=="custom"&&Server is {Length:>0 and <=270})
        {
            int start=Server.IndexOf("://",StringComparison.Ordinal),end=Server.LastIndexOf(':');
            if(start>0&&end>start+3&&this==Custom(Server[..start],Server[(start+3)..end],Server[(end+1)..]))return Mode;
        }
        throw Invalid();
    }
    internal string Arguments=>CheckedMode() switch
    {
        "system"=>"", "off"=>"--no-proxy-server", _=>"--proxy-server="+Server
    };
    internal string ProfileTag=>CheckedMode()=="custom" ?
        "custom-"+Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(Server)))[..32]:Mode;

    // WinHTTP returns only settings enabled on the current user's active connection.
    // Do not run network discovery or copy the system proxy address into the app config.
    [StructLayout(LayoutKind.Sequential)]
    struct UserProxy {internal int Detect;internal nint Pac,Proxy,Bypass;}
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winhttp.dll",ExactSpelling=true,SetLastError=true)]
    static extern bool WinHttpGetIEProxyConfigForCurrentUser(out UserProxy config);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll",ExactSpelling=true)]
    static extern nint GlobalFree(nint memory);
    internal static bool Configured(string? proxy,string? pac)=>
        !string.IsNullOrWhiteSpace(pac)||proxy!=null&&proxy.Split(';')
            .Any(part=>!string.IsNullOrWhiteSpace(part[(part.IndexOf('=')+1)..]));
    internal static bool SystemEnabled()
    {
        UserProxy config=default;
        try
        {
            if(WinHttpGetIEProxyConfigForCurrentUser(out config))
                return Configured(Marshal.PtrToStringUni(config.Proxy),Marshal.PtrToStringUni(config.Pac));
            if(Marshal.GetLastPInvokeError()==2)return false; // ERROR_FILE_NOT_FOUND
            throw StorageError();
        }
        catch(Exception e) when(e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {throw StorageError();}
        finally
        {
            if(config.Proxy!=0)GlobalFree(config.Proxy);
            if(config.Pac!=0)GlobalFree(config.Pac);
            if(config.Bypass!=0)GlobalFree(config.Bypass);
        }
    }

    static readonly object Gate=new();
    static readonly JsonSerializerOptions Json=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase, MaxDepth=2, AllowDuplicateProperties=false,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow, RespectNullableAnnotations=true,
        RespectRequiredConstructorParameters=true
    };

    static string ConfigPath(string local)
    {
        if(!Path.IsPathFullyQualified(local))throw StorageError();
        string root=Path.GetFullPath(local);
        if(root.StartsWith(@"\\",StringComparison.Ordinal))throw StorageError();
        // Walk from the volume down so even a redirected parent cannot send us elsewhere.
        string folder=Path.GetPathRoot(root)!;
        foreach(var part in Path.Combine(root,"PywelEditor")[folder.Length..].Split(Path.DirectorySeparatorChar))
        {
            folder=Path.Combine(folder,part);
            var dir=new DirectoryInfo(folder);
            if(dir.LinkTarget!=null||File.Exists(folder)||dir.Exists&&dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw StorageError();
        }
        var file=new FileInfo(Path.Combine(folder,"browser-proxy.json"));
        if(file.LinkTarget!=null||Directory.Exists(file.FullName)||file.Exists&&file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw StorageError();
        return file.FullName;
    }

    internal static BrowserProxy Read(string local)=>Read(local,SystemEnabled);
    internal static BrowserProxy Read(string local,Func<bool> systemEnabled)
    {
        lock(Gate)
        try
        {
            string path=ConfigPath(local);
            FileStream stream;
            try {stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);}
            catch(Exception e) when(e is FileNotFoundException or DirectoryNotFoundException)
            {return new(systemEnabled()?"system":"off");}
            using(stream)
            {
                if(stream.Length is <=0 or >2048)throw StorageError();
                var result=JsonSerializer.Deserialize<BrowserProxy>(stream,Json)??throw StorageError();
                result.CheckedMode();
                return result;
            }
        }
        catch {throw StorageError();}
    }

    internal void Save(string local)
    {
        CheckedMode();
        lock(Gate)
        try
        {
            string path=ConfigPath(local),folder=Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(folder);
            ConfigPath(local);
            string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
            var output=File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            try
            {
                using(output){JsonSerializer.Serialize(output,this,Json);output.Flush(true);}
                File.Move(temp,ConfigPath(local),true);
            }
            finally {if(File.Exists(temp))File.Delete(temp);}
        }
        catch {throw StorageError();}
    }
}
