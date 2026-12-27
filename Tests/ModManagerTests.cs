using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Pywel;

// Everything runs inside a temporary installation. No real game, browser, account or Internet access is required.
internal static class ModManagerTests
{
    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("MOD manager: "+why);
    }

    static T Reject<T>(Action action,string why) where T:Exception
    {
        try { action(); }
        catch(T error){ return error; }
        throw new InvalidOperationException("MOD manager: expected refusal for "+why);
    }

    static JsonElement Json(object obj)=>JsonSerializer.SerializeToElement(obj,new JsonSerializerOptions(JsonSerializerDefaults.Web));
    static byte[] Utf(string value)=>Encoding.UTF8.GetBytes(value);
    static byte[] Zip(params (string Path,byte[] Data)[] files)
    {
        using var stream=new MemoryStream();
        using(var archive=new ZipArchive(stream,ZipArchiveMode.Create,true))
            foreach(var (path,data) in files)
            {
                var entry=archive.CreateEntry(path);
                using var writer=entry.Open();
                writer.Write(data);
            }
        return stream.ToArray();
    }

    // Use the x64 runtime's own DLL as an inert PE fixture. It is never loaded as a plugin.
    static readonly byte[] V1=File.ReadAllBytes(typeof(Console).Assembly.Location);
    static readonly byte[] V2=[..V1,1];
    static bool Equal(string file,byte[] expected)=>File.Exists(file)&&File.ReadAllBytes(file).SequenceEqual(expected);
    static string Save(string file,byte[] contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file,contents);
        return file;
    }

    sealed class Sandbox : IDisposable
    {
        public readonly string Root,Bin,Mods,Tables;
        public readonly ModManager Manager;
        public readonly Server Http = new();
        public bool Playing,Editing;
        public string Package(string name,byte[] contents)=>Save(Path.Combine(Root,"input",name),contents);
        public Sandbox(string temp,string name)
        {
            Root=Path.Combine(temp,"mod manager",name);
            string home=Path.Combine(Root,"editor");
            string game=Path.Combine(Root,"游戏");
            Bin=Path.Combine(game,"bin64");
            var exe=Save(Path.Combine(Bin,"CrimsonDesert.exe"),Utf("test game"));
            Tables=Save(Path.Combine(game,"0008","0.pamt"),Utf("game-only"));
            File.SetLastWriteTimeUtc(Tables,new DateTime(2026,7,20,12,0,0,DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(exe,File.GetLastWriteTimeUtc(Tables));
            Save(Path.Combine(home,"pywel-assets.json"),JsonSerializer.SerializeToUtf8Bytes(LocalAssets.Profile.Inspect(game)));
            string dmm=Path.Combine(Root,"manager");
            Mods=Directory.CreateDirectory(Path.Combine(dmm,"mods")).FullName;
            Save(Path.Combine(dmm,"DMM.exe"),Utf("manager"));
            Manager=new(home,Path.Combine(Root,"local"),Http,()=>GameGuard.Running(exe)||Playing,
                new DmmSite(dmm,Mods,"1.0.0"),()=>Editing);
        }
        public void Dispose()
        {
            Manager.Dispose();
            Check(File.ReadAllText(Tables)=="game-only","game tables were touched");
            Check(!Directory.EnumerateDirectories(Root,"stage-*",SearchOption.AllDirectories).Any(),"staging not cleaned");
        }
    }

    public static async Task Run(string temp)
    {
        ArchiveSafety(temp);
        Transactions(temp);
        Library(temp);
        Ownership(temp);
        await SelectiveRestore(temp);
        await MultiplePlugins(temp);
        RollbackFailures(temp);
        await Network(temp);
        await AdultApproval(temp);
        await BatchFailures(temp);
        await Loader();
    }

    static void ArchiveSafety(string temp)
    {
        using var box=new Sandbox(temp,"archives");
        var mgr=box.Manager;
        foreach(string path in new[]{"../evil.asi","../upper/evil.asi","plugins/../evil.asi","/evil.asi","D:/evil.asi",
            "plugins/aux.asi","plugins/evil.asi:ads","plugins/evil.asi.","a//b.asi","foo\u202eexe.asi"})
            Reject<InvalidDataException>(()=>mgr.Import(box.Package("bad.zip",Zip((path,V1))),null,default),path);
        Reject<InvalidDataException>(()=>mgr.Import(box.Package("bad.zip",Zip(("One.asi",V1),("one.ASI",V2))),null,default),"case collision");
        Reject<InvalidDataException>(()=>mgr.Import(box.Package("multi.zip",Zip(("One.asi",V1),("Two.asi",V2))),null,default),"ambiguous variants");
        Reject<InvalidDataException>(()=>mgr.Import(box.Package("bad.asi",Utf("not PE")),null,default),"invalid PE");
        Reject<InvalidDataException>(()=>mgr.Import(box.Package("other.zip",Zip(("plugins/One.asi",V1),("setup.exe",V1))),null,default),"installer");
        Reject<InvalidDataException>(()=>mgr.Import(box.Package("game.zip",Zip(("0008/0.pamt",Utf("modified")))),null,default),"game archive");
        Reject<InvalidDataException>(()=>mgr.Import(box.Package("dll.zip",Zip(("bin64/dinput8.dll",V1))),null,default),"proxy DLL");
        Reject<OperationCanceledException>(()=>mgr.Import(box.Package("stop.asi",V1),null,new CancellationToken(true)),"cancelled unpack");
        Check(!Directory.EnumerateFiles(box.Bin,"*.asi",SearchOption.AllDirectories).Any(),"invalid import altered game");

        // Generated for this test from a single synthetic UTF-8 file named patch.json,
        // exactly {"version":1} with no newline. No game, mod or account data is embedded.
        // Created once with "7z a -t7z -mtm=off fixture.7z patch.json" and
        // "rar a -idq -cfg- -ep -tsm- fixture.rar patch.json". Neither tool is needed to run the tests.
        foreach(var (extension,bytes) in new[]{
            ("7z","N3q8ryccAATqf6AJEQAAAAAAAABSAAAAAAAAALMCJsQBAAx7InZlcnNpb24iOjF9AAEEBgABCREABwsBAAEhIQEADA0ACAoBM5owcQAABQEZDAAAAAAAAAAAAAAAABEXAHAAYQB0AGMAaAAuAGoAcwBvAG4AAAAZABUGAQAgAAAAAAA="),
            ("rar","UmFyIRoHAQAzkrXlCgEFBgAFAQGAgAC1yJmfGgICjQAEjQAgM5owcYAAAApwYXRjaC5qc29ueyJ2ZXJzaW9uIjoxfR13VlEDBQQA")})
        {
            var assets=ModArchive.Extract(box.Package("sample."+extension,Convert.FromBase64String(bytes)),Path.Combine(box.Root,extension),default);
            Check(assets is [{Name:"patch.json"}]&&File.ReadAllText(assets[0].Temp)=="{\"version\":1}",extension+" extraction");
        }
    }

    static void Transactions(string temp)
    {
        using var box=new Sandbox(temp,"transactions");
        var mgr=box.Manager;
        var path=Path.Combine(box.Bin,"plugins","风.asi");
        var ini=Path.ChangeExtension(path,".ini");
        var data=Path.Combine(box.Bin,"plugins","风","items.dat");
        string Package(byte[] plugin,string contents)=>box.Package("demo.zip",Zip(
            ("Demo/bin64/plugins/风.asi",plugin),("Demo/bin64/plugins/风.ini",Utf("default")),
            ("Demo/bin64/plugins/风/items.dat",Utf(contents)),("README.txt",Utf("read me"))));
        var preview=mgr.Import(Package(V1,"one"),null,default);
        Check(preview.Native&&preview.Count==3&&preview.Replacing==0&&!File.Exists(path),"uncommitted preview");
        mgr.CancelPlan();
        Reject<IOException>(()=>mgr.Commit(preview.Ticket),"cancelled preview");
        preview=mgr.Import(Package(V1,"one"),null,default);
        Reject<IOException>(()=>mgr.Commit("stale-ticket"),"invalid ticket");
        box.Playing=true;
        Reject<IOException>(()=>mgr.Commit(preview.Ticket),"game running");
        box.Playing=false;
        Check(!File.Exists(path),"game was modified after rejection");
        preview=mgr.Import(Package(V1,"one"),null,default);
        Reject<OperationCanceledException>(()=>mgr.Updates(null,false,new CancellationToken(true),_=>{})
            .GetAwaiter().GetResult(),"cancelling read-only checks");
        var item=mgr.Commit(preview.Ticket).Items.Single(m=>m.Kind=="asi");
        Check(item.Managed&&Equal(path,V1)&&File.ReadAllText(ini)=="default"&&File.ReadAllText(data)=="one","initial deployment");
        Reject<IOException>(()=>mgr.Import(Package(V2,"two"),null,default),"implicit replacement");
        Reject<IOException>(()=>mgr.Toggle(item.Key,true,"wrong"),"changed file");
        box.Playing=true;
        Reject<IOException>(()=>mgr.Toggle(item.Key,true,item.Digest),"toggle while game running");
        box.Playing=false;
        Save(path+".disabled",V2);
        Check(mgr.Inspect().Items.Single(m=>m.Key==item.Key).Conflict,"active/disabled collision");
        Reject<IOException>(()=>mgr.Toggle(item.Key,true,item.Digest),"disabled file overwrite");
        File.Delete(path+".disabled");
        File.WriteAllText(ini,"my settings");
        item=mgr.Toggle(item.Key,true,item.Digest).Items.Single(m=>m.Kind=="asi");
        var disabled=path+".disabled";
        Check(item.Disabled&&!File.Exists(path)&&Equal(disabled,V1),"append .disabled to extension");
        preview=mgr.Import(Package(V2,"two"),item.Key,default);
        Check(preview.Count==2&&preview.Replacing==2&&preview.Files.Any(f=>f.Key.EndsWith(".asi.disabled")),"disabled update preview");
        Save(path,V1);
        Reject<IOException>(()=>mgr.Commit(preview.Ticket),"active copy created after preview");
        File.Delete(path);
        preview=mgr.Import(Package(V2,"two"),item.Key,default);
        // Lock the second target so that an interrupted multi-file deployment must reverse earlier writes.
        using(var held=File.Open(data,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            try { mgr.Commit(preview.Ticket); throw new InvalidOperationException("Updated a locked asset"); }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { }
        }
        Check(Equal(disabled,V1)&&File.ReadAllText(data)=="one","rollback after partial deployment");
        preview=mgr.Import(Package(V2,"two"),item.Key,default);
        Save(disabled,[..V2,2]);
        Reject<IOException>(()=>mgr.Commit(preview.Ticket),"file changed after preview");
        Check(mgr.Inspect().Items.Single(m=>m.Kind=="asi").Conflict,"third-party edit was not detected");
        Save(disabled,V1);
        item=mgr.Commit(mgr.Import(Package(V2,"two"),item.Key,default).Ticket).Items.Single(m=>m.Kind=="asi");
        Check(item.Disabled&&Equal(disabled,V2)&&!File.Exists(path)&&File.ReadAllText(ini)=="my settings"&&File.ReadAllText(data)=="two","preserve disabled state and INI");
        Check(mgr.HasBackup,"missing restore point");
        Save(disabled,V1);
        Reject<IOException>(()=>mgr.RestorePlan(),"restore over a changed mod");
        Save(disabled,V2);
        item=mgr.Commit(mgr.RestorePlan().Ticket).Items.Single(m=>m.Kind=="asi");
        Check(item.Disabled&&Equal(disabled,V1)&&File.ReadAllText(ini)=="my settings"&&File.ReadAllText(data)=="one","restore previous installation");
        mgr.Toggle(item.Key,false,item.Digest);
        Check(Equal(path,V1)&&!File.Exists(disabled),"enable restored plugin");
        preview=mgr.Import(box.Package("Single.asi",V1),null,default);
        mgr.Commit(preview.Ticket);
        mgr.Commit(mgr.RestorePlan().Ticket);
        Check(!File.Exists(Path.Combine(box.Bin,"Single.asi"))&&Equal(path,V1),"undo a new install");
    }

    static void Library(string temp)
    {
        using var box=new Sandbox(temp,"library");
        var mgr=box.Manager;
        var primary=Save(Path.Combine(box.Bin,"Mirror.asi"),V1);
        var source=Save(Path.Combine(box.Mods,"copy","Mirror.asi"),V1);
        Save(Path.Combine(box.Mods,"copy","mod.json"),Utf("{\"modinfo\":{\"title\":\"DMM fixture\"}}"));
        var mirror=mgr.Inspect().Items.Single(m=>m.Kind=="asi");
        Check(mirror.DmmSource!=null,"DMM mirror");
        box.Editing=true;
        Reject<IOException>(()=>mgr.Toggle(mirror.Key,true,mirror.Digest),"DMM running");
        box.Editing=false;
        mgr.Toggle(mirror.Key,true,mirror.Digest);
        Check(Equal(primary+".disabled",V1)&&Equal(source+".disabled",V1)&&!File.Exists(source),"mirror disabled");
        mgr.Toggle(mirror.Key,false,mirror.Digest);
        Check(Equal(primary,V1)&&Equal(source,V1),"mirror enabled");
        File.Move(source,source+".disabled");
        mgr.Toggle(mirror.Key,true,mirror.Digest);
        mgr.Toggle(mirror.Key,false,mirror.Digest);
        Check(Equal(primary,V1)&&Equal(source+".disabled",V1)&&!File.Exists(source),"independently disabled library copy");
        mgr.Commit(mgr.Import(box.Package("Mirror.asi",V2),mirror.Key,default).Ticket);
        Check(Equal(primary,V2)&&Equal(source+".disabled",V2)&&!File.Exists(source),"preserve disabled mirror on update");
        string Package(int v)=>box.Package("Custom.zip",Zip(("patch.json",Utf("{\"version\":"+v+"}")),("0008/models/hat.dds",[(byte)v])));
        var preview=mgr.Import(Package(1),null,default);
        Check(preview.Library&&!preview.Native&&preview.Files.All(f=>f.Key.StartsWith("lib/")),"DMM data written into game directories");
        var item=mgr.Commit(preview.Ticket).Items.Single(m=>m.Kind=="data");
        var registration=File.ReadAllText(item.Path);
        var patch=Path.Combine(item.DmmSource!,"patch.json");
        mgr.Toggle(item.Key,true,item.Digest);
        Check(File.Exists(item.Path+".disabled")&&File.Exists(patch+".disabled")&&!File.Exists(patch),"disable DMM data");
        mgr.Commit(mgr.Import(Package(2),item.Key,default).Ticket);
        Check(!File.Exists(patch)&&File.ReadAllText(patch+".disabled")=="{\"version\":2}","disabled DMM patch reactivated on update");
        mgr.Toggle(item.Key,false,mgr.Inspect().Items.Single(m=>m.Kind=="data").Digest);
        Check(File.Exists(patch)&&!File.Exists(patch+".disabled")&&File.ReadAllText(item.Path)==registration,"enable DMM patch and keep registration");
        var resource=Path.Combine(item.DmmSource!,"0008/models/hat.dds");
        Save(resource,[77]);
        Reject<IOException>(()=>mgr.Import(Package(3),item.Key,default),"locally modified managed asset");
        Check(Equal(resource,[77]),"user asset edited on failed update");
    }

    static void Ownership(string temp)
    {
        using var box=new Sandbox(temp,"ownership");
        var mgr=box.Manager;
        var scan=mgr.Inspect();
        var manager=scan.Items.Single(m=>m.Kind=="manager");
        Check(!manager.CanToggle&&mgr.Counterpart(manager.Key,scan.Dmm)==null,"DMM.exe must not resolve an .exe.disabled path");
        Check(mgr.Counterpart("bin/Other.asi",scan.Dmm)==Path.Combine(box.Bin,"Other.asi.disabled"),"ASI counterpart");
        Reject<IOException>(()=>mgr.Toggle(manager.Key,true,manager.Digest),"manager toggle");

        var dir=Path.Combine(box.Mods,"third-party");
        var metadata=Save(Path.Combine(dir,"mod.json"),Utf("""{"modinfo":{"title":"Sample"}}"""));
        var ini=Save(Path.Combine(dir,"user.ini"),Utf("custom"));
        var patch=Save(Path.Combine(dir,"addon.json"),Utf("{}"));
        var item=mgr.Inspect().Items.Single(m=>m.Kind=="data");
        string Archive(string value)=>box.Package("Update.zip",Zip(
            ("mod.json",Utf("""{"modinfo":{"title":"Updated"}}""")),("user.ini",Utf("factory")),("addon.json",Utf(value))));
        Reject<IOException>(()=>mgr.Import(Archive("[]"),item.Key,default),"overwriting an unregistered DMM file");
        mgr.Commit(mgr.Import(Archive("{}"),item.Key,default).Ticket);
        Check(File.ReadAllText(metadata).Contains("Updated")&&File.ReadAllText(ini)=="custom","explicit main target or preserving existing settings");
        Reject<IOException>(()=>mgr.Import(Archive("[]"),item.Key,default),"claiming an unrelated equal file");
        Check(File.ReadAllText(patch)=="{}","changed unrelated data");

        // These disabled entries pre-date the manager. A missing pause list is never blanket permission.
        string other=Path.Combine(box.Mods,"paused");
        var main=Save(Path.Combine(other,"mod.json.disabled"),Utf("""{"modinfo":{"title":"Paused"}}"""));
        var optional=Save(Path.Combine(other,"optional.asi.disabled"),V1);
        var setting=Save(Path.Combine(other,"extra.json.disabled"),Utf("{}"));
        var paused=mgr.Inspect().Items.Single(m=>m.Path==main);
        string update=box.Package("new.zip",Zip(("extra.json",Utf("{}")),("fresh.json",Utf("[]"))));
        var result=mgr.Commit(mgr.Import(update,paused.Key,default).Ticket).Items.Single(m=>m.Key==paused.Key);
        mgr.Toggle(result.Key,false,result.Digest);
        Check(File.Exists(Path.Combine(other,"fresh.json"))&&File.Exists(setting)&&File.Exists(optional),"optional files enabled by disabled update");
        var legacy=Save(Path.Combine(box.Mods,"legacy","mod.json.disabled"),Utf("""{"modinfo":{"title":"Legacy"}}"""));
        var old=Save(Path.Combine(box.Mods,"legacy","old.json.disabled"),Utf("{}"));
        var legacyMod=mgr.Inspect().Items.Single(m=>m.Path==legacy);
        mgr.Toggle(legacyMod.Key,false,legacyMod.Digest);
        Check(File.Exists(old),"enabled unrelated data without a pause list");
    }

    static async Task SelectiveRestore(string temp)
    {
        using var box=new Sandbox(temp,"selective-restore");
        var mgr=box.Manager;
        string other=Path.Combine(box.Mods,"other");
        Save(Path.Combine(other,"mod.json"),Utf("""{"modinfo":{"title":"Other"}}"""));
        var patch=Save(Path.Combine(other,"active.json"),Utf("{}"));
        var inactive=Save(Path.Combine(other,"inactive.json.disabled"),Utf("{}"));
        var item=mgr.Commit(mgr.Import(box.Package("Added.asi",V1),null,default).Ticket).Items.Single(m=>m.Kind=="data");
        await mgr.Bind(item.Key,42,default);
        mgr.Toggle(item.Key,true,item.Digest);
        var restored=mgr.Commit(mgr.RestorePlan().Ticket);
        Check(restored.Items.Single(m=>m.Key==item.Key) is {NexusId:42,Disabled:true}&&!File.Exists(Path.Combine(box.Bin,"Added.asi")),
            "restore lost subsequent association");
        mgr.Toggle(item.Key,false,item.Digest);
        Check(File.Exists(patch)&&File.Exists(inactive),"restore lost subsequent independent pause state");
        await mgr.Bind(item.Key,0,default);
        restored=mgr.Commit(mgr.RestorePlan().Ticket);
        Check(restored.Items.Single(m=>m.Key==item.Key) is {NexusId:0,SkipMatch:true}&&Equal(Path.Combine(box.Bin,"Added.asi"),V1),
            "redo lost subsequent unlink");
    }

    static async Task MultiplePlugins(string temp)
    {
        using var box=new Sandbox(temp,"multiple-plugins");
        var mgr=box.Manager;
        var dir=Path.Combine(box.Mods,"multi");
        Save(Path.Combine(dir,"mod.json"),Utf("""{"modinfo":{"title":"Bundle","nexus_id":42}}"""));
        var game=Save(Path.Combine(box.Bin,"Local.asi"),V1);
        var first=Save(Path.Combine(dir,"First.asi"),V1);
        var other=Save(Path.Combine(dir,"Other.asi"),V2);
        var item=mgr.Inspect().Items.Single(m=>m.Kind=="asi");
        Check(item is {NexusId:42,MultiplePlugins:true,DmmPlugin:"First.asi"},"multi-plugin registration");
        await mgr.Nexus.Connect(Key,default);
        Reject<IOException>(()=>mgr.PrepareFile(42,Group,201,null,item.Key,default,_=>{}).GetAwaiter().GetResult(),
            "same Nexus ID for multiple differently named plugins");
        byte[] next=[..V1,5];
        mgr.Commit(mgr.Import(box.Package("First.asi",next),item.Key,default).Ticket);
        Check(Equal(game,next)&&Equal(first,next)&&Equal(other,V2),"explicit DMM plugin update modified its neighbor");
    }

    static void RollbackFailures(string temp)
    {
        using var box=new Sandbox(temp,"rollback-errors");
        var mgr=box.Manager;
        var current=mgr.Commit(mgr.Import(box.Package("Before.asi",V1),null,default).Ticket).Items.Single(m=>m.Kind=="asi");
        var last=Directory.EnumerateFiles(box.Root,"last.json",SearchOption.AllDirectories).Single();
        var record=Path.Combine(Path.GetDirectoryName(last)!,"library.json");
        var original=File.ReadAllBytes(record);
        var preview=mgr.Import(box.Package("Before.asi",V2),current.Key,default);
        using(var held=File.Open(last,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            try { mgr.Commit(preview.Ticket); throw new InvalidOperationException("Replaced a locked undo manifest"); }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { }
        }
        Check(Equal(current.Path,V1)&&Equal(record,original),"rolled back files and registry after metadata failure");
        var pending=new ModManager.Rollback();
        var order=new List<int>();
        pending.Add("first",()=>order.Add(1));
        pending.Add("second",()=>{order.Add(2);throw new IOException("locked");});
        pending.Add("third",()=>order.Add(3));
        var error=Reject<IOException>(()=>pending.Run(new IOException("write failed"),last),"incomplete rollback");
        Check(order.SequenceEqual([3,2,1])&&error.Message.Contains(last)&&error.Message.Contains("second")&&
            error.InnerException is AggregateException{InnerExceptions.Count:2},"rollback stopped after the first error or omitted recovery path");
    }

    const string Key="offline-fixture-key";
    const string Signed="mock-file-nonce";
    const string Group="91000000000000012";
    static HttpResponseMessage Response(object model)=>new(HttpStatusCode.OK){Content=JsonContent.Create(model)};

    sealed class Server : HttpMessageHandler
    {
        public int Generation=1,Downloads,Requests;
        public bool SignedOnly,Redirect,Truncated,Rejected,Adult;
        public Func<Uri,HttpResponseMessage>? Batch;
        public CancellationTokenSource? Cancel;
        public string Query="";
        public byte[] Archive=>Zip(("bin64/Demo.asi",Generation==1?V1:V2),("bin64/Demo.ini",Utf("default")));
        public int Number=>200+Generation;
        public object Release()=>new{
            file=new{id=Group}, game_scoped_id=Number, name="Demo", version=Generation+".0",category="main",
            is_primary=true, supports_mod_managers=true,security_scan_status="cleared",size_in_bytes=Archive.Length,
            uploaded_at=Generation==1?"2026-06-01T12:00:00Z":"2026-08-01T12:00:00Z"
        };
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Requests++;
            var u=request.RequestUri!;
            Check(u.Scheme=="https"&&!u.AbsoluteUri.Contains(Key),"unsafe request");
            if(Batch!=null)return Batch(u);
            if(u.Host=="mirror.nexus-cdn.com")
            {
                Downloads++;
                Check(!request.Headers.Contains("apikey")&&!request.Headers.Contains("Cookie")&&request.Headers.Authorization==null
                    &&!u.AbsoluteUri.Contains(Signed),"API credentials reached CDN");
                Cancel?.Cancel();
                token.ThrowIfCancellationRequested();
                if(Redirect)return new HttpResponseMessage(HttpStatusCode.Redirect){Headers={Location=new Uri("https://untrusted.invalid/")}};
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(Truncated?Archive[..40]:Archive)};
            }
            Check(u.Host=="api.nexusmods.com","unexpected host "+u.Host);
            if(u.AbsolutePath=="/v3/mods/search")
            {
                Check(request.Method==HttpMethod.Post,"search method");
                using var doc=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
                var query=doc.RootElement;
                Check(query.GetProperty("filters").GetProperty("games")[0].GetString()=="crimsondesert","unscoped search");
                return Response(new{data=new{mods=new[]{
                    new{id="123",game_scoped_id=42,name="Demo",game=new{domain_name="crimsondesert"}},
                    new{id="345",game_scoped_id=43,name="Demo",game=new{domain_name="other"}}}},meta=new{total_count=51}});
            }
            var key=request.Headers.TryGetValues("apikey",out var values)?values.Single():"";
            if(u.AbsolutePath=="/v1/users/validate.json")
                return key==Key?Response(new{name="Offline",is_premium=true}):new(HttpStatusCode.Unauthorized);
            if(u.AbsolutePath=="/v3/games/crimsondesert/mods/42")
                return Response(new{data=new{id="123",game_scoped_id=42,name="Demo",version=Generation+".0",status="published",adult_content=Adult,
                    main_file_version=new{id="701",game_scoped_id=Number,supports_mod_managers=true}}});
            Check(key==Key,"missing Nexus API key");
            if(Adult&&u.AbsolutePath=="/v3/content-settings")
                return Response(new{data=new{adult=true,blur_adult_images=true}});
            if(u.AbsolutePath=="/v3/mods/123/files")
                return Response(new{data=new{mod_files=new[]{new{id=Group,name="Default",is_active=true},new{id="2",name="Hidden",is_active=false}}}});
            if(u.AbsolutePath=="/v3/mod-files/"+Group+"/versions")
                return Response(new{data=new{versions=new[]{Release()}}});
            if(u.AbsolutePath=="/v3/mod-file-versions/701")return Response(new{data=Release()});
            if(u.AbsolutePath==$"/v3/games/crimsondesert/mod-file-versions/{Number}/download-link")
            {
                Query=u.Query;
                if(Rejected||SignedOnly&&!Query.Contains(Signed))return new(HttpStatusCode.Forbidden);
                return Response(new{data=new{links=new[]{new{url="http://bad.invalid"},new{url="https://mirror.nexus-cdn.com/zip"}}}});
            }
            if(u.AbsolutePath=="/v3/games/crimsondesert/mods/"+NexusClient.DmmId)return new(HttpStatusCode.NotFound);
            throw new Exception("Unexpected request "+u.AbsolutePath);
        }
    }

    static async Task AdultApproval(string temp)
    {
        using var box=new Sandbox(temp,"adult-approval");
        var mgr=box.Manager;
        var client=mgr.Nexus;
        var server=box.Http;
        server.Adult=true;
        var account=await client.Connect(Key,default);
        string installed=Path.Combine(box.Bin,"Demo.asi");
        bool NoStage()=>!Directory.EnumerateDirectories(box.Root,"stage-*",SearchOption.AllDirectories).Any();
        Task<ModManager.Reservation> Prepare()=>mgr.PrepareFile(42,Group,201,null,null,default,_=>{});
        int prompts=0;
        bool allow=false;
        client.AdultPrompt=(id,ct)=>{
            Check(id==42&&!ct.IsCancellationRequested,"wrong adult prompt target");
            prompts++;
            // A checked box on a cancelled dialog must never grant future approval.
            return Task.FromResult((allow,!allow));
        };
        int before=server.Requests;
        Reject<NexusClient.AdultNotConfirmed>(()=>mgr.Files(42,"",default).GetAwaiter().GetResult(),"file list before confirmation");
        Reject<NexusClient.AdultNotConfirmed>(()=>Prepare().GetAwaiter().GetResult(),"direct download before confirmation");
        Check(prompts==2&&client.LockedAdult(42)&&!client.RememberAdult&&server.Requests==before+1&&
            server.Downloads==0&&NoStage()&&!mgr.HasBackup&&!File.Exists(installed),"decline exposed files or staged an install");

        allow=true;
        var files=Json(await mgr.Files(42,Group,default));
        Check(prompts==3&&files.GetProperty("versions")[0].GetProperty("fileId").GetInt64()==201,
            "same account could not reopen the declined mod");
        var cancelled=await Prepare();
        mgr.CancelPlan();
        Reject<IOException>(()=>mgr.Commit(cancelled.Ticket),"cancelled install ticket");
        Check(NoStage()&&!File.Exists(installed)&&!mgr.HasBackup,"cancelled adult install left a plan");
        var revoked=await Prepare();
        mgr.RestoreAdultWarning();
        Reject<IOException>(()=>mgr.Commit(revoked.Ticket),"install ticket after warning reset");
        Check(client.LockedAdult(42)&&NoStage()&&!File.Exists(installed),"warning reset retained staged access");

        var plan=await Prepare();
        var item=mgr.Commit(plan.Ticket).Items.Single(m=>m.NexusId==42);
        Check(prompts==4&&Equal(installed,V1)&&NoStage(),"confirmed adult install");
        server.Generation=2;
        mgr.RestoreAdultWarning();
        allow=false;
        before=server.Requests;
        var denied=Json(await mgr.Updates(item.Key,true,default,_=>{}));
        Check(denied.GetProperty("updates")[0].GetProperty("status").GetString()=="manual"&&
            denied.GetProperty("preview").ValueKind==JsonValueKind.Null&&server.Requests==before&&
            NoStage()&&Equal(installed,V1),"declined update downloaded files or retained a plan");
        // Cancellation while the native dialog is open takes priority over a late positive reply.
        using(var stop=new CancellationTokenSource())
        {
            var prompt=client.AdultPrompt;
            client.AdultPrompt=(id,_)=>{stop.Cancel();return Task.FromResult((true,true));};
            Reject<OperationCanceledException>(()=>mgr.Updates(item.Key,true,stop.Token,_=>{}).GetAwaiter().GetResult(),
                "cancelling an adult warning during update");
            Check(client.LockedAdult(42)&&!client.RememberAdult&&server.Requests==before&&NoStage()&&
                Equal(installed,V1),"cancelled warning granted access or left staged files");
            client.AdultPrompt=prompt;
        }
        allow=true;
        var update=Json(await mgr.Updates(item.Key,true,default,_=>{}));
        mgr.Commit(update.GetProperty("preview").GetProperty("ticket").GetString()!);
        Check(prompts==6&&ReferenceEquals(client.User,account)&&!client.RememberAdult&&
            Equal(installed,V2)&&NoStage(),"confirmed retry failed or changed the account preference");

        // A clean client has neither a search cache nor a previous per-item approval.
        using var offline=new ModManager(Path.Combine(box.Root,"editor"),Path.Combine(box.Root,"local"),
            new Server(),()=>false,new DmmSite(Path.Combine(box.Root,"manager"),box.Mods,"1.0.0"),()=>false);
        var hidden=offline.ForDisplay(offline.Inspect()).Items.Single(m=>m.NexusId==42);
        Check(hidden.Adult&&hidden.Locked&&hidden.Name=="Nexus Mods · #42"&&hidden.RegisteredName==null&&
            offline.Nexus.LockedAdult(42),"saved classification or title protection was lost on restart");
        Reject<NexusClient.AdultNotConfirmed>(()=>offline.Import(box.Package("Demo.asi",V1),hidden.Key,default),
            "unapproved local replacement");
        int attempts=0;
        offline.Nexus.AdultPrompt=(_,_)=>{attempts++;return Task.FromResult((false,false));};
        Reject<NexusClient.AdultNotConfirmed>(()=>offline.ReviewRestore(default).GetAwaiter().GetResult(),
            "unapproved restore preview");
        Check(attempts==1&&NoStage()&&Equal(installed,V2),"declined restore kept staged changes or changed installed files");
        var inactive=offline.Toggle(hidden.Key,true,hidden.Digest).Items.Single(m=>m.NexusId==42);
        Reject<NexusClient.AdultNotConfirmed>(()=>offline.Toggle(inactive.Key,false,inactive.Digest),
            "unapproved reactivation");
        offline.Nexus.AdultPrompt=(_,_)=>Task.FromResult((true,false));
        Check(await offline.Nexus.ConfirmKnownAdult(42,default),"local confirmation");
        var active=offline.ForDisplay(offline.Toggle(inactive.Key,false,inactive.Digest)).Items.Single(m=>m.NexusId==42);
        Check(active.Adult&&!active.Locked&&!active.Disabled&&active.Name==item.Name&&Equal(installed,V2),"confirmed local title and activation");
        var restore=await offline.ReviewRestore(default);
        offline.Nexus.Forget();
        Reject<NexusClient.AdultNotConfirmed>(()=>offline.Commit(restore.Ticket),"stale authorization on commit");
        offline.CancelPlan();
        Check(NoStage()&&Equal(installed,V2),"revoked commit left a stage or changed files");
    }

    enum BatchEvent { Unauthorized,TooManyRequests,Forbidden,Timeout,Cancel,AdultDeclined }
    static async Task BatchFailures(string temp)
    {
        foreach(var fault in Enum.GetValues<BatchEvent>())
        {
            using var box=new Sandbox(temp,"batch-"+fault);
            using var stop=new CancellationTokenSource();
            var mgr=box.Manager;
            await mgr.Nexus.Connect(Key,stop.Token);
            var requests=new List<string>();
            var prompts=new List<int>();
            var versionRequests=new List<string>();
            mgr.Nexus.AdultPrompt=(id,_)=>{prompts.Add(id);return Task.FromResult((false,false));};
            var replies=new Dictionary<string,Func<HttpResponseMessage>>();
            const string game="/v3/games/crimsondesert";
            replies[game+"/mods/"+NexusClient.DmmId]=()=>Response(new{data=new{
                id="1033",game_scoped_id=NexusClient.DmmId,name="DMM",version="1.0",status="published"}});
            foreach(var letter in "ABC")
            {
                // Three distinct registered mods. A stages successfully, B fails, C runs only on local failures.
                string name=letter.ToString();
                int id=letter,version=100+id,file=200+id;
                byte[] old=[..V1,(byte)letter], next=[..V2,(byte)letter];
                Save(Path.Combine(box.Bin,name+".asi"),old);
                Save(Path.Combine(box.Mods,name,name+".asi"),old);
                Save(Path.Combine(box.Mods,name,"mod.json"),JsonSerializer.SerializeToUtf8Bytes(
                    new{modinfo=new{title=name,version="1.0",nexus_id=id}}));
                byte[] zip=Zip((name+".asi",next));
                replies[game+"/mods/"+id]=()=>
                {
                    requests.Add(name);
                    if(name=="B"&&fault==BatchEvent.Unauthorized)return new(HttpStatusCode.Unauthorized);
                    return Response(new{data=new{id=1000+id,game_scoped_id=id,name,version="2.0",status="published",
                        adult_content=name=="B"&&fault==BatchEvent.AdultDeclined,
                        main_file_version=new{id=version,game_scoped_id=file,supports_mod_managers=true,count=1,is_primary=true}}});
                };
                replies["/v3/mod-file-versions/"+version]=()=>{
                    versionRequests.Add(name);
                    return Response(new{data=new{file=new{id=300+id},game_scoped_id=file,
                        name,version="2.0",category="main",is_primary=true,supports_mod_managers=true,security_scan_status="cleared",
                        size_in_bytes=zip.Length,uploaded_at="2026-08-01T12:00:00Z"}});
                };
                replies[game+"/mod-file-versions/"+file+"/download-link"]=()=>
                    name=="B"&&fault==BatchEvent.TooManyRequests?new(HttpStatusCode.TooManyRequests):
                    Response(new{data=new{links=new[]{new{url="https://mirror.nexus-cdn.com/"+name}}}});
                replies["/"+name]=()=>
                {
                    if(name=="B")
                    {
                        if(fault==BatchEvent.Forbidden)return new(HttpStatusCode.Forbidden);
                        if(fault==BatchEvent.Timeout)throw new OperationCanceledException("Request timeout");
                        if(fault==BatchEvent.Cancel){stop.Cancel();stop.Token.ThrowIfCancellationRequested();}
                    }
                    return new(HttpStatusCode.OK){Content=new ByteArrayContent(zip)};
                };
            }
            if(fault==BatchEvent.AdultDeclined)
            {
                byte[] variant=[..V1,80,81];
                Save(Path.Combine(box.Bin,"B2.asi"),variant);
                Save(Path.Combine(box.Mods,"B2","B2.asi"),variant);
                Save(Path.Combine(box.Mods,"B2","mod.json"),JsonSerializer.SerializeToUtf8Bytes(
                    new{modinfo=new{title="B2",version="1.0",nexus_id=(int)'B'}}));
            }
            box.Http.Batch=uri=>replies[uri.AbsolutePath]();
            if(fault==BatchEvent.Cancel)
            {
                Reject<OperationCanceledException>(()=>mgr.Updates(null,true,stop.Token,_=>{}).GetAwaiter().GetResult(),"cancel batch");
                Check(!mgr.HasBackup&&requests.SequenceEqual(["A","B"])&&
                    !Directory.EnumerateDirectories(box.Root,"stage-*",SearchOption.AllDirectories).Any(),"abandoned partial batch");
                continue;
            }
            var progress=new List<ModManager.Progress>();
            var output=Json(await mgr.Updates(null,true,stop.Token,progress.Add));
            bool proceed=fault is BatchEvent.Timeout or BatchEvent.Forbidden or BatchEvent.AdultDeclined;
            if(fault==BatchEvent.AdultDeclined)
                Check(prompts.SequenceEqual([(int)'B'])&&versionRequests.SequenceEqual(["A","C"]),
                    "declined project reached file selection or blocked ordinary updates");
            Check(progress.Count(p=>p.Bytes>0&&p.Mode=="single"&&p.Total==p.Bytes)==(proceed?2:1),"batch transfer mode");
            Check(string.Concat(requests)==(proceed?"ABC":"AB"),"unexpected follow-up request for "+fault);
            var states=output.GetProperty("updates").EnumerateArray().ToDictionary(row=>row.GetProperty("key").GetString()!,
                row=>row.GetProperty("status").GetString());
            string expected=fault switch {BatchEvent.Unauthorized=>"login",BatchEvent.Forbidden or BatchEvent.AdultDeclined=>"manual",_=>"error"};
            if(fault==BatchEvent.AdultDeclined)Check(states["bin/B2.asi"]=="manual","second variant prompted or installed");
            Check(states["bin/A.asi"]=="available"&&states["bin/B.asi"]==expected&&states["bin/C.asi"]==(proceed?"available":expected),
                "wrong update statuses for "+fault);
            var preview=output.GetProperty("preview");
            Check(preview.GetProperty("count").GetInt32()==(proceed?4:2),"lost staged files for "+fault);
            mgr.Commit(preview.GetProperty("ticket").GetString()!);
            foreach(var letter in "ABC")
            {
                var installed=letter=='A'||letter=='C'&&proceed?V2:V1;
                byte[] expectedFile=[..installed,(byte)letter];
                Check(Equal(Path.Combine(box.Bin,letter+".asi"),expectedFile)&&
                    Equal(Path.Combine(box.Mods,letter.ToString(),letter+".asi"),expectedFile),"wrong committed file for "+fault);
            }
        }
    }

    static async Task Network(string temp)
    {
        using var box=new Sandbox(temp,"Nexus");
        var mgr=box.Manager;
        var client=mgr.Nexus;
        var server=box.Http;
        Check(NexusClient.ParseId("#42")==42&&NexusClient.ParseId(NexusClient.Page(42))==42&&
            NexusClient.ParseId("https://www.nexusmods.com/other/mods/42")==0&&NexusClient.ParseId("https://example.invalid/crimsondesert/mods/42")==0,"Nexus link validation");
        Check(!NexusClient.Cdn("https://nexus-cdn.com.invalid/mod.zip")&&!NexusClient.Cdn("https://evil@nexus-cdn.com/path")&&
            !NexusClient.Cdn("http://mirror.nexus-cdn.com/zip"),"CDN allowlist");
        Check(await client.Search("Demo","updated",1,default) is {Mods:[{Id:42}],Next:true},"game and pagination filter");
        var project=(await client.Search(NexusClient.Page(42),"",1,default)).Mods.Single();
        Check(project.Primary==201,"direct project lookup");
        var denied=Reject<NexusClient.AccessError>(()=>client.Connect("invalid-test-key",default).GetAwaiter().GetResult(),"invalid account");
        Check(denied.Status==401&&client.User==null&&!denied.Message.Contains("invalid-test-key"),"credential disclosure");
        Check(await client.Connect(Key,default) is {Name:"Offline",Premium:true},"connect");
        var primary=await client.Primary(project,default);
        Check(primary is {FileId:201,CanDownload:true,Group:Group},"version resolution");
        var details=Json(await mgr.Files(42,"",default));
        Check(details.GetProperty("groups").GetArrayLength()==1&&details.GetProperty("selected").GetString()==Group,"preserve file group IDs without precision loss");
        var file=primary!;
        string signed=$"nxm://crimsondesert/mods/42/files/201?key={Signed}&expires={DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds()}&user_id=999";
        foreach(var link in new[]{signed.Replace("201?","999?"),signed.Replace("crimsondesert","other"),"nxm://crimsondesert/mods/42/files/201?key=old&expires=1"})
            Reject<ArgumentException>(()=>NexusClient.SignedQuery(link,file,DateTimeOffset.UtcNow),"mismatched or expired link");
        int requests=server.Requests;
        foreach(var unsafeFile in new[]{file with{Scan="pending"},file with{Size=ModArchive.MaxDownload+1},file with{Allowed=false}})
            Reject<InvalidDataException>(()=>client.Download(unsafeFile,null,Path.Combine(box.Root,"bad"),default).GetAwaiter().GetResult(),"ineligible file");
        Check(requests==server.Requests,"ineligible download attempted");
        void Fetch()=>mgr.PrepareFile(42,Group,201,null,null,default,_=>{}).GetAwaiter().GetResult();
        server.Redirect=true;
        Reject<InvalidDataException>(Fetch,"off-site redirect");
        server.Redirect=false;
        server.Truncated=true;
        Reject<InvalidDataException>(Fetch,"truncated CDN file");
        server.Truncated=false;
        using var cancellation=new CancellationTokenSource();
        server.Cancel=cancellation;
        Reject<OperationCanceledException>(()=>mgr.PrepareFile(42,Group,201,null,null,cancellation.Token,_=>{}).GetAwaiter().GetResult(),"cancelled download");
        server.Cancel=null;
        server.SignedOnly=true;
        Check(Reject<NexusClient.AccessError>(Fetch,"unauthorized download").Status==403,"manual download permissions");
        var progress=new List<ModManager.Progress>();
        var plan=await mgr.PrepareFile(42,Group,201,signed,null,default,progress.Add);
        var installed=Path.Combine(box.Bin,"Demo.asi");
        Check(!File.Exists(installed)&&progress.Any(p=>p.Bytes>0&&p.Bytes==p.Total&&p.Mode=="single")&&
            server.Query.Contains(Signed)&&!server.Query.Contains("user_id"),"download progress or signed query");
        var item=mgr.Commit(plan.Ticket).Items.Single(m=>m.Kind=="asi");
        Check(item is {Managed:true,NexusId:42,Version:"1.0",Stale:true}&&item.Released!=null&&Equal(installed,V1),"old Nexus release and game date");
        server.SignedOnly=false;
        server.Generation=2;
        int downloads=server.Downloads;
        var result=Json(await mgr.Updates(item.Key,false,default,_=>{}));
        Check(result.GetProperty("updates")[0].GetProperty("status").GetString()=="available"&&downloads==server.Downloads,"check-only downloaded a file");
        server.Rejected=true;
        result=Json(await mgr.Updates(item.Key,true,default,_=>{}));
        Check(result.GetProperty("preview").ValueKind==JsonValueKind.Null&&result.GetProperty("updates")[0].GetProperty("status").GetString()=="manual"&&Equal(installed,V1),"forbidden update");
        server.Rejected=false;
        mgr.Toggle(item.Key,true,item.Digest);
        result=Json(await mgr.Updates(null,true,default,_=>{}));
        var snapshot=result.GetProperty("preview");
        Check(snapshot.GetProperty("count").GetInt32()==1&&Equal(installed+".disabled",V1),"batch update staging");
        item=mgr.Commit(snapshot.GetProperty("ticket").GetString()!).Items.Single(m=>m.Kind=="asi");
        Check(item is {Managed:true,Version:"2.0",Disabled:true,Stale:false}&&Equal(installed+".disabled",V2),"batch update while disabled");
        result=Json(await mgr.Updates(item.Key,true,default,_=>{}));
        Check(result.GetProperty("updates")[0].GetProperty("status").GetString()=="current"&&result.GetProperty("preview").ValueKind==JsonValueKind.Null,"same file downloaded again");
        foreach(string path in Directory.EnumerateFiles(box.Root,"*.json",SearchOption.AllDirectories))
        {
            string value=File.ReadAllText(path);
            Check(!value.Contains(Key)&&!value.Contains(Signed),"credential persisted");
        }
        client.Forget();
        Check(mgr.Inspect().Account==null,"account retained after disconnect");
        Reject<NexusClient.AccessError>(()=>client.Groups(project,default).GetAwaiter().GetResult(),"access after logout");
        var bound=await mgr.Bind(item.Key,0,default);
        Check(bound.Items.Single(m=>m.Kind=="asi").NexusId==0,"unlink");
        bound=await mgr.Bind(item.Key,42,default);
        Check(bound.Items.Single(m=>m.Kind=="asi").NexusId==42,"manual link");
    }

    sealed class Github(string link) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            Check(req.RequestUri?.Host=="api.github.com"&&!req.Headers.Contains("apikey"),"GitHub request");
            return Task.FromResult(Response(new{tag_name="v99.0.0",assets=new[]{
                new{browser_download_url=link,digest="sha256:"+new string('a',64),size=1024,updated_at="2026-08-01T00:00:00Z"}}}));
        }
    }
    static async Task Loader()
    {
        Check(ModManager.Compare("v2.10","2.9")>0&&ModManager.Compare("1.2.0.0","1.2")==0&&ModManager.Compare("beta","1.0")==null,"numeric version comparison");
        const string url="https://github.com/ThirteenAG/Ultimate-ASI-Loader/releases/download/v99.0.0/Ultimate-ASI-Loader_x64.zip";
        var next=await ModManager.LoaderRelease(default,new Github(url));
        Check(next.Link==url&&next.Version=="99.0.0"&&next.Bytes==1024&&next.Digest==new string('A',64),"verified loader release");
        var pinned=await ModManager.LoaderRelease(default,new Github(url.Replace("ThirteenAG","Other")));
        Check(pinned.Link==RewardGuard.Source&&pinned.Digest==RewardGuard.Digest&&
            pinned.Bytes==RewardGuard.LoaderArchiveBytes&&pinned.Bytes>0,"unexpected loader source or size");
    }
}
