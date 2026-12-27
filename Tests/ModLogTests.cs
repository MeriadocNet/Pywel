using System.Text.Json;
using Pywel;

internal static class ModLogTests
{
    static void Check(bool ok,string message)
    {
        if(!ok)throw new InvalidOperationException("Mod logs · "+message);
    }
    public static void Run(string temp)
    {
        string home=Path.Combine(temp,"log-tests");
        string bin=Directory.CreateDirectory(Path.Combine(home,"bin64")).FullName;
        string library=Directory.CreateDirectory(Path.Combine(home,"mods")).FullName;
        var site=new DmmSite(home,library,"5.6.5");
        var now=DateTimeOffset.UtcNow;
        ModItem Row(string file,string name,string kind="asi",bool disabled=false)=>new()
        {
            Key="bin/"+file,Path=Path.Combine(bin,file),Name=name,Version="",Kind=kind,Disabled=disabled,
            Modified=now.AddDays(-1)
        };
        void Write(string file,string text,int minutes=0)
        {
            string path=Path.Combine(home,file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,text);
            File.SetLastWriteTimeUtc(path,now.AddMinutes(minutes).UtcDateTime);
        }
        const string ual="bin64/winmm.log", dmm="logs/activity.json", runtime="bin64/dmm/DmmRuntime.log";
        var plugin=Row("Custom.asi","Renamed");
        plugin.RegisteredName="Better Equip";
        plugin.DmmPlugin="original-pack.asi";
        plugin.Aliases=["Equip Classic","新版武器"];
        plugin.DmmSource=Path.Combine(library,"user-folder");
        var other=Row("Better.asi","Better");
        var disabled=Row("Old.asi.disabled","Old","asi",true);
        var manager=Row("DMM.exe","Definitive Mod Manager","manager");
        var loader=Row("winmm.dll","Ultimate ASI Loader","loader");
        var rt=Row("DmmRuntime.asi","DMM Runtime","runtime");
        var data=Row("mod.json","Weather Patch","data");
        data.DmmSource=Path.Combine(library,"weather");
        ModItem[] rows=[plugin,other,disabled,manager,loader,rt,data];
        string[] manifest=[
            $"file\tcharacter/kit/part.dds\t{plugin.DmmSource}\\0000\\kit\\a.dds",
            $"file\tui/icon.dds\t{plugin.DmmSource}/0001/ui/icon.dds",
            $"file\tcharacter/cloud/part.dds\t{data.DmmSource.Replace(@"\",@"\\")}/0000/part.dds",
            $"file\tcharacter/cloud/night cloud.dds\t{data.DmmSource}/0000/night cloud.dds",
            $"file\tcharacter/cloud/night.pab.sockets.xml\t{data.DmmSource}/0000/night.pab.sockets.xml"
        ];
        (string[] Logs,string[] Other) Scan()=>ModLogs.Analyze(bin,site,rows,manifest);

        Write(ual,"0.120 [12] early plugin Custom.asi: error 126\n"+
            "1.185 [12] plugin Custom.asi: loaded early, calling InitializeASI\n"+
            "1.187 [12] plugin Old.asi: error 126\n"+
            "1.189 [12] plugin load error: Unable to load Better.asi. Error: 193\n"+
            "1.195 [12] plugin load error: Unable to load Unknown.asi. Error: 126\n"+
            "1.200 [12] plugin Custom.asi: 0 errors");
        Write("logs/latest.log","unrelated error for Custom.asi");
        Write("logs/stderr.log","");
        Write(runtime,"[14:02:10.123] DmmRuntime 1.4.2\n[14:02:10.124] serve character/kit/part.dds");
        Write(dmm,JsonSerializer.Serialize(new[]{
            new{timestamp="10:10:10.000",level="info",message="DMM overlay not found, will be created on first mount"},
            new{timestamp="10:10:10.005",level="success",message="ASI enabled: Better"},
            new{timestamp="10:10:10.010",level="success",message="Mounted: Better Equip/user-folder"}
        }),1);
        var first=Scan();
        Check(first.Logs.Length==3 && first.Other.Length==1 && first.Other[0].Contains("Unknown"),"readable relevant logs only");
        Check(rt.Version=="1.4.2" && other.Error?.Contains("193")==true && other.ErrorLog=="winmm.log","UAL plugin failure and runtime version");
        Check(rows.Except([other]).All(x=>x.Error==null),"early retry, disabled mod, and unrelated manager");

        Write(ual,"Ultimate ASI Loader plugin Custom.asi: error 126");
        Write(dmm,JsonSerializer.Serialize(new[]{
            new{level="success",message="ASI enabled: Renamed"},
            new{level="error",message="DMM: Better Equip resources unavailable"}
        }),1);
        Scan();
        Check(plugin.ErrorLog=="activity.json" && other.Error==null && manager.Error==null && loader.Error==null,
            "DMM registered name and level beat partial name and loader");
        Write(dmm,JsonSerializer.Serialize(new[]{new{level="success",message="Mounted: Better Equip/path"}}),1);
        Scan();
        Check(plugin.ErrorLog=="winmm.log","mount success does not mask ASI failure");
        Write(ual,"[12] plugin Custom.asi: loaded");
        Write(dmm,JsonSerializer.Serialize(new[]{
            new{level="error",message="Equip Classic did not start"},
            new{level="success",message="ASI enabled: 新版武器"}
        }));
        Scan();
        Check(plugin.Error==null,"registered aliases group successive results");
        Write(dmm,JsonSerializer.Serialize(new[]{new{level="error",message="DMM.exe cannot load original-pack.asi"}}));
        Scan();
        Check(plugin.ErrorLog=="activity.json" && manager.Error==null,"DMM plugin filename survives local renaming");
        Write(ual,"plugin original-pack.asi: error 126");
        Write(dmm,JsonSerializer.Serialize(new[]{new{level="success",message="ASI enabled: original-pack"}}));
        Check(Scan().Other.Length==1 && plugin.Error==null,"unknown deployed ASI has no false library match");
        Write(ual,@"plugin C:\Missing\Custom.asi: loaded");
        Scan();
        Check(plugin.Error==null,"words in directory names are not failures");

        Write(runtime,"[12:00:01] failed to serve character/cloud/part.dds\n"+
            "[12:00:02] failed to serve character/kit/part.dds\n"+
            "[12:00:03] serve ui/icon.dds\n[12:00:04] serve character/cloud/part.dds");
        var resources=Scan();
        Check(plugin.Error?.Contains("character/kit/part.dds")==true && data.Error==null && resources.Other.Length==0,
            "manifest ownership, path-specific retry and same leaf");
        Write(runtime,"[12:00:05] cannot load character/cloud/night cloud.dds\n[12:00:06] serve character/kit/part.dds");
        Scan();
        Check(plugin.Error==null && data.ErrorLog=="DmmRuntime.log","manifest with mixed separators and spaces");
        Write(runtime,"[12:00:06] failed to serve character/cloud/night.pab.sockets.xml");
        Scan();
        Check(data.ErrorLog=="DmmRuntime.log","multi-dot resources");
        Write(runtime,"[12:00:07] serve character/cloud/night cloud.dds");
        Write(ual,"failed Custom.asi at C:\\Users\\Test User\\app key=mock_secret");
        Write(dmm,JsonSerializer.Serialize(new[]{new{level="error",message="unknown nxm://crimsondesert/mods/1/files/2?key=private&expires=123 other@example.test Authorization: Bearer topsecret"}}));
        var redacted=Scan();
        Check(plugin.Error!=null && !plugin.Error.Contains("Test User") && !plugin.Error.Contains("mock_secret") &&
            redacted.Other.Length==1 && !new[]{"private","nxm://","@","topsecret"}.Any(redacted.Other[0].Contains),
            "redact local usernames, URLs, emails and keys");
        Write(dmm,"[{\"level\":\"error\",\"message\":\"Custom.asi\",\"secret\":\"redacted\"");
        Write(ual,"plugin Custom.asi: error 126",-3000);
        var stale=Scan();
        Check(stale.Other.Length==0 && plugin.Error==null,"ignore malformed activity and logs older than plugin");
        Write(dmm,JsonSerializer.Serialize(new[]{new{level="error",timestamp=now.AddDays(-5).ToString("O"),message="Better Equip missing"}}));
        Write(ual,"2021-04-21T10:30:00Z Failed to load Custom.asi");
        Scan();
        Check(plugin.Error==null,"ignore old dated events even after the log is touched");

        Write(ual,"plugin Custom.asi: error 87");
        var twin=Row("plugins/Custom.asi","Second");
        var ambiguous=ModLogs.Analyze(bin,site,[..rows,twin],manifest);
        Check(ambiguous.Other.Length==1 && twin.Error==null && plugin.Error==null,"ambiguous filenames stay unassigned");
        Write(ual,$"plugin {twin.Path}: error 87");
        var paths=ModLogs.Analyze(bin,site,[..rows,twin],manifest);
        Check(paths.Other.Length==0 && twin.Error!=null && plugin.Error==null,"absolute plugin path takes precedence");
        Write(ual,"early plugin Extra Custom.asi: error 126");
        Check(Scan().Other.Length==1 && plugin.Error==null,"similar unknown filename cannot blame a substring");
        var longer=Row("Extra Custom.asi","Longer");
        var names=ModLogs.Analyze(bin,site,[..rows,longer],manifest);
        Check(names.Other.Length==0 && longer.Error!=null && plugin.Error==null,"exact plugin name including spaces");
        Write(ual,string.Join('\n',Enumerable.Range(1,16).Select(n=>$"error: absent{n}.asi")));
        var recent=Scan();
        Check(recent.Other.Length==12 && recent.Other[^1].Contains("absent16"),"recent unattributed errors, bounded");
    }
}
