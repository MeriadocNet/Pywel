using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pywel;

// Synthetic, deterministic V3 search and V1 category responses. No account, files or sockets.
internal static class NexusCatalogTests
{
    const string Game="crimsondesert", Query="Magic Light", Category="Weapons & Tools", Rare="Rare / Hairstyles";
    const string Key="synthetic-catalog-test";
    static readonly DateTimeOffset Start=new(2026,1,1,0,0,0,TimeSpan.Zero);
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("Nexus catalog: "+reason);
    }

    sealed class Api(int size) : HttpMessageHandler
    {
        public int Searches,Details,Metadata;
        public int Throttle,Unauthorized;
        public bool RejectMetadata,RepeatCursor,MismatchedUid;
        public Action? OnSearch;
        public readonly List<(string Query,string Sort,string Direction,int Offset,bool Auth)> Requests=[];
        string Name(int i)=>i==size?Query:$"{Query} Module {i:D5}";
        long Downloads(int i)=>size-i+1L;
        static long Endorsements(int i)=>i==17?1_000_000:i;
        object? Group(int i)=>i==size?new{name=Rare}:i%11==0?null:new{name=i%2==0?Category:"Gameplay"};
        object Summary(int i)=>new
        {
            id=((MismatchedUid?200000L:100000L)+i).ToString(),game_scoped_id=i.ToString(),game=new{domain_name=Game},name=Name(i),
            author=new{name="Example"},summary="Description",version="1.0",adult=i==7,
            category=Group(i),downloads=Downloads(i),endorsements=Endorsements(i),updated_at=Start.AddMinutes(i)
        };
        static HttpResponseMessage Json(object value)=>new(HttpStatusCode.OK){Content=JsonContent.Create(value)};
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            var url=req.RequestUri!;
            Check(url.Scheme=="https"&&url.Host=="api.nexusmods.com","unexpected host");
            bool auth=req.Headers.TryGetValues("apikey",out var keys)&&keys.Single()==Key;
            if(url.AbsolutePath=="/v1/users/validate.json"&&auth)return Json(new{name="Fixture",is_premium=false});
            if(url.AbsolutePath=="/v1/games/crimsondesert.json")
            {
                Check(auth&&req.Method==HttpMethod.Get,"anonymous V1 metadata request");
                Metadata++;
                if(RejectMetadata)return new(HttpStatusCode.NotFound);
                return Json(new{domain_name=Game,categories=new[]{new{name="Other category"},new{name=Category}}});
            }
            if(url.AbsolutePath.StartsWith("/v3/games/crimsondesert/mods/",StringComparison.Ordinal))
            {
                Details++;
                int i=int.Parse(url.Segments.Last());
                return Json(new{data=new{id=(100000L+i).ToString(),game_scoped_id=i,game_id="8969",status="published",
                    author="Example",name=Name(i),category=Group(i),adult_content=i==7,description="Sample",
                    stats=new{downloads=Downloads(i),endorsements=Endorsements(i)}}});
            }
            Check(req.Method==HttpMethod.Post&&url.AbsolutePath=="/v3/mods/search","wrong search endpoint");
            using var body=JsonDocument.Parse(await req.Content!.ReadAsByteArrayAsync(ct));
            var root=body.RootElement;
            var filters=root.GetProperty("filters");
            Check(filters.EnumerateObject().Count()==1&&filters.GetProperty("games").EnumerateArray().Single().GetString()==Game,
                "unexpected adult, category or game filter");
            string query=root.TryGetProperty("query",out var text)?text.GetString()!:"";
            var sort=root.GetProperty("sort");
            string order=sort.GetProperty("field").GetString()!;
            string direction=sort.TryGetProperty("direction",out var dir)?dir.GetString()!:"desc";
            Check(order is "updated" or "downloads" or "endorsements"&&direction is "asc" or "desc","unsupported remote sort");
            var page=root.GetProperty("pagination");
            int count=page.GetProperty("page_size").GetInt32();
            bool cursor=page.GetProperty("type").GetString()=="cursor";
            Check(count is 20 or 100 && (count==20||cursor),"invalid page size or pagination");
            string prefix=$"{query}|{order}|{direction}|";
            int offset=cursor?0:(page.GetProperty("page").GetInt32()-1)*count;
            if(page.TryGetProperty("cursor",out var value))
            {
                string marker=value.GetString()!;
                Check(cursor&&marker.StartsWith(prefix,StringComparison.Ordinal),"reused cursor across different searches");
                offset=int.Parse(marker[prefix.Length..]);
            }
            Requests.Add((query,order,direction,offset,auth));
            Searches++;
            OnSearch?.Invoke();
            if(Searches==Throttle)return new(HttpStatusCode.TooManyRequests);
            if(Searches==Unauthorized)return new(HttpStatusCode.Unauthorized);
            IEnumerable<int> ids=Enumerable.Range(1,size);
            ids=order switch {"downloads"=>ids.Reverse(),"endorsements"=>ids.OrderBy(Endorsements),_=>ids};
            if(direction=="desc")ids=ids.Reverse();
            var mods=ids.Skip(offset).Take(count).Select(Summary).ToArray();
            string? next=cursor&&offset+count<size?prefix+(RepeatCursor?count:offset+count):null;
            return Json(new{data=new{mods},meta=new{next_cursor=next,total_count=size,page_size=count}});
        }
    }

    public static async Task Run()
    {
        var ct=CancellationToken.None;
        var server=new Api(234);
        using var client=new NexusClient(server);
        Task<NexusClient.Listing> Get(string q="",string order="downloads",string dir="desc",string category="",
            int page=1,bool refresh=false,bool expand=false)=>client.Catalog(q,order,dir,category,page,refresh,ct,expand);
        var page=await Get();
        Check(page.Mods.Select(m=>m.Id).SequenceEqual(Enumerable.Range(1,20))&&page.Page==1&&page.Total==234&&
            page.Next&&!page.Partial&&server.Searches==1&&server.Metadata==0,"fast first page");
        Check(page.Categories.Contains(Category)&&page.Categories.Contains("Uncategorized")&&!page.Categories.Contains(Rare)&&
            page.Mods[1].Endorsements==2&&page.Mods[1].Category==Category,"raw V3 metadata");
        Check(page.Mods[6] is {Adult:true,Locked:true,Name:"",Summary:""},"unconfirmed summary");
        Check((await Get(page:5)).Mods[0].Id==81&&server.Searches==1,"cache within API batch");
        Check((await Get(page:6)).Mods[0].Id==101&&server.Searches==2,"cursor beyond first API batch");
        page=await Get(category:"*");
        Check(page.Categories.Contains(Rare)&&server.Searches==3&&server.Details==0,"complete category discovery");
        Check((await Get(category:Rare)).Mods.Single().Id==234,"rare category outside initial pages");
        page=await Get(order:"updated",dir:"asc",category:"Uncategorized",page:2);
        Check(page.Mods.Single().Id==231&&!page.Next&&page.Total==21,"uncategorized cross-page filter");
        page=await Get(order:"endorsements",category:Category);
        Check(page.Mods[0].Id==232&&page.Mods.All(m=>m.Category==Category)&&server.Searches==3,"reuse complete dataset");
        page=await Get(dir:"asc",page:2);
        Check(page.Mods[0].Id==214&&page.Mods[^1].Id==195,"ascending sort across pages");

        page=await Get(Query,"overall");
        Check(page.Mods[0].Id==234&&page.Mods[1].Id==17&&server.Searches==6,"exact title and popularity");
        var descending=new List<int>();
        var ascending=new List<int>();
        for(int i=1;i<=12;i++)
        {
            descending.AddRange((await Get(Query,"relevance",page:i)).Mods.Select(m=>m.Id));
            ascending.AddRange((await Get(Query,"relevance","asc",page:i)).Mods.Select(m=>m.Id));
        }
        Check(descending.First()==234&&descending.Distinct().Count()==234&&ascending.SequenceEqual(descending.AsEnumerable().Reverse())&&
            server.Searches==6,"global relevance order or unstable local paging");
        await Get(Query,"downloads",category:Rare);
        Check(server.Searches==6&&server.Details==0,"repeated full scan");
        page=await Get(Query,"endorsements","asc",refresh:true);
        Check(server.Requests.Last()==(Query,"endorsements","asc",0,false)&&page.Mods[16].Id==18,"fresh native sort");

        int prompts=0;
        client.AdultPrompt=(_,_)=>{prompts++;return Task.FromResult((true,false));};
        page=await Get("https://www.nexusmods.com/crimsondesert/mods/7?tab=files",category:"Gameplay");
        Check(page.Mods.Single() is {Id:7,Locked:true,Adult:true,Details:null,Endorsements:7}&&prompts==0,"URL summary bypass");
        Check((await Get("7",category:Category)).Total==0,"category filter ignored for direct ID");
        Check((await client.Search("#7","downloads",1,ct)).Mods.Single().Locked&&prompts==0,"legacy direct ID");
        Check((await client.Search(Query,"downloads",1,ct)).Mods[6].Locked,"DMM search bypass");
        Check((await client.Browse(Query,"downloads",1,ct)).Mods[6].Locked,"legacy browse bypass");
        Check((await client.Detail(7,ct)) is {Adult:true,Locked:false,Category:"Gameplay",Endorsements:7}&&prompts==1,
            "detail approval");
        Check((await Get()).Mods[6] is {Locked:false,Name.Length:>0},"cached locked projection");
        var originalDate=Start.AddMinutes(7);
        Check((await client.Detail(7,ct)).Updated==originalDate,"visible date survives detail approval");
        var exactApi=new Api(40);
        using(var exact=new NexusClient(exactApi))
        {
            var direct=await exact.Catalog("#7","overall","desc","",1,false,ct);
            Check(exactApi.Searches==1&&direct.Mods.Single() is {Locked:true,Summary:""} locked&&locked.Updated==originalDate,
                "a direct ID may use an exact-match catalog date without revealing a hidden title");
            var same=await exact.Catalog("7","overall","desc","",1,false,ct);
            Check(exactApi.Searches==1&&same.Mods.Single().Updated==originalDate,"use the already verified catalog row");
        }
        using(var mismatch=new NexusClient(new Api(40){MismatchedUid=true}))
        {
            var wrong=await mismatch.Catalog("https://www.nexusmods.com/crimsondesert/mods/10","overall","desc","",1,false,ct);
            Check(wrong.Mods.Single().Updated==null,"identical names and game-scoped IDs with different UIDs must not share a date");
        }
        await client.Connect(Key,ct);
        page=await Get();
        Check(server.Metadata==1&&server.Requests.Last().Auth&&page.Categories.Contains("Other category")&&page.Mods[6].Locked,
            "authentication did not reset data or approval");
        await Get(page:2);
        Check(server.Metadata==1,"repeated V1 request");
        client.Forget();
        page=await Get();
        Check(!page.Categories.Contains("Other category")&&!server.Requests.Last().Auth,"account metadata leaked");
        server.RejectMetadata=true;
        await client.Connect(Key,ct);
        Check((await Get()).Categories.Contains("Gameplay")&&server.Metadata==2,"V1 metadata failure blocked V3 results");

        var many=new Api(5001);
        using var large=new NexusClient(many);
        var counts=new List<(int Read,int Total)>();
        page=await large.Catalog("","downloads","desc","*",1,false,ct,progress:(n,total)=>counts.Add((n,total)));
        Check(counts.Count==30&&counts[0]==(100,5001)&&counts[^1]==(3000,5001),"missing multi-page progress");
        Check(page.Partial&&page.Total<5001&&page.Next,"unbounded category retrieval");
        int first=many.Searches;
        page=await large.Catalog("","downloads","desc",Rare,1,false,ct);
        Check(page.Partial&&page.Total==0&&many.Searches==first,"implicit partial rescan");
        page=await large.Catalog("","downloads","desc",Rare,1,false,ct,true,(n,total)=>counts.Add((n,total)));
        Check(counts.Count==51&&counts[^1]==(5001,5001),"finishing batch did not include the final count");
        Check(!page.Partial&&page.Mods.Single().Id==5001&&many.Searches==51&&many.Details==0,"hard cutoff or cursor restart");

        var failing=new Api(300){Throttle=2};
        using var guard=new NexusClient(failing);
        async Task CheckError<T>(CancellationToken cancel=default) where T:Exception
        {
            try { await guard.Catalog(Query,"relevance","desc","",1,true,cancel); }
            catch(T){return;}
            throw new InvalidOperationException("Nexus catalog: expected "+typeof(T).Name);
        }
        await CheckError<NexusClient.AccessError>();
        Check(failing.Searches==2,"retried a throttled request");
        failing.Unauthorized=3;
        await CheckError<NexusClient.AccessError>();
        Check(failing.Searches==3,"retried a denied request");
        failing.RepeatCursor=true;
        await CheckError<InvalidDataException>();
        Check(failing.Searches==5,"cursor cycle");
        using var cancelled=new CancellationTokenSource();
        failing.OnSearch=cancelled.Cancel;
        await CheckError<OperationCanceledException>(cancelled.Token);
        failing.OnSearch=guard.Forget;
        await CheckError<InvalidOperationException>();
    }
}
