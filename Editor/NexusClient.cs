using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class NexusClient : IDisposable
{
    public const int DmmId = 633;
    public const string KeysPage = "https://www.nexusmods.com/settings/api-keys";
    const string Domain = "crimsondesert";
    const string Service = "https://api.nexusmods.com/";
    const string Game = "v3/games/" + Domain;
    public static string Page(int id) => $"https://www.nexusmods.com/{Domain}/mods/{id}?tab=files";
    internal sealed record Account(string Name, bool Premium);
    internal sealed record Mod(int Id, string Uid, string Name, string Author, string Version, string Summary,
        long Downloads, DateTimeOffset? Updated, long Primary = 0, bool AllowsManager = false, string PrimaryUid = "",
        PageInfo? Details = null,bool MultipleMainFiles=false,string Category="",long Endorsements=0,
        bool Adult=false,bool Locked=false);
    internal sealed record Group(string Id, string Name, DateTimeOffset? Updated);
    internal sealed record Release(int ModId, string Group, long FileId, string Name, string Version, string Category,
        bool Primary, bool Allowed, string Scan, long Size, DateTimeOffset? Uploaded,decimal? Position=null)
    {
        public bool CanDownload => Allowed && Scan == "cleared" && Category is "main" or "optional" or "update" or "miscellaneous";
    }
    internal sealed record Results(Mod[] Mods, int Page, bool Next);
    internal sealed class AccessError(string message, int status) : IOException(message)
    {
        public int Status { get; } = status;
    }
    readonly HttpClient client;
    string? apiKey;
    public Account? User { get; private set; }

    public NexusClient(HttpMessageHandler? handler = null)
    {
        client = new(handler ?? new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
        }) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(PywelBuild.UserAgent);
    }
    public void Dispose() { Forget(); client.Dispose(); }
    public void Forget() { User = null; apiKey = null; ResetCatalog(); ResetAdultSession(); }

    internal static int ParseId(string? input)
    {
        if (input == null) return 0;
        var s = input.Trim().TrimStart('#');
        if (Uri.TryCreate(s, UriKind.Absolute, out var url))
        {
            if (url.Scheme != "https" || url.Host is not ("www.nexusmods.com" or "nexusmods.com") ||
                !url.IsDefaultPort || url.UserInfo.Length != 0) return 0;
            string[] parts = url.AbsolutePath.Trim('/').Split('/');
            if (parts.Length < 3 || !parts[0].Equals(Domain, StringComparison.OrdinalIgnoreCase) || parts[1] != "mods") return 0;
            s = parts[2];
        }
        return int.TryParse(s, out int id) && id > 0 ? id : 0;
    }

    static JsonElement Field(JsonElement j, string name) =>
        j.ValueKind == JsonValueKind.Object && j.TryGetProperty(name, out var p) ? p : default;
    static string Str(JsonElement j, string name, int limit = 200)
    {
        var v = Field(j,name);
        var s = v.ValueKind is JsonValueKind.Number or JsonValueKind.String ? v.ToString() : "";
        return s[..Math.Min(s.Length,limit)];
    }
    static long Num(JsonElement j, string name) => long.TryParse(Str(j,name),out var n) ? n : 0;
    static bool Flag(JsonElement j, string name) => Field(j,name).ValueKind == JsonValueKind.True;
    static DateTimeOffset? Time(JsonElement j, string name) =>
        DateTimeOffset.TryParse(Str(j,name), out var t) ? t : null;
    static JsonElement.ArrayEnumerator List(JsonElement data, string key) =>
        Field(data,key).ValueKind == JsonValueKind.Array ? Field(data,key).EnumerateArray() : throw BadData();
    static InvalidDataException BadData() => new(Pick("Nexus 返回的内容不完整，请稍后重试。","Unexpected Nexus response. Try again later."));
    static bool IsUid(string s) => s.Length is > 0 and <= 96 && s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_');
    static decimal? Rank(JsonElement file)=>decimal.TryParse(Str(file,"position"),
        System.Globalization.NumberStyles.AllowDecimalPoint|System.Globalization.NumberStyles.AllowLeadingSign,
        System.Globalization.CultureInfo.InvariantCulture,out var value)?value:null;
    static AccessError Error(int code) => new(code switch
    {
        401 => Pick("请连接 Nexus 或更新 API 密钥。","Connect to Nexus or update your API key."),
        403 => Pick("Nexus 拒绝了访问。请在网站核对账号权限和文件状态。若网站允许下载，可使用签发的 NXM 链接。","Nexus denied access. Check account permissions and file status. Use a signed NXM link only if offered by the site."),
        404 => Pick("Nexus 找不到此项目或文件。","Nexus could not find this mod or file."),
        410 => Pick("下载授权已过期，请从 Nexus 获取新链接。","The download authorization expired. Get a new link from Nexus."),
        429 => Pick("已达到 Nexus 请求上限，请稍后重试。","Nexus rate limit reached. Try again later."),
        451 => Pick("请先在 Nexus 网站核对访问条件。","Check the access requirements on the Nexus website."),
        _ => Pick($"Nexus 请求失败（HTTP {code}）。",$"Nexus request failed (HTTP {code}).")
    },code);

    async Task<JsonElement> Api(string endpoint, CancellationToken token, object? body=null, string? key=null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        using var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, Service + endpoint);
        request.Headers.Add("Application-Name", "Pywel");
        request.Headers.Add("Application-Version",PywelBuild.Version);
        request.Headers.Add("Accept","application/json");
        if ((key ?? apiKey) is { } auth) request.Headers.Add("apikey",auth);
        if (body != null) request.Content = JsonContent.Create(body);
        try
        {
            using var response = await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if(response.StatusCode==HttpStatusCode.BadRequest && endpoint.Contains("/download-link?key=",StringComparison.Ordinal))
                throw new AccessError(Pick("NXM 授权无效，请从 Nexus 获取此文件的新链接。","Invalid NXM authorization. Obtain a fresh link for this file."),400);
            if (!response.IsSuccessStatusCode) throw Error((int)response.StatusCode);
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            await CopyLimited(input,buffer,8 << 20,timeout.Token);
            using var doc = JsonDocument.Parse(buffer.ToArray());
            return doc.RootElement.Clone();
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !token.IsCancellationRequested)
        {
            throw new IOException(Pick("无法连接 Nexus，请检查网络后重试。","Nexus is unreachable. Check your connection and retry."));
        }
        catch (JsonException) { throw BadData(); }
    }

    // Verify first, commit only after the user has completed the native dialog.
    // No secret is exposed as a public property, in logs or in the WebView response.
    internal sealed class VerifiedLogin(NexusClient owner, string key, Account account)
    {
        string? pending=key;
        internal Account Accept(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            owner.apiKey=Interlocked.Exchange(ref pending,null)??throw new InvalidOperationException();
            owner.User=account;
            owner.ResetCatalog();
            owner.ResetAdultSession();
            return account;
        }
    }
    internal async Task<VerifiedLogin> VerifyLogin(string key,CancellationToken token)
    {
        key = key.Trim();
        if (!NexusLoginPolicy.ValidKey(key))
            throw new ArgumentException(Pick("请复制完整的 Nexus API 密钥。请勿输入密码或链接。",
                "Copy the complete Nexus API key. Do not enter a password or link."));
        token.ThrowIfCancellationRequested();
        var user = await Api("v1/users/validate.json",token,key:key);
        var field=Field(user,"name");
        if(field.ValueKind!=JsonValueKind.String||field.GetString() is not {Length:>0 and <=200} name||
            string.IsNullOrWhiteSpace(name)||name.Any(char.IsControl)||name.Contains(key,StringComparison.Ordinal))throw BadData();
        token.ThrowIfCancellationRequested();
        return new(this,key,new Account(name,Flag(user,"is_premium")));
    }
    public async Task<Account> Connect(string key, CancellationToken token) =>
        (await VerifyLogin(key,token)).Accept(token);

    // Retain only the current public search's paging tokens in memory. Matching DMM names
    // uses independent, one-page requests and never disturbs the visible search.
    readonly Dictionary<int,string> cursors=[];
    (string Query,string Sort) browsing;
    public Task<Results> Search(string q,string sort,int page,CancellationToken token)=>
        SearchPage(q,sort,page,token,false);
    public Task<Results> Browse(string q,string sort,int page,CancellationToken token)=>
        SearchPage(q,sort,page,token,true);
    async Task<Results> SearchPage(string q,string sort,int page,CancellationToken token,bool browse)
    {
        q = q.Trim();
        if (ParseId(q) is > 0 and var id) return new([VisibleSummary(await ReadDetail(id,token,true))],1,false);
        if (q.Length > 100 || q.Length == 1 || q.Contains("://",StringComparison.Ordinal))
            throw new ArgumentException(Pick("输入至少两个字符的关键词、MOD 编号或《红色沙漠》Nexus 链接。",
                "Use at least two characters, a mod ID or a Crimson Desert Nexus link."));
        const int count=20;
        if(page<1 || !browse&&page>100)throw BadData();
        var session=catalog;
        object paging=new{type="page",page,page_size=count};
        if(browse)
        lock(cursors)
        {
            CheckSession(session,token);
            if(page==1)paging=new{type="cursor",page_size=count};
            else if(browsing==(q,sort) && cursors.TryGetValue(page,out var cursor))
                paging=new{type="cursor",page_size=count,cursor};
            else throw new InvalidOperationException(Pick("搜索条件已改变，请重新搜索。","The search changed. Start a new search."));
        }
        var query=new Dictionary<string,object>
        {
            ["filters"]=new{games=new[]{Domain}},
            ["sort"]=new{field=sort is "downloads" or "endorsements" or "new" ? sort : "updated"},
            ["pagination"]=paging
        };
        if(q.Length>0) query["query"]=q;
        var data=await Api("v3/mods/search",token,query);
        CheckSession(session,token);
        var mods=SearchMods(data).Take(count).Select(VisibleSummary).ToArray();
        var meta=Field(data,"meta");
        if(browse)
        lock(cursors)
        {
            CheckSession(session,token);
            if(page==1){browsing=(q,sort);cursors.Clear();}
            var next=Str(meta,"next_cursor",513);
            if(next.Length>512)throw BadData();
            if(next!="")cursors[page+1]=next;
            return new(mods,page,next.Length>0 && mods.Length>0);
        }
        var total = Num(meta,"total_count");
        return new(mods,page,page<100 && (total>0 ? page*count<total : mods.Length==count));
    }

    public async Task<Mod> Detail(int id,CancellationToken token)
    {
        var session=catalog;
        var item=await ReadDetail(id,token,false);
        // The v3 detail response can omit both the search summary and the update
        // timestamp. Use only a matching row fetched natively for this account.
        if(session.Displayed.FirstOrDefault(row=>row.Id==id&&row.Uid==item.Uid) is { } row)
            item=item with {Summary=row.Summary,Updated=item.Updated??row.Updated,Adult=item.Adult||row.Adult};
        var visible=await VisibleDetail(item,token);
        CheckSession(session,token);
        return PrepareTranslation(visible);
    }

    async Task<Mod> ReadDetail(int id,CancellationToken token,bool summaryOnly)
    {
        if (id<=0) throw BadData();
        var session=catalog;
        JsonElement m;
        try { m=Field(await Api($"{Game}/mods/{id}",token),"data"); }
        catch(AccessError error) when(error.Status==451||error.Status==403&&KnownAdult(id))
        {
            CheckSession(session,token);
            Withhold(id);
            throw;
        }
        CheckSession(session,token);
        var primary=Field(m,"main_file_version");
        if (Num(m,"game_scoped_id")!=id || !IsUid(Str(m,"id")) || Str(m,"status")!="published") throw BadData();
        return new(id,Str(m,"id"),Str(m,"name"),Str(m,"author"),Str(m,"version"),"",
            Num(Field(m,"stats"),"downloads"),Time(m,"updated_at"),Num(primary,"game_scoped_id"),Flag(primary,"supports_mod_managers"),
            Str(primary,"id"),summaryOnly?null:ReadPage(id,m),Num(primary,"count")>1,
            CategoryName(m),Num(Field(m,"stats"),"endorsements"),Flag(m,"adult_content"));
    }
    public async Task<Group[]> Groups(Mod mod,CancellationToken token)
    {
        RequireApproved(mod);
        if (User == null) throw Error(401);
        if (!IsUid(mod.Uid)) throw BadData();
        var result=Field(await Api($"v3/mods/{mod.Uid}/files",token),"data");
        return List(result,"mod_files").Where(f=>Flag(f,"is_active") && IsUid(Str(f,"id")))
            .Select(f=>new Group(Str(f,"id"),Str(f,"name"),Time(f,"last_file_uploaded_at"))).ToArray();
    }
    public async Task<Release[]> Releases(Mod mod,Group group,CancellationToken token)
    {
        RequireApproved(mod);
        if (User == null) throw Error(401);
        if (!IsUid(group.Id)) throw BadData();
        var result=Field(await Api($"v3/mod-files/{group.Id}/versions",token),"data");
        return List(result,"versions").Where(f=>Str(Field(f,"file"),"id")==group.Id &&
                Num(f,"game_scoped_id")>0 && Str(f,"category") is "main" or "update" or "optional" or "miscellaneous")
            .Select(f=>ReadRelease(mod,f))
            .OrderByDescending(f=>f.Position).ThenByDescending(f=>f.Uploaded).ToArray();
    }

    static Release ReadRelease(Mod mod,JsonElement f) => new(mod.Id,Str(Field(f,"file"),"id"),
        Num(f,"game_scoped_id"),Str(f,"name"),Str(f,"version"),Str(f,"category"),
        Flag(f,"is_primary") || Num(f,"game_scoped_id")==mod.Primary,Flag(f,"supports_mod_managers"),
        Str(f,"security_scan_status"),Num(f,"size_in_bytes"),Time(f,"uploaded_at"),Rank(f));

    public async Task<Release?> Primary(Mod mod,CancellationToken token)
    {
        RequireApproved(mod);
        if(User==null) throw Error(401);
        if(!IsUid(mod.PrimaryUid) || mod.Primary<=0)return null;
        var f=Field(await Api($"v3/mod-file-versions/{mod.PrimaryUid}",token),"data");
        var item=ReadRelease(mod,f);
        if(item.FileId!=mod.Primary || !IsUid(item.Group))throw BadData();
        return item;
    }

    // Never store a signed NXM URL or forward it to the CDN.
    internal static string SignedQuery(string? nxm, Release file, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(nxm)) return "";
        static ArgumentException Invalid() => new(Pick("请使用与所选文件对应且未过期的 Nexus NXM 链接。",
            "Use an unexpired Nexus NXM link for the selected file."));
        if (nxm.Length>4096 || !Uri.TryCreate(nxm.Trim(),UriKind.Absolute,out var uri) ||
            uri.Scheme!="nxm" || uri.Host!=Domain || !uri.IsDefaultPort || uri.UserInfo!="" ||
            uri.AbsolutePath.TrimEnd('/')!=$"/mods/{file.ModId}/files/{file.FileId}") throw Invalid();
        var q=System.Web.HttpUtility.ParseQueryString(uri.Query);
        if(q["key"] is not {Length: >0 and <=1024} key ||
            !long.TryParse(q["expires"],out var expires) || expires<=now.ToUnixTimeSeconds()) throw Invalid();
        return $"?key={Uri.EscapeDataString(key)}&expires={expires}";
    }

    public async Task Download(Release file, string? signed, string output, CancellationToken token, Action<long,long>? progress=null)
    {
        RequireApproved(file.ModId);
        if(User==null) throw Error(401);
        if(!file.CanDownload || file.Size<1 || file.Size>ModArchive.MaxDownload)
            throw new InvalidDataException(Pick("此文件不允许直接安装、扫描尚未通过或文件过大。","Manager downloads are unavailable, the security scan is incomplete or the file is too large."));
        var data=Field(await Api($"{Game}/mod-file-versions/{file.FileId}/download-link"+
            SignedQuery(signed,file,DateTimeOffset.UtcNow),token),"data");
        var link=List(data,"links").Select(x=>Str(x,"url",8192)).FirstOrDefault(Cdn);
        if(link==null) throw BadData();
        await FetchMod(link,output,file.Size,token,progress);
    }
    internal static bool Cdn(string link) => Uri.TryCreate(link,UriKind.Absolute,out var u) && u.Scheme=="https" &&
        u.UserInfo.Length==0 && u.IsDefaultPort && (u.IdnHost.EndsWith(".nexus-cdn.com",StringComparison.OrdinalIgnoreCase) ||
        u.IdnHost.EndsWith(".nexusmods.com",StringComparison.OrdinalIgnoreCase) || u.IdnHost=="nexus-cdn.com");

    internal async Task Fetch(string link,string output,long size,Func<string,bool> allowed,CancellationToken token,Action<long,long>? progress=null)
    {
        using var timeout=new TransferWatch(TransferIdleTimeout,token);
        for(int i=0;i<5 && allowed(link);i++)
        {
            // No apikey, cookie or bearer header is set on this request.
            using var res=await client.GetAsync(link,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if((int)res.StatusCode is >=300 and <400 && res.Headers.Location is { } next)
            {
                link=new Uri(new Uri(link),next).AbsoluteUri;
                continue;
            }
            if(!res.IsSuccessStatusCode) throw Error((int)res.StatusCode);
            timeout.Advance();
            if(res.Content.Headers.ContentLength is { } len && len!=size) throw BadData();
            await using var from=await res.Content.ReadAsStreamAsync(timeout.Token);
            await using var to=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true);
            await CopyLimited(from,to,size,timeout.Token,progress,timeout.Advance);
            if(to.Length!=size) throw BadData();
            return;
        }
        throw BadData();
    }
    internal static async Task CopyLimited(Stream source,Stream dest,long max,CancellationToken ct,Action<long,long>? progress=null,
        Action? received=null)
    {
        var buffer=new byte[81920];
        long total=0, last=0;
        int count;
        while((count=await source.ReadAsync(buffer,ct))>0)
        {
            total+=count;
            if(total>max) throw BadData();
            received?.Invoke();
            await dest.WriteAsync(buffer.AsMemory(0,count),ct);
            if(total-last>=1<<20 || total==max){last=total; NotifyTransfer(progress,total,max);}
        }
        ct.ThrowIfCancellationRequested();
    }
}
