using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pywel;

// All DMM files, game files and network responses are synthetic. No mod is loaded.
internal static class DmmMatchingTests
{
    const string LocalName="个人别名.asi",LibraryName="PrivateArchiveName.asi",OnlineName="VendorRelease.asi";
    const string Folder="PrivateFolder",Title="RoyalTradeTools",Published="Royal Trade Tools",Creator="Mira";
    const string ModUid="38521561677865",Group="38521561678000",VersionUid="38521561678999";
    const int Id=41,FileId=1175;

    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("DMM matching: "+why);
    }
    static async Task Reject(Func<Task> action,string why)
    {
        try { await action(); }
        catch(IOException){ return; }
        throw new InvalidOperationException("DMM matching: accepted "+why);
    }

    // An inert x64 PE from the test runtime supplies two distinct checksums. Never executed.
    static readonly byte[] Before=File.ReadAllBytes(typeof(Console).Assembly.Location);
    static readonly byte[] After=[..Before,42];

    sealed class FakeNexus : HttpMessageHandler
    {
        public readonly List<string> Queries=[];
        public string Project=Published,Uploader=Creator;
        public bool Duplicate;
        public int Downloads;
        public readonly byte[] Archive;

        public FakeNexus()
        {
            using var stream=new MemoryStream();
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true))
            using(var file=zip.CreateEntry("bin64/"+OnlineName).Open())file.Write(After);
            Archive=stream.ToArray();
        }

        static HttpResponseMessage Ok(object value)=>new(HttpStatusCode.OK){Content=JsonContent.Create(value)};

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            var uri=request.RequestUri!;
            if(uri.Host=="offline.nexus-cdn.com")
            {
                Downloads++;
                return new(HttpStatusCode.OK){Content=new ByteArrayContent(Archive)};
            }
            Check(uri.Host=="api.nexusmods.com","unexpected host");
            switch(uri.AbsolutePath)
            {
                case "/v1/users/validate.json":return Ok(new{name="Test",is_premium=true});
                case "/v3/mods/search":
                    using(var doc=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token)))
                    {
                        var query=doc.RootElement.GetProperty("query").GetString()!;
                        Queries.Add(query);
                        Check(query is Title or Published,"local aliases or file names sent to Nexus");
                        var hits=new List<object>();
                        if(query==Published)
                        {
                            object Hit(int id,string author)=>new{
                                id=id==Id?ModUid:"38521561677866",game_scoped_id=id.ToString(),
                                game=new{domain_name="crimsondesert"},name=Published,version="2.0",author=new{id="25",name=author}
                            };
                            hits.Add(Hit(Id,Uploader));
                            if(Duplicate)hits.Add(Hit(Id+1,"Another creator"));
                        }
                        return Ok(new{data=new{mods=hits},meta=new{type="page",page=1,page_size=20,total_count=hits.Count}});
                    }
                case "/v3/games/crimsondesert/mods/41":
                    // The author credit in a detail response can differ from the uploader in search results.
                    return Ok(new{data=new{id=ModUid,game_scoped_id="41",name=Project,version="2.0",
                        author="Mira & Contributors",uploader=new{id="25",name=Uploader},status="published",
                        main_file_version=new{id=VersionUid,game_scoped_id="1175",is_primary=true,supports_mod_managers=true,count=1}}});
                case "/v3/mods/"+ModUid+"/files":
                    return Ok(new{data=new{mod_files=new[]{new{id=Group,name="Release",is_active=true}}}});
                case "/v3/mod-file-versions/"+VersionUid:return Ok(new{data=Release()});
                case "/v3/mod-files/"+Group+"/versions":return Ok(new{data=new{versions=new[]{Release()}}});
                case "/v3/games/crimsondesert/mod-file-versions/1175/download-link":
                    return Ok(new{data=new{links=new[]{new{url="https://offline.nexus-cdn.com/sample.zip"}}}});
                default:throw new InvalidOperationException("Unexpected fixture request "+uri.AbsolutePath);
            }
        }

        object Release()=>new{id=VersionUid,file=new{id=Group,name="Release"},position="2.0",
            game_scoped_id=FileId.ToString(),name="Public release",version="2.0",category="main",
            uploaded_at="2026-10-10T00:00:00Z",is_primary=true,supports_mod_managers=true,
            security_scan_status="cleared",size_in_bytes=Archive.Length};
    }

    sealed class Fixture : IDisposable
    {
        readonly string home,local;
        readonly DmmSite site;
        public readonly string GameCopy,LibraryCopy,Descriptor;
        public ModManager Manager {get;}
        public readonly FakeNexus Api=new();
        public ModItem Item=>Manager.Inspect().Items.Single(m=>m.Filename==LocalName);

        public Fixture(string temp,string name,bool linked=false)
        {
            var root=Path.Combine(temp,"DMM matching",name);
            home=Directory.CreateDirectory(Path.Combine(root,"editor")).FullName;
            local=Path.Combine(root,"local");
            var game=Path.Combine(root,"game");
            var bin=Directory.CreateDirectory(Path.Combine(game,"bin64")).FullName;
            File.WriteAllText(Path.Combine(bin,"CrimsonDesert.exe"),"fixture");
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(game,"0008")).FullName,"0.pamt"),"fixture");
            File.WriteAllBytes(Path.Combine(home,"pywel-assets.json"),JsonSerializer.SerializeToUtf8Bytes(LocalAssets.Profile.Inspect(game)));
            var dmm=Path.Combine(root,"DMM");
            site=new(dmm,Path.Combine(dmm,"mods"),"5.0");
            var mod=Directory.CreateDirectory(Path.Combine(site.Mods,Folder)).FullName;
            File.WriteAllText(Path.Combine(dmm,"DMM.exe"),"fixture");
            File.WriteAllBytes(Path.Combine(dmm,"config.json"),JsonSerializer.SerializeToUtf8Bytes(
                new{activeBrowserMods=new[]{Folder+"/Registered in DMM"},definitiveLoadOrder=new[]{"browser:"+Folder}}));
            GameCopy=Path.Combine(bin,LocalName);
            LibraryCopy=Path.Combine(mod,LibraryName);
            Descriptor=Path.Combine(mod,"mod.json");
            Describe(Title,linked);
            File.WriteAllBytes(GameCopy,Before);
            File.WriteAllBytes(LibraryCopy,Before);
            Manager=Open(Api);
        }
        public void Describe(string title,bool linked=false)=>File.WriteAllBytes(Descriptor,
            JsonSerializer.SerializeToUtf8Bytes(new{modinfo=new{title,name="Local alternate label",author=Creator,version="1.0",
                nexus_url=linked?NexusClient.Page(Id):""}}));
        public ModManager Open(FakeNexus http)=>new(home,local,http,null,site,()=>false);
        public void Dispose()=>Manager.Dispose();
    }

    public static async Task Run(string temp)
    {
        Inventory(temp);
        await EmbeddedIdAndUpdate(temp);
        await Suggestions(temp);
        await ChangedBeforeConfirmation(temp);
    }

    static void Inventory(string temp)
    {
        using var f=new Fixture(temp,"inventory",true);
        var item=f.Item;
        Check(item.Name==Title&&item.RegisteredName==Title&&item.RegisteredAuthor==Creator&&item.Version=="1.0"&&
            item.DmmPlugin==LibraryName&&item.NexusId==Id,"DMM metadata did not override custom file names");
        foreach(var alias in new[]{Title,"Local alternate label","Registered in DMM",Folder,LocalName,LibraryName})
            Check(item.Aliases.Contains(alias),"lost local alias "+alias);

        // A matching name alone must never bind a different file to a DMM project.
        var sameName=Path.Combine(Path.GetDirectoryName(f.LibraryCopy)!,LocalName);
        File.Move(f.LibraryCopy,sameName);
        File.WriteAllBytes(sameName,After);
        Check(f.Item is {DmmSource:null,NexusId:0},"same name but different content");
        File.WriteAllBytes(sameName,Before);
        File.Delete(f.Descriptor);
        Check(f.Item is {RegisteredName:"Registered in DMM",NexusId:0},"config-only browser registration");

        // Do not infer a project if embedded metadata disagrees or names another game.
        File.WriteAllText(f.Descriptor,"""{"mod_info":{"title":"Tools","nexusModId":41},"nexus_id":42}""");
        Check(f.Item.NexusId==0,"contradictory Nexus identifiers");
        File.WriteAllText(f.Descriptor,"""{"modinfo":{"title":"Tools","nexus_url":"https://www.nexusmods.com/other/mods/41"}}""");
        Check(f.Item.NexusId==0,"wrong game");
        File.WriteAllText(f.Descriptor,"""{"mod_info":{"title":"Tools","nexusModId":41}}""");
        Check(f.Item is {RegisteredName:"Tools",NexusId:Id},"alternate DMM metadata keys");
    }

    static async Task EmbeddedIdAndUpdate(string temp)
    {
        using var f=new Fixture(temp,"embedded",true);
        var mgr=f.Manager;
        var item=f.Item;
        Check((await mgr.Matches("",default,_=>{})).Matches.Length==0&&f.Api.Queries.Count==0,"search sent for a known identifier");
        mgr.Toggle(item.Key,true,item.Digest);
        Check(f.Item.Disabled&&File.Exists(f.GameCopy+".disabled")&&File.Exists(f.LibraryCopy+".disabled")&&
            !File.Exists(f.GameCopy)&&!File.Exists(f.LibraryCopy),"synchronized disable across two different file names");
        await mgr.Nexus.Connect("offline-fixture-only",default);
        var result=JsonSerializer.SerializeToElement(await mgr.Updates(item.Key,true,default,_=>{}),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Check(f.Api.Downloads==1&&result.GetProperty("updates")[0].GetProperty("status").GetString()=="available","linked DMM update");
        var ticket=result.GetProperty("preview").GetProperty("ticket").GetString()!;
        mgr.Commit(ticket);
        var updated=f.Item;
        Check(updated is {Name:Title,DmmPlugin:LibraryName,Disabled:true,NexusId:Id,Version:"2.0",Managed:true},"DMM association after update");
        foreach(var path in new[]{f.GameCopy,f.LibraryCopy})
            Check(File.ReadAllBytes(path+".disabled").SequenceEqual(After)&&!File.Exists(path)&&
                !Directory.EnumerateFiles(Path.GetDirectoryName(path)!,OnlineName+"*").Any(),"update replaced a custom name or enabled the mod");
        mgr.Toggle(item.Key,false,updated.Digest);
        Check(!f.Item.Disabled&&File.ReadAllBytes(f.GameCopy).SequenceEqual(After)&&File.ReadAllBytes(f.LibraryCopy).SequenceEqual(After)&&
            !File.Exists(f.GameCopy+".disabled")&&!File.Exists(f.LibraryCopy+".disabled"),"enable updated copies");
        await mgr.Bind(item.Key,0,default);
        Check(f.Item is {NexusId:0,SkipMatch:true},"explicit unlink was overridden by descriptor");
    }

    static async Task Suggestions(string temp)
    {
        Check(ModManager.RegistryQueries("HTTPServerTools").Contains("HTTP Server Tools"),"acronym split");
        foreach(var privateName in new[]{@"D:\private\folder","C:/private","https://example.invalid","key=value","123"})
            Check(ModManager.RegistryQueries(privateName).Length==0,"non-title query");
        using var f=new Fixture(temp,"search");
        var mgr=f.Manager;
        var item=f.Item;
        f.Api.Duplicate=true;
        var ambiguous=(await mgr.Matches("",default,_=>{})).Matches.Single();
        Check(ambiguous.Candidates.Length==2&&ambiguous.Suggested==0,"auto-selection for ambiguous name");
        Check(f.Api.Queries.SequenceEqual([Title,Published]),"search should use registered title followed by CamelCase split");
        f.Api.Duplicate=false;
        f.Api.Uploader="Unknown";
        Check((await mgr.Matches(item.Key,default,_=>{})).Matches.Single().Suggested==0,"mismatched author");
        f.Api.Uploader=Creator;
        var matches=await mgr.Matches("",default,_=>{});
        var row=matches.Matches.Single();
        Check(row.Suggested==Id&&row.Candidates is [{Exact:true,SameAuthor:true}]&&f.Item.NexusId==0,"preview modified a binding");
        await Reject(()=>mgr.LinkMatches(matches.Ticket,[new(item.Key,Id+1)],default),"candidate outside preview");
        matches=await mgr.Matches("",default,_=>{});
        await mgr.LinkMatches(matches.Ticket,[new(item.Key,Id)],default);
        using(var reopened=f.Open(new FakeNexus()))
            Check(reopened.Inspect().Items.Single(m=>m.Key==item.Key).NexusId==Id,"confirmed association was not saved");
        await Reject(()=>mgr.LinkMatches(matches.Ticket,[new(item.Key,Id)],default),"replayed confirmation");
        await mgr.Bind(item.Key,0,default);
        int calls=f.Api.Queries.Count;
        Check((await mgr.Matches("",default,_=>{})).Matches.Length==0&&f.Api.Queries.Count==calls,"automatic re-link after explicit unlink");
        Check((await mgr.Matches(item.Key,default,_=>{})).Matches.Length==1,"explicit match unavailable after unlink");
    }

    static async Task ChangedBeforeConfirmation(string temp)
    {
        using var f=new Fixture(temp,"stale");
        string key=f.Item.Key;
        var mgr=f.Manager;
        Task<ModManager.MatchSet> Search()=>mgr.Matches(key,default,_=>{});
        Task Link(ModManager.MatchSet set)=>mgr.LinkMatches(set.Ticket,[new(key,Id)],default);
        var first=await Search();
        var current=await Search();
        await Reject(()=>Link(first),"superseded selection");
        f.Api.Project="Another listing";
        await Reject(()=>Link(current),"remote title changed");
        f.Api.Project=Published;
        current=await Search();
        f.Describe("Renamed");
        await Reject(()=>Link(current),"registered name changed");
        f.Describe(Title);
        current=await Search();
        File.WriteAllBytes(f.GameCopy,After);
        File.WriteAllBytes(f.LibraryCopy,After);
        await Reject(()=>Link(current),"plugin bytes changed");
        Check(f.Item.NexusId==0,"stale candidate persisted");
    }
}
