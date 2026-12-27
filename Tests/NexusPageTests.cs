using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Pywel;

internal static class NexusPageTests
{
    const string Large="https://images.nexusmods.com/mod-images/8969/t/large/83/837/837-12-34.png";
    const string Small="https://staticdelivery.nexusmods.com/mods/8969/images/thumbnails/837/837-12-34.png";
    static readonly byte[] Png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("Nexus page · "+reason);
    }
    static HttpResponseMessage Image(byte[] bytes,string mime)
    {
        var r=new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)};
        r.Content.Headers.ContentType=new MediaTypeHeaderValue(mime);
        return r;
    }
    sealed class Handler : HttpMessageHandler
    {
        public readonly List<string> Requests=[];
        public object? Data;
        public Func<HttpResponseMessage> Download=()=>Image(Png,"image/png");
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var uri=req.RequestUri!;
            Check(req.Method==HttpMethod.Get && uri.Scheme=="https","only HTTPS reads");
            if(uri.Host=="api.nexusmods.com")
            {
                if(uri.AbsolutePath=="/v1/users/validate.json")
                    return Task.FromResult(Json(new{name="fixture",is_premium=false}));
                Check(uri.AbsolutePath=="/v3/games/crimsondesert/mods/837","unexpected API request");
                return Task.FromResult(Json(new{data=Data}));
            }
            Check(!req.Headers.Contains("apikey") && req.Headers.Authorization==null &&
                !req.Headers.Contains("Cookie") && req.Headers.Referrer==null,"no credentials on thumbnail request");
            Requests.Add(uri.AbsoluteUri);
            return Task.FromResult(Download());
        }
        static HttpResponseMessage Json(object model)=>new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(model))};
    }

    public static async Task Run()
    {
        using var handler=new Handler();
        using var client=new NexusClient(handler);
        var ct=CancellationToken.None;
        Task<string?> Cover(int index=0)=>client.Cover(837,index,ct);
        void CannotTranslate(int id)
        {
            try {client.TranslationFor(id);throw new InvalidOperationException("No English page was approved");}
            catch(IOException){}
        }
        CannotTranslate(837);
        async Task<NexusClient.PageInfo> Page(object? primary,object? images=null,object? adult=null,
            string? description=null,string game="8969")
        {
            handler.Data=new {id="38521561678661",game_scoped_id="837",game_id=game,status="published",
                name="Offline test",version="2",author="Test",description,adult_content=adult??false,
                primary_image=primary,gallery_images=images,
                category=new{name="<em>Tools</em>"},tags=new object[]{new{name="Test"},new{name="test"},new{name="  "},new{name="Map"}},
                stats=new{views=15,endorsements=3,downloads=4,unique_downloads=2}};
            var mod=await client.Detail(837,ct);
            Check(mod.Id==837 && (mod.Locked?mod.Name.Length==0:mod.Name=="Offline test") && mod.Downloads==4,
                "only approved basic information shown");
            return mod.Details??throw new InvalidOperationException("Missing page data");
        }
        Check(await Cover()==null,"no current page");
        await client.Connect(new string('X',36),ct);
        var good=new{large_thumbnail_url=Large,thumbnail_url=Small};
        var info=await Page(good,new object[]{
            new{thumbnail_url=Small},new{thumbnail_url=Small.Replace("-34","-35")}},
            description:"[center][b]Title[/b][/center]<br>Text &amp; more. [url=https://example.invalid]Help[/url]"+
                "\n[img]https://example.invalid/a.png[/img]<script>bad()</script>&lt;b&gt;OK&lt;/b&gt; [Fixes]");
        Check(info.Category=="Tools" && info.Tags.SequenceEqual(new[]{"Test","Map"}),"category and tag text");
        Check(info.Endorsements==3 && info.Views==15 && info.UniqueDownloads==2,"statistics");
        Check(info.Description.Contains("Title") && info.Description.Contains("Text & more. Help") &&
            info.Description.Contains("OK [Fixes]") && !info.Description.Contains("example.invalid") &&
            !info.Description.Contains("bad()") && !info.Description.Contains('<'),"plain text without images or markup");
        Check(info.ImageCount==2 && !info.Adult,"deduplicated gallery");
        Check(await Cover(-1)==null && await Cover(2)==null && await client.Cover(123,0,ct)==null &&
            handler.Requests.Count==0,"out-of-scope images never requested");
        Check(await Cover()=="data:image/png;base64,"+Convert.ToBase64String(Png) &&
            handler.Requests.SequenceEqual(new[]{Large}),"large thumbnail");
        Check(await Cover(1)!=null && handler.Requests.Last()==Small.Replace("-34","-35"),"small thumbnail fallback");

        var before=handler.Requests.Count;
        var bad=new[]{Large.Replace("https:","http:"),Large.Replace("8969","1234"),
            Large.Replace("837/","838/"),Large.Replace("837-","838-"),
            Large.Replace(".com/",".com.example/"),Large.Replace(".com/",".com:8443/"),
            Large.Replace("images.nexusmods.com","a@images.nexusmods.com"),Large+"?q=test",Large+"#fragment",
            Large.Replace("/837/","/837/../837/"),Small.Replace("/837/","/837/%2e%2e/837/"),
            Large.Replace(".png",".svg"),Small.Replace("/thumbnails","")};
        info=await Page(new{url=Small},bad.Select(uri=>new{large_thumbnail_url=uri,thumbnail_url=uri}).ToArray());
        Check(info.ImageCount==0 && await Cover()==null,"only allowed project thumbnails");
        info=await Page(good,new[]{good},true);
        Check(info.Adult && info.ImageCount==0 && await Cover()==null,"sensitive content suppressed");
        // The synthetic fixture reuses the same ID with a different classification below.
        client.ResetAdultSession();
        Check((await Page(good,adult:"false")).ImageCount==0 && await Cover()==null,"unknown adult flag");
        Check((await Page(good,game:"9999")).ImageCount==0 && await Cover()==null &&
            handler.Requests.Count==before,"other game blocked");
        info=await Page(good,Enumerable.Range(100,50).Select(i=>new{thumbnail_url=Small.Replace("-34","-"+i)}).ToArray(),
            description:new string('a',70000));
        Check(info.ImageCount==20 && await Cover(20)==null && info.Description.Length==16000,"gallery and text caps");
        handler.Download=()=>new(HttpStatusCode.Found){Headers={Location=new Uri("https://example.invalid/")}};
        Check(await Cover()==null && handler.Requests.Count==before+1,"no redirects");
        handler.Download=()=>Image(Png,"image/svg+xml");
        Check(await Cover()==null,"no active image formats");
        handler.Download=()=>Image("<svg onload='bad()'></svg>"u8.ToArray(),"image/png");
        Check(await Cover()==null,"MIME spoof blocked");
        handler.Download=()=>Image(new byte[(2<<20)+1],"image/png");
        Check(await Cover()==null,"oversized response blocked");
        handler.Download=()=>throw new HttpRequestException();
        Check(await Cover()==null,"network failure is optional");
        handler.Download=()=>Image(Png,"image/png");
        Check(await Cover()!=null,"network failure can be retried");
        var english=await Page(good,description:"[b]This mod adds a new map.[/b]\nhttps://example.invalid/test?key=private\n"+
            new string('X',36));
        Check(english.CanTranslate&&string.Concat(client.TranslationFor(837))=="This mod adds a new map.",
            "only sanitized English can be sent to Google Translate");
        CannotTranslate(999);
        Check(!(await Page(good,description:"用中文介绍地图标记。")).CanTranslate,"Chinese page should not offer translation");
        CannotTranslate(837);
        Check((await Page(good,description:"This mod adds a new map.")).CanTranslate,"English after language change");
        Check(!(await Page(good,adult:true,description:"This mod includes a private map.")).CanTranslate,"adult warning before translation");
        CannotTranslate(837);
        client.ResetAdultSession();
        Check((await Page(good,description:"This is an English description.")).CanTranslate,"visible session");
        client.Forget();
        CannotTranslate(837);
        Check(await Cover()==null,"disconnect clears the gallery");
        handler.Data=new{id="38521561678661",game_scoped_id=837,name="Minimal",status="published",gallery_images="malformed"};
        var minimal=await client.Detail(837,ct);
        Check(minimal.Name=="Minimal" && minimal.Details?.ImageCount==0 && await Cover()==null,"optional fields can be absent");
    }
}
