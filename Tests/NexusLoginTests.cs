using System.Net;
using System.Text;
using System.Text.Json;
using Pywel;

internal static class NexusLoginTests
{
    const string Private = "synthetic-login-private";
    const string First = Private + ".one-1_2+/7=";
    const string Second = Private + ".two~3";
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    static void Check(bool value, string label)
    {
        if (!value) throw new InvalidOperationException("Nexus sign-in · " + label);
    }
    static void Public(string value) =>
        Check(!value.Contains(Private, StringComparison.Ordinal), "private data exposed");
    static async Task<T> Rejected<T>(Func<Task> work) where T : Exception
    {
        try { await work(); }
        catch (T ex)
        {
            Public(ex.ToString());
            Public(NexusLoginPolicy.LoginError(ex));
            return ex;
        }
        throw new InvalidOperationException("Nexus sign-in accepted an invalid request");
    }

    // A closed, in-memory transport. Unexpected destinations and extra requests always fail.
    sealed class Stub : HttpMessageHandler
    {
        public int Sent;
        public string? ExpectedKey;
        public bool Search;
        public Func<CancellationToken,Task<HttpResponseMessage>>? Reply;

        public void Respond(string key, string json, int status = 200)
        {
            Search = false;
            ExpectedKey = key;
            Reply = _ =>
            {
                var response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                if (status == 302) response.Headers.Location = new Uri("https://example.invalid/" + Private);
                return Task.FromResult(response);
            };
        }

