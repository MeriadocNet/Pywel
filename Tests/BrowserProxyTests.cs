using System.Text.Json;
using Pywel;

// All settings live under the caller's temporary folder. System detection is injected.
internal static class BrowserProxyTests
{
    const string Private="private-fixture-value";
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("Browser proxy: "+reason);
    }
    static void Reject<T>(Action action) where T:Exception
    {
        try {action();}
        catch(T error)
        {
            Check(error.InnerException==null&&!error.ToString().Contains(Private),"input disclosed by exception");
            return;
        }
        throw new InvalidOperationException("Browser proxy accepted invalid input");
    }

    internal static void Run(string temp)
    {
        var system=new BrowserProxy("system");
        var off=new BrowserProxy("off");
        var http=BrowserProxy.Custom("HTTP","127.0.0.1","7890");
        var https=BrowserProxy.Custom("HTTPS","Proxy.Example","443");
        var socks=BrowserProxy.Custom("SOCKS5","2001:0DB8::1","1080");
        Check(system.Arguments==""&&off.Arguments=="--no-proxy-server"&&
            http.Arguments=="--proxy-server=http://127.0.0.1:7890"&&https.Server=="https://proxy.example:443"&&
            socks.Server=="socks5://[2001:db8::1]:1080"&&socks==BrowserProxy.Custom("socks5","[2001:db8::1]","1080"),
            "mode arguments or IPv6 normalization");
        Check(BrowserProxy.Custom("http","localhost","1").Server=="http://localhost:1"&&
            BrowserProxy.Custom("https","例子.测试","65535").Server=="https://xn--fsqu00a.xn--0zwm56d:65535",
            "DNS and port boundaries");
        Check(BrowserProxy.FromFields("HTTP"," 127.0.0.1:7890 ","")==http&&
            BrowserProxy.FromFields("HTTP","HTTPS://Proxy.Example:443/","7890")==https&&
            BrowserProxy.FromFields("HTTP","socks5://[2001:db8::1]:1080","")==socks&&
            BrowserProxy.FromFields("SOCKS5","2001:db8::1"," 1080 ")==socks&&
            BrowserProxy.FromFields("HTTPS","proxy.example","443")==https,"pasted endpoints or separate fields");
        foreach(var pasted in new[]{"host:","socks5://2001:db8::1:1080","socks5://[::1]extra:1080",
            "http://"+Private+"@proxy.example:7890","http://proxy.example:7890/path","file://host:1",
            "http://proxy.example:7890#frag","proxy.example:7890?query","http://proxy.example:7890 --argument"})
            Reject<ArgumentException>(()=>BrowserProxy.FromFields("HTTP",pasted,"80"));
        BrowserProxy[] options=[off,system,http,https,socks,BrowserProxy.Custom("https","127.0.0.1","7890"),
            BrowserProxy.Custom("http","127.0.0.1","7891")];
        Check(options.Select(p=>p.ProfileTag).Distinct().Count()==options.Length&&
            options.All(p=>p.ProfileTag.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-'))&&
            !http.ProfileTag.Contains("127.0.0.1")&&https.ProfileTag==BrowserProxy.Custom("https","proxy.example","443").ProfileTag,
            "profile tags must be stable, isolated and safe in paths");
        foreach(string scheme in new[]{"","file","socks","socks4","http://","https ","http\n--bad"})
            Reject<ArgumentException>(()=>BrowserProxy.Custom(scheme,"proxy","8080"));
        foreach(string host in new[]{""," ",Private+"@host","u:"+Private+"@host","http://host","host:8080","host/",
            "host?x","host#x","host;direct://","host,other","host=other","host%20x","a\\b","proxy --bad",
            "p\"\t--bad","--no-sandbox","a\r\nb","a\0b","a..b",".host","a.-b","a-.b","host_1",new string('a',64),
            "127.1","0x7f000001","127.0.01.1","2130706433","999.0.0.1","[127.0.0.1]","[::1]:8080","[::1","::1]",
            "fe80::1%4","::geh","[::1]/","[::1]@host"})
            Reject<ArgumentException>(()=>BrowserProxy.Custom("http",host,"80"));
        foreach(string port in new[]{"","0","080","1.2","+80","-1","65536","999999","0x50","80:80","８０","80 ","80\n","80/"+Private})
            Reject<ArgumentException>(()=>BrowserProxy.Custom("https","localhost",port));

        string root=Path.Combine(temp,"browser-proxy-"+Guid.NewGuid().ToString("N"));
        string folder=Path.Combine(root,"PywelEditor"),file=Path.Combine(folder,"browser-proxy.json");
        bool enabled=false;
        int checks=0;
        BrowserProxy Read()=>BrowserProxy.Read(root,()=>{checks++;return enabled;});
        Check(!BrowserProxy.Configured(null,null)&&!BrowserProxy.Configured("  ","")&&!BrowserProxy.Configured("http=;https= ",null)&&
            BrowserProxy.Configured("http=proxy:80;https=proxy:443",null)&&
            BrowserProxy.Configured(null,"https://proxy.example/sample.pac"),"manual or PAC settings");
        Check(Read()==off,"default with no explicit proxy");
        enabled=true;
        Check(Read()==system&&checks==2&&!Directory.Exists(root),"automatic selection wrote a preference");
        Reject<IOException>(()=>BrowserProxy.Read(root,()=>throw new IOException(Private)));
        Reject<IOException>(()=>BrowserProxy.Read("relative-"+Private,()=>false));
        foreach(var option in options)
        {
            option.Save(root);
            enabled=option!=system;
            Check(Read()==option&&checks==2,"explicit preference changed with the system");
            using var saved=JsonDocument.Parse(File.ReadAllBytes(file));
            Check(saved.RootElement.EnumerateObject().Count()==2&&!File.ReadAllText(file).Contains(Private),
                "unexpected persisted data");
        }
        foreach(var invalid in new[]{new BrowserProxy("unknown"),new BrowserProxy("off",Private),
            new BrowserProxy("custom","http://"+Private+"@host:80"),new BrowserProxy("custom","http://host:80 --bad"),
            new BrowserProxy("custom","http://::1:80"),new BrowserProxy("custom","http://host:80/")})
        {
            Reject<ArgumentException>(()=>_ = invalid.Arguments);
            Reject<ArgumentException>(()=>_ = invalid.ProfileTag);
            Reject<ArgumentException>(()=>invalid.Save(root));
            Check(Read()==options[^1],"invalid selection replaced previous preference");
        }
        foreach(string broken in new[]{"","null","not json","{}",new string(' ',2049),"""{"mode":"direct"}""",
            """{"mode":"custom","server":"socks5://127.0.0.1:80;direct://"}""",
            """{"mode":"off","mode":"system"}""","""{"mode":"system","server":null}""",
            JsonSerializer.Serialize(new{mode="off",password=Private}),
            JsonSerializer.Serialize(new{mode="custom",server="https://name:"+Private+"@host:80"})})
        {
            File.WriteAllText(file,broken);
            Reject<IOException>(()=>Read());
            Check(checks==2&&File.ReadAllText(file)==broken,"silent fallback or overwrite of damaged preference");
        }
        http.Save(root);
        if(OperatingSystem.IsWindows())
        {
            using var blocked=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
            Reject<IOException>(()=>off.Save(root));
        }
        Check(Read()==http&&Directory.EnumerateFileSystemEntries(folder).Count()==1,"atomic replacement or cleanup");
        File.Delete(file);
        Directory.CreateDirectory(file);
        Reject<IOException>(()=>Read());
        Reject<IOException>(()=>system.Save(root));
        Directory.Delete(file);
        string target=Path.Combine(root,"original.json");
        File.WriteAllText(target,"""{"mode":"system","server":""}""");
        try {File.CreateSymbolicLink(file,target);}
        catch(Exception e) when(e is UnauthorizedAccessException or PlatformNotSupportedException||
            e is IOException&&(e.HResult&0xffff) is 1 or 50 or 1314){return;}
        try
        {
            Reject<IOException>(()=>Read());
            Reject<IOException>(()=>off.Save(root));
            Check(File.ReadAllText(target).Contains("system"),"redirected write");
        }
        finally {File.Delete(file);}
    }
}
