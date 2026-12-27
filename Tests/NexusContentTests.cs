using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text.Json;
using Pywel;

// Everything here is synthetic, including the 1-pixel test image and the content flags.
internal static class NexusContentTests
{
    const string Full="https://images.nexusmods.com/mod-images/8969/t/large/83/837/837-42.png";
    const string Blur="https://images.nexusmods.com/mod-images/8969/tb/large/83/837/837-42.png";
    const string Private="hidden-fixture-text";
    static readonly byte[] Png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("Nexus content: "+reason);
    }
    static async Task Blocked(Func<Task> call,string reason)
    {
        try {await call();}
        catch(NexusClient.AdultNotConfirmed){return;}
        throw new InvalidOperationException("Expected adult warning: "+reason);
    }

    sealed class Remote:HttpMessageHandler
    {
        internal bool Allow=true,BlurImages=true,MissingBlur,Withheld;
        internal int Calls,Images,Settings;
        internal string? LastImage;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var url=req.RequestUri!;
            Calls++;
            HttpResponseMessage Json(object value)=>new(HttpStatusCode.OK){Content=JsonContent.Create(value)};
            if(url.Host=="images.nexusmods.com")
            {
                Check(!req.Headers.Contains("apikey")&&!req.Headers.Contains("Cookie"),"no key exported");
                LastImage=url.AbsoluteUri;
                Images++;
                var bytes=new ByteArrayContent(Png);
                bytes.Headers.ContentType=new MediaTypeHeaderValue("image/png");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=bytes});
            }
            Check(url.Host=="api.nexusmods.com","only the official API");
            if(url.AbsolutePath=="/v1/users/validate.json")
                return Task.FromResult(Json(new{name="Fixture",is_premium=false}));
            if(url.AbsolutePath=="/v3/content-settings")
            {
                Settings++;
                return Task.FromResult(Json(new{data=new{adult=Allow,blur_adult_images=BlurImages}}));
            }
            Check(url.AbsolutePath=="/v3/games/crimsondesert/mods/837","no file, download or other request before confirmation");
            if(Withheld)return Task.FromResult(new HttpResponseMessage((HttpStatusCode)451));
            var value=new{id="38521561678661",game_scoped_id="837",game_id="8969",status="published",adult_content=true,
                name=Private,author=Private,description="This is the "+Private,version=Private,category=new{name="Gameplay"},
                tags=new[]{new{name=Private}},stats=new{downloads=25,endorsements=6},
                primary_image=new{large_thumbnail_url=Full,blurred_large_thumbnail_url=MissingBlur?Full:Blur}};
            return Task.FromResult(Json(new{data=value}));
        }
    }

    public static async Task Run(string temp)
    {
        string local=Path.Combine(temp,"content-"+Guid.NewGuid().ToString("N"));
        using var remote=new Remote();
        using var client=new NexusClient(remote);
        client.LoadAdultPreference(local);
        var ct=CancellationToken.None;
        await client.Connect("test-only-content",ct);
        var initial=await client.Detail(837,ct);
        Check(initial.Adult&&initial.Locked&&!JsonSerializer.Serialize(initial).Contains(Private)&&
              initial.Details?.ImageCount==0&&initial.Category=="Gameplay"&&initial.Downloads==25,"automatic preview is redacted");
        Check(await client.Cover(837,0,ct)==null&&remote.Images==0&&remote.Settings==0,"no automatic image or preference request");
        var summary=new NexusClient.Mod(837,"38521561678661",Private,Private,Private,Private,25,null,Adult:true);
        Check(!JsonSerializer.Serialize(client.VisibleSummary(summary)).Contains(Private),"no list leakage");
        var reclassified=summary with {Adult=false};
        Check(client.VisibleSummary(reclassified).Locked,"conservative handling of a mismatched list flag");
        int questions=0;
        client.AdultPrompt=(id,_)=>{questions++;Check(id==837,"correct project");return Task.FromResult((false,true));};
        int before=remote.Calls;
        await Blocked(()=>client.AllowedDetail(837,ct),"declined install");
        Check(questions==1&&!client.RememberAdult&&remote.Calls==before,"unconfirmed checkbox is ignored");
        await Blocked(()=>client.Groups(initial,ct),"file groups");
        await Blocked(()=>client.Primary(initial,ct),"primary file");
        await Blocked(()=>client.Releases(initial,new("abc","a",null),ct),"file versions");
        await Blocked(()=>client.Download(new(837,"abc",123,"a","1","main",true,true,"cleared",320,null),null,
            Path.Combine(temp,"not-a-real-mod.zip"),ct),"direct download");
        Check(remote.Calls==before&&remote.Images==0,"no network side effects from blocked paths");
        using(var stop=new CancellationTokenSource())
        {
            client.AdultPrompt=(_,_)=>{stop.Cancel();return Task.FromResult((true,true));};
            try {await client.ConfirmKnownAdult(837,stop.Token);throw new Exception("Cancelled prompt was accepted");}
            catch(OperationCanceledException){}
            Check(client.LockedAdult(837)&&!client.RememberAdult,"cancel at confirmation");
        }
        client.AdultPrompt=(_,_)=>{questions++;return Task.FromResult((true,false));};
        var ok=await client.AllowedDetail(837,ct);
        Check(questions==2&&!ok.Locked&&ok.Name==Private&&ok.Details?.ImageCount==1&&!client.RememberAdult,"single project only");
        Check(ok.Details?.CanTranslate==true&&string.Concat(client.TranslationFor(837)).Contains(Private),"translation after approval");
        Check(await client.Cover(837,0,ct)!=null&&remote.LastImage==Blur,"respect account blur setting");
        Check(client.VisibleSummary(summary with {Id=838}).Locked,"other projects remain locked");
        remote.MissingBlur=true;
        Check((await client.AllowedDetail(837,ct)).Details?.ImageCount==0&&await client.Cover(837,0,ct)==null,
            "never fall back to an unblurred thumbnail");
        Check(questions==2&&remote.Settings==1,"no repeated prompt for the same confirmed mod");
        client.Forget();
        await Blocked(()=>{client.MarkAdult(837);client.TranslationFor(837);return Task.CompletedTask;},"translation revoked on logout");
        Check(client.VisibleSummary(summary).Locked&&await client.Cover(837,0,ct)==null,"logout revokes temporary approval");
        remote.MissingBlur=false;
        remote.BlurImages=false;
        await client.Connect("test-only-content",ct);
        client.AdultPrompt=(_,_)=>Task.FromResult((true,true));
        ok=await client.AllowedDetail(837,ct);
        Check(client.RememberAdult&&!ok.Locked&&await client.Cover(837,0,ct)!=null&&remote.LastImage==Full,
            "opt-out and permitted thumbnail");
        using var next=new NexusClient(remote);
        next.LoadAdultPreference(local);
        Check(next.RememberAdult&&!next.VisibleSummary(summary).Locked,"explicit opt-out survives restart");
        remote.Withheld=true;
        try {await next.AllowedDetail(837,ct);throw new Exception("Nexus restriction lost");}
        catch(NexusClient.AccessError error) when(error.Status==451){}
        Check(next.VisibleSummary(summary).Locked,"server withholding masks cached rows even when warnings are disabled");
        remote.Withheld=false;
        remote.Allow=false;
        await next.Connect("test-only-content",ct);
        try {await next.AllowedDetail(837,ct);throw new Exception("Nexus preference lost");}
        catch(NexusClient.AccessError error) when(error.Status==451){}
        Check(await next.Cover(837,0,ct)==null&&next.VisibleSummary(summary).Locked&&
            next.VisibleSummary(summary with {Id=838}).Locked,"withheld adult content cannot reappear through cached lists or gallery");
        next.RestoreAdultWarning();
        await Blocked(()=>{next.TranslationFor(837);return Task.CompletedTask;},"blocked text is not translatable");
        Check(!next.RememberAdult&&next.VisibleSummary(summary).Locked&&!new NexusAdultConsent(local).Remembered,
            "restore warning resets current and future sessions");
        remote.Allow=true;
        await next.Connect("test-only-content",ct);
        next.MarkAdult(837);
        next.AdultPrompt=(_,_)=>{next.Forget();return Task.FromResult((true,true));};
        Check(!await next.ConfirmKnownAdult(837,ct)&&!next.RememberAdult&&next.VisibleSummary(summary).Locked,
            "a prompt that outlives the account cannot grant access");
    }
}