        public async Task CheckSession(NexusClient client, string? key)
        {
            Search = true;
            ExpectedKey = key;
            int before = Sent;
            await client.Search("sample", "updated", 1, default);
            Check(Sent == before + 1, "session check request");
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent++;
            string path = Search ? "v3/mods/search" : "v1/users/validate.json";
            Check(request.Method == (Search ? HttpMethod.Post : HttpMethod.Get) &&
                request.RequestUri?.AbsoluteUri == "https://api.nexusmods.com/" + path,
                "unexpected destination or credential in URL");
            Check(request.Headers.Authorization == null && !request.Headers.Contains("Cookie") &&
                request.Headers.GetValues("Application-Name").Single() == "Pywel" &&
                request.Headers.GetValues("Application-Version").Single()==PywelBuild.Version &&
                request.Headers.UserAgent.ToString()==PywelBuild.UserAgent,
                "unexpected authentication or missing app identity");
            var auth = request.Headers.TryGetValues("apikey", out var values) ? values.ToArray() : [];
            Check(ExpectedKey == null ? auth.Length == 0 : auth is [var key] && key == ExpectedKey,
                "request used the wrong session");
            if (Search) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"data":{"mods":[]},"meta":{"total_count":0}}""")
            });
            Check(request.Content == null && Reply != null, "unsolicited credential submission");
            return Reply!(ct);
        }
    }

    static void Navigation()
    {
        Check(NexusLoginPolicy.ApplicationSlug() == null, "unregistered build should never claim an SSO identity");
        Check(NexusClient.KeysPage == "https://www.nexusmods.com/settings/api-keys" &&
            NexusLoginPolicy.SignInPage == "https://users.nexusmods.com/auth/sign_in" &&
            NexusLoginPolicy.TrustedPage(NexusClient.KeysPage) &&
            NexusLoginPolicy.TrustedPage(NexusLoginPolicy.SignInPage), "official login and key pages");
        foreach (var host in new[]{"nexusmods.com","www.nexusmods.com","users.nexusmods.com","next.nexusmods.com"})
        {
            string url = "HTTPS://" + host.ToUpperInvariant() + ":443/auth/" + Private + "?id=" + Private + "#" + Private;
            Check(NexusLoginPolicy.TrustedPage(url) && NexusLoginPolicy.Origin(url) == "https://" + host,
                "case, default TLS port and origin-only toolbar");
        }
        foreach (string? url in new string?[]
        {
            null, "", "about:blank", "javascript:alert(1)", "file:///index.html", "//www.nexusmods.com",
            "http://www.nexusmods.com:443/", "https://www.nexusmods.com:444/", "https://127.0.0.1/",
            "https://api.nexusmods.com/", "https://download.nexusmods.com/", "https://challenges.cloudflare.com/",
            "https://www.nexusmods.com.evil.invalid/", "https://notnexusmods.com/", "https://users.nexusmods.com./",
            "https://www.nexusmods.com@evil.invalid/", "https://other.invalid@users.nexusmods.com/",
            "https://@nexusmods.com/", "https://www.nexusmods.com%2Fevil.invalid/",
            "https://www.nexusmods.com\\@evil.invalid/", "https://www.nexusmods.com/\r\n"+Private,
            "https://evil.invalid/redirect?to=https://www.nexusmods.com/settings/api-keys",
            "https://www.nexusmods.com/" + new string('a',16384)
        })
            Check(!NexusLoginPolicy.TrustedPage(url) && NexusLoginPolicy.Origin(url) == "", "untrusted navigation");

        foreach (string home in new[]{"https://www.nexusmods.com/", "https://nexusmods.com", "https://www.nexusmods.com/games"})
            Check(!NexusLoginPolicy.IsHomeAfterSignIn(home,false) && NexusLoginPolicy.IsHomeAfterSignIn(home,true),
                "return to key settings only on the home page after login");
        foreach (string? other in new[]{null,NexusClient.KeysPage,NexusLoginPolicy.SignInPage,
            "https://users.nexusmods.com/", "https://www.nexusmods.com/sso?id="+Private,
            "https://www.nexusmods.com/?redirect_url="+Private, "https://www.nexusmods.com/games#"+Private,
            "https://example.invalid/games", "https://www.nexusmods.com/crimsondesert"})
            Check(!NexusLoginPolicy.IsHomeAfterSignIn(other,true), "unexpected home redirect");
    }

    public static async Task Run()
    {
        Navigation();
        var api = new Stub();
        using var client = new NexusClient(api);
        Check(client.User == null && api.Sent == 0, "new client is signed out");
        Check(NexusLoginPolicy.ValidKey(new string('A',12)) &&
            NexusLoginPolicy.ValidKey(new string('B',NexusLoginPolicy.MaxKeyLength)), "key size boundaries");
        foreach (string invalid in new[]{"", "short", new string('a',11), new string('x',NexusLoginPolicy.MaxKeyLength+1),
            "................", First+" space", First+"\r\ninjected: header", First+"汉",
            "https://www.nexusmods.com/"+Private, "nxm://crimsondesert/mods/1/files/2?key="+Private})
        {
            Check(!NexusLoginPolicy.ValidKey(invalid), "invalid key format");
            await Rejected<ArgumentException>(()=>client.VerifyLogin(invalid,default));
        }
        await Rejected<OperationCanceledException>(()=>client.VerifyLogin(First,new CancellationToken(true)));
        Check(api.Sent == 0, "invalid or cancelled input reached the transport");

        api.Respond(First, JsonSerializer.Serialize(new {name="Alpha",is_premium=true,key=First,email=Private}));
        var grant = await client.VerifyLogin("  "+First+"\n",default);
        Check(client.User == null && api.Sent == 1, "verification changed the session");
        Public(JsonSerializer.Serialize(grant,Web));
        Public(grant.ToString()!);
        await api.CheckSession(client,null);
        var account = grant.Accept(default);
        Check(account == new NexusClient.Account("Alpha",true) && client.User == account, "explicit acceptance");
        var dto = JsonSerializer.SerializeToElement(account,Web);
        Public(dto.GetRawText());
        Check(dto.EnumerateObject().Count()==2 && dto.GetProperty("name").GetString()=="Alpha" &&
            dto.GetProperty("premium").GetBoolean(), "only public account fields reach the UI");
        await Rejected<InvalidOperationException>(()=>Task.FromResult(grant.Accept(default)));
        await api.CheckSession(client,First);

        foreach (string invalid in new[]{"{"+Private, "{}", """{"name":"   "}""", """{"name":null}""",
            """{"data":{"name":"nested"}}""", """{"error":"denied","is_premium":true}""",
            """{"name":1234}""", """{"name":false}""", """{"name":["Alpha"]}""",
            JsonSerializer.Serialize(new {name="user\r\n"+Private}), JsonSerializer.Serialize(new {name=new string('x',201)}),
            JsonSerializer.Serialize(new {name=new string('x',200-Private.Length)+Second}),
            JsonSerializer.Serialize(new {name=Second}), JsonSerializer.Serialize(new {name="user "+Second})})
        {
            api.Respond(Second,invalid);
            await Rejected<InvalidDataException>(()=>client.VerifyLogin(Second,default));
            Check(client.User==account, "invalid account response replaced the session");
        }
        foreach (int status in new[]{302,400,401,403,429,500})
        {
            int count=api.Sent;
            api.Respond(Second,JsonSerializer.Serialize(new {message=Private}),status);
            var failure=await Rejected<NexusClient.AccessError>(()=>client.VerifyLogin(Second,default));
            Check(failure.Status==status && api.Sent==count+1 && client.User==account,
                "redirect, server refusal or rate limit changed the session");
            Public(NexusLoginPolicy.LoginError(new NexusClient.AccessError(Private,status)));
        }

        api.Reply = _ => throw new HttpRequestException(Private);
        await Rejected<IOException>(()=>client.VerifyLogin(Second,default));
        api.Reply = _ => throw new OperationCanceledException(Private);
        await Rejected<IOException>(()=>client.VerifyLogin(Second,default));
        Public(NexusLoginPolicy.LoginError(new IOException(Private)));
        using (var stop = new CancellationTokenSource())
        {
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            api.Reply = async ct =>
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite,ct);
                throw new InvalidOperationException("unexpected continuation");
            };
            var pending=client.VerifyLogin(Second,stop.Token);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
            stop.Cancel();
            await Rejected<OperationCanceledException>(()=>pending.WaitAsync(TimeSpan.FromSeconds(3)));
        }
        string secondReply = JsonSerializer.Serialize(new {name="Beta",is_premium=false,key=Second});
        api.Respond(Second,secondReply);
        var cancelled = await client.VerifyLogin(Second,default);
        await Rejected<OperationCanceledException>(()=>Task.FromResult(cancelled.Accept(new CancellationToken(true))));
        Check(client.User==account, "cancelling the native dialog changed the account");
        await api.CheckSession(client,First);

        api.Respond(Second,secondReply);
        var next = await client.VerifyLogin(Second,default);
        Check(client.User==account, "a pending account replaced the active one");
        await api.CheckSession(client,First);
        Check(next.Accept(default)==new NexusClient.Account("Beta",false), "account switch");
        await api.CheckSession(client,Second);
        client.Forget();
        Check(client.User==null, "disconnect retained public account");
        await api.CheckSession(client,null);
        await Rejected<InvalidOperationException>(()=>Task.FromResult(next.Accept(default)));
        Check(client.User==null, "old confirmation reused after disconnect");
    }
}
