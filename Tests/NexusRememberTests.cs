using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pywel;

// This suite shares only synthetic data between client instances. Neither the Windows
// credential store nor the network is used, even in the simulated restart cases.
internal static class NexusRememberTests
{
    const string Marker="fixture-private-remember", First=Marker+"-first", Second=Marker+"-second";
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("Nexus key memory: "+reason);
    }
    static void Public(string message)=>Check(!message.Contains(Marker,StringComparison.Ordinal),"secret in public output");
    static string Notice(NexusClient.KeyMemory memory)
    {
        string value=memory.TakeNotice()??"";
        Check(!string.IsNullOrWhiteSpace(value)&&memory.TakeNotice()==null,"missing or repeated warning");
        Public(value);
        return value;
    }
    static async Task Rejected<T>(Func<Task> task) where T:Exception
    {
        try { await task(); }
        catch(T e){Public(e.ToString());return;}
        throw new InvalidOperationException("Nexus key memory: expected "+typeof(T).Name);
    }

    sealed class Store(string? initial=null) : INexusCredentialStore
    {
        public string? Value=initial;
        public int Reads,Writes,Deletes;
        public bool FailRead,FailWrite,FailDelete;
        public string? Read()
        {
            Reads++;
            if(FailRead)throw new IOException(Marker);
            return Value;
        }
        public void Save(string key)
        {
            Writes++;
            if(FailWrite)throw new IOException(Marker);
            Value=key;
        }
        public void Delete()
        {
            Deletes++;
            if(FailDelete)throw new IOException(Marker);
            Value=null;
        }
    }

    sealed class Api : HttpMessageHandler
    {
        public int Logins,Searches;
        public int Status=200;
        public bool Offline,EchoKey;
        public string? Session;
        public Func<CancellationToken,Task>? DuringValidation;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Check(req.Headers.Authorization==null&&!req.Headers.Contains("Cookie"),"unexpected credentials");
            var key=req.Headers.TryGetValues("apikey",out var values)?values.Single():null;
            if(req.RequestUri?.AbsoluteUri=="https://api.nexusmods.com/v3/mods/search")
            {
                Check(req.Method==HttpMethod.Post&&key==Session,"wrong key on next request");
                Searches++;
                return new(HttpStatusCode.OK){Content=JsonContent.Create(new{data=new{mods=Array.Empty<object>()},meta=new{total_count=0}})};
            }
            Check(req.RequestUri?.AbsoluteUri=="https://api.nexusmods.com/v1/users/validate.json"&&
                req.Method==HttpMethod.Get&&req.Content==null&&key is First or Second,"unexpected validation request");
            Logins++;
            if(DuringValidation!=null)await DuringValidation(ct);
            if(Offline)throw new HttpRequestException(Marker);
            if(Status!=200)return new((HttpStatusCode)Status){Content=new StringContent(Marker)};
            string name=EchoKey?"echo "+key:key==First?"Fixture A":"Fixture B";
            return new(HttpStatusCode.OK){Content=JsonContent.Create(new{name,is_premium=key==Second})};
        }
        public async Task VerifySession(NexusClient client,string? expected)
        {
            int before=Searches;
            Session=expected;
            await client.Search("sample","updated",1,default);
            Check(Searches==before+1,"missing session check");
            Public(JsonSerializer.Serialize(client.User));
        }
    }

    static async Task Restart()
    {
        var store=new Store();
        var api=new Api();
        using(var original=new NexusClient(api))
        {
            var memory=new NexusClient.KeyMemory(original,store);
            memory.CheckSaved();
            Check(!memory.Saved&&await memory.Reconnect(default)==null&&api.Logins==0,"empty vault signed in");
            await Rejected<InvalidOperationException>(()=>{memory.Remember(true,default);return Task.CompletedTask;});
            api.Status=401;
            await Rejected<NexusClient.AccessError>(()=>original.VerifyLogin(First,default));
            api.Status=200;
            var pending=await original.VerifyLogin(First,default);
            Check(original.User==null&&store.Writes==0&&store.Deletes==0&&!memory.Saved,"saved before acceptance");
            using var cancelled=new CancellationTokenSource();
            cancelled.Cancel();
            await Rejected<OperationCanceledException>(()=>Task.FromResult(memory.Accept(pending,true,cancelled.Token)));
            Check(original.User==null&&store.Writes==0&&store.Deletes==0,"cancel after selecting remember");
            var accepted=memory.Accept(await original.VerifyLogin(First,default),true,default);
            Check(accepted.Name=="Fixture A"&&store.Value==First&&store.Writes==1&&memory.Saved,"explicit save");
            Check(memory.TakeNotice()==null,"spurious save warning");
            await api.VerifySession(original,First);
        }
        // A fresh controller and fresh transport must validate the saved key again.
        api=new();
        using var restarted=new NexusClient(api);
        var restored=new NexusClient.KeyMemory(restarted,store);
        restored.CheckSaved();
        Check(restored.Saved&&restarted.User==null&&api.Logins==0,"scan had a login side effect");
        Check(await restored.Reconnect(default) is {Name:"Fixture A"}&&api.Logins==1,"restart did not revalidate");
        Check(await restored.Reconnect(default)==restarted.User&&api.Logins==1,"revalidated live session");
        restarted.Forget();
        await api.VerifySession(restarted,null);
        Check(store.Value==First&&restored.Saved&&await restored.Reconnect(default) is {Name:"Fixture A"}&&
            api.Logins==2&&store.Writes==1&&store.Deletes==0,"disconnect altered the remembered key");
        restored.Remember(false,default);
        Check(store.Value==null&&!restored.Saved&&store.Deletes==1,"explicit delete");
        await api.VerifySession(restarted,First);
        restored.Remember(true,default);
        Check(restored.Saved&&store.Value==First,"remember an existing session");
        restored.Accept(await restarted.VerifyLogin(Second,default),false,default);
        Check(!restored.Saved&&store.Value==null&&restarted.User?.Premium==true,"declined remembering replacement");
        await api.VerifySession(restarted,Second);
        restarted.Forget();
        int attempts=api.Logins;
        Check(await restored.Reconnect(default)==null&&api.Logins==attempts,"reconnected with deleted credential");
    }

    static async Task Errors()
    {
        var store=new Store(First);
        var api=new Api();
        using var client=new NexusClient(api);
        var memory=new NexusClient.KeyMemory(client,store);
        var notices=new HashSet<string>();
        foreach(int status in new[]{401,429,403})
        {
            api.Status=status;
            int count=api.Logins;
            Check(await memory.Reconnect(default)==null&&client.User==null&&api.Logins==count+1,"rejected login or retry");
            notices.Add(Notice(memory));
        }
        Check(notices.Count==3,"authentication, access and rate limit warnings indistinguishable");
        api.Status=200;
        api.Offline=true;
        Check(await memory.Reconnect(default)==null&&client.User==null,"offline login");
        Notice(memory);
        api.Offline=false;
        api.EchoKey=true;
        Check(await memory.Reconnect(default)==null&&client.User==null,"accepted key reflected in name");
        Notice(memory);
        api.EchoKey=false;
        using var stop=new CancellationTokenSource();
        api.DuringValidation=async ct=>{stop.Cancel();await Task.Delay(Timeout.Infinite,ct);};
        await Rejected<OperationCanceledException>(()=>memory.Reconnect(stop.Token));
        await Rejected<OperationCanceledException>(()=>{memory.Remember(false,stop.Token);return Task.CompletedTask;});
        Check(memory.TakeNotice()==null&&client.User==null&&memory.Saved&&store.Value==First&&
            store.Writes==0&&store.Deletes==0,"cancelled or failed auto-login changed storage");
        api.DuringValidation=null;
        int before=api.Logins;
        store.Value="invalid "+Marker;
        Check(await memory.Reconnect(default)==null&&api.Logins==before,"malformed credential left the process");
        Notice(memory);
        store.Value=First;
        store.FailRead=true;
        Check(await memory.Reconnect(default)==null&&api.Logins==before&&memory.Unreadable&&!memory.Saved,
            "read failure triggered validation or lost recovery option");
        Notice(memory);
        store.FailRead=false;
        api.DuringValidation=_=>{store.FailRead=true;return Task.CompletedTask;};
        Check(await memory.Reconnect(default)==null&&client.User==null&&memory.Unreadable&&!memory.Saved,
            "failed verification re-read");
        Notice(memory);
        api.DuringValidation=null;
        store.FailRead=false;
        Check(await memory.Reconnect(default) is {Name:"Fixture A"}&&memory.TakeNotice()==null&&!memory.Unreadable,"manual retry");
        store.FailDelete=true;
        memory.Remember(false,default);
        Check(store.Value==First&&memory.Saved,"reported deletion after vault failure");
        Notice(memory);
        await api.VerifySession(client,First);
        store.FailDelete=false;
        store.FailWrite=true;
        memory.Accept(await client.VerifyLogin(Second,default),true,default);
        Check(memory.Saved&&store.Value==First,"failed replacement damaged original");
        Notice(memory);
        await api.VerifySession(client,Second);
        memory.Remember(false,default);
        memory.Accept(await client.VerifyLogin(First,default),true,default);
        Check(!memory.Saved&&store.Value==null,"reported a failed initial write as saved");
        Notice(memory);
        await api.VerifySession(client,First);
    }

    static async Task Unreadable()
    {
        var store=new Store(First){FailRead=true};
        var api=new Api();
        using var client=new NexusClient(api);
        var memory=new NexusClient.KeyMemory(client,store);
        memory.CheckSaved();
        Check(memory.Unreadable&&!memory.Saved&&api.Logins==0,"unreadable scan state");
        Notice(memory);
        memory.Accept(await client.VerifyLogin(Second,default),false,default);
        Check(store.Deletes==0&&store.Writes==0&&store.Value==First&&memory.Unreadable,
            "unchecked manual sign-in removed an unreadable key");
        await api.VerifySession(client,Second);
        store.FailDelete=true;
        memory.Remember(false,default);
        Check(memory.Unreadable&&store.Value==First,"failed removal lost recovery option");
        Notice(memory);
        store.FailDelete=false;
        memory.Remember(false,default);
        Check(!memory.Unreadable&&!memory.Saved&&store.Value==null,"explicit unreadable key removal");
        await api.VerifySession(client,Second);
        memory.CheckSaved();
        Notice(memory);
        memory.Remember(true,default);
        Check(!memory.Unreadable&&memory.Saved&&store.Value==Second,"successful replacement did not clear unreadable state");
    }

    static async Task StaleResponse()
    {
        string? changed=null;
        foreach(int status in new[]{200,401,429})
        foreach(string action in new[]{"replace","delete","disconnect"})
        {
            var store=new Store(First);
            var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var api=new Api{Status=status,DuringValidation=ct=>{started.TrySetResult();return release.Task.WaitAsync(ct);}};
            using var client=new NexusClient(api);
            var memory=new NexusClient.KeyMemory(client,store);
            using var guard=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var login=memory.Reconnect(guard.Token);
            await started.Task.WaitAsync(guard.Token);
            using var second=new NexusClient(new Api());
            var other=new NexusClient.KeyMemory(second,store);
            other.CheckSaved();
            try
            {
                if(action=="replace")other.Accept(await second.VerifyLogin(Second,guard.Token),true,guard.Token);
                else if(action=="delete")other.Remember(false,guard.Token);
                else client.Forget();
            }
            finally {release.TrySetResult();}
            Check(await login==null&&client.User==null&&api.Logins==1,"stale validation activated an old session");
            if(action!="disconnect")
            {
                string message=Notice(memory);
                changed??=message;
                Check(message==changed&&memory.Saved==(action=="replace"),"old server failure attributed to new credential");
            }
            else Check(memory.TakeNotice()==null,"stale warning after disconnect");
            Check(store.Value==(action=="replace"?Second:action=="delete"?null:First),"stale result changed saved key");
            await api.VerifySession(client,null);
            api.Status=200;
            if(action=="replace")Check(await memory.Reconnect(guard.Token) is {Name:"Fixture B"},"retry did not use replacement");
        }
    }

    internal static async Task Run()
    {
        await Restart();
        await Errors();
        await Unreadable();
        await StaleResponse();
    }
}
