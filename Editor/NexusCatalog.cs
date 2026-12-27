using System.Text.Json;
using System.Text.RegularExpressions;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class NexusClient
{
    internal sealed record Listing(Mod[] Mods,int Page,bool Next,string[] Categories,int Total,bool Partial);
    const int Screen=20, SearchBatch=100, BatchesPerRequest=30;
    const string NoCategory="Uncategorized";
    static string CategoryName(JsonElement mod)
    {
        var name=Str(Field(mod,"category"),"name",256).Trim();
        return name.Length==0?NoCategory:name;
    }

    // V3 search and detail use different fields for the adult flag, author and counters.
    static IEnumerable<Mod> SearchMods(JsonElement response)=>List(Field(response,"data"),"mods")
        .Where(m=>Str(Field(m,"game"),"domain_name")==Domain && Num(m,"game_scoped_id") is >0 and <=int.MaxValue)
        .Select(m=>new Mod((int)Num(m,"game_scoped_id"),Str(m,"id"),Str(m,"name"),
            Str(Field(m,"author"),"name"),Str(m,"version"),Str(m,"summary",600),Num(m,"downloads"),Time(m,"updated_at"),
            Category:CategoryName(m),Endorsements:Num(m,"endorsements"),Adult:Flag(m,"adult")));

    // Cursor requests must keep the original sort, direction and filters. A frozen local
    // ranking is extended only on explicit request, never as a side effect of changing pages.
    sealed class Feed(string query,string sort,string direction)
    {
        public readonly string Query=query, Sort=sort, Direction=direction;
        public readonly List<Mod> Rows=[];
        public readonly HashSet<int> Ids=[];
        public readonly HashSet<string> Cursors=[];
        public DateTimeOffset LastUsed=DateTimeOffset.UtcNow;
        public string? Next;
        public int Total;
        public bool Started,Frozen;
        public bool Complete=>Started && Next==null;
    }
    sealed class CatalogState
    {
        public readonly List<Feed> Recent=[];
        public Mod[] Displayed=[];
        public readonly HashSet<string> Categories=new(StringComparer.OrdinalIgnoreCase);
        public DateTimeOffset CategoryExpiry;
    }
    readonly SemaphoreSlim catalogReader=new(1,1);
    volatile CatalogState catalog=new();

    void ResetCatalog()
    {
        catalog=new();
        gallery=null;
        lock(cursors){browsing=default;cursors.Clear();}
    }
    void CheckSession(CatalogState current,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(!ReferenceEquals(current,catalog))throw new InvalidOperationException(
            Pick("Nexus 登录状态已变更，请重新搜索。","Nexus sign-in changed. Search again."));
    }

    async Task FetchBatch(CatalogState state,Feed feed,CancellationToken ct)
    {
        CheckSession(state,ct);
        var page=new Dictionary<string,object>{{"type","cursor"},{"page_size",SearchBatch}};
        if(feed.Next!=null)page.Add("cursor",feed.Next);
        var body=new Dictionary<string,object>
        {
            // Nexus applies the caller's own content restrictions and age verification.
            ["filters"]=new{games=new[]{Domain}},
            ["sort"]=new{field=feed.Sort,direction=feed.Direction},
            ["pagination"]=page
        };
        if(feed.Query!="")body.Add("query",feed.Query);
        var result=await Api("v3/mods/search",ct,body);
        CheckSession(state,ct);
        var meta=Field(result,"meta");
        string next=Str(meta,"next_cursor",513);
        var mods=SearchMods(result).Take(SearchBatch+1).ToArray();
        if(mods.Length>SearchBatch || next.Length>512 || next!="" &&
            (mods.Length==0 || !feed.Cursors.Add(next)))throw BadData();
        foreach(var mod in mods)
            if(feed.Ids.Add(mod.Id))feed.Rows.Add(mod);
        feed.Next=next==""?null:next;
        feed.Started=true;
        feed.Total=feed.Complete?feed.Rows.Count:(int)Math.Clamp(Num(meta,"total_count"),feed.Rows.Count+1L,int.MaxValue);
    }

    async Task GameCategories(CatalogState state,CancellationToken ct)
    {
        // This legacy metadata route requires a key. Anonymous catalogs use V3 search
        // categories and can request all remaining categories with the expand option.
        CheckSession(state,ct);
        if(User==null || state.CategoryExpiry>DateTimeOffset.UtcNow)return;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            var game=await Api($"v1/games/{Domain}.json",deadline.Token);
            CheckSession(state,ct);
            if(Str(game,"domain_name") is not ("" or Domain))throw BadData();
            var categories=List(game,"categories").Take(512).Select(c=>Str(c,"name",256).Trim())
                .Where(name=>name!="").ToArray();
            state.Categories.Clear();
            state.Categories.UnionWith(categories);
            state.CategoryExpiry=DateTimeOffset.UtcNow.AddMinutes(30);
        }
        catch(Exception e) when(!ct.IsCancellationRequested&&e is IOException or InvalidDataException or OperationCanceledException)
        {
            // Optional metadata must not turn a successful V3 search into a failed search.
            state.CategoryExpiry=DateTimeOffset.UtcNow.AddMinutes(5);
        }
    }

    static readonly Regex TermPattern=new(@"[\p{L}\p{M}\p{Nd}]+",RegexOptions.NonBacktracking);
    static string[] Terms(string value)=>TermPattern.Matches(value).Select(m=>m.Value)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    static double Score(Mod mod,string query,string[] terms,bool overall)
    {
        // Exact title, leading phrase, interior phrase, then whole-term coverage. Logarithmic
        // popularity in Overall gives endorsements more weight than raw download counts.
        const StringComparison comparison=StringComparison.OrdinalIgnoreCase;
        double score=mod.Name.Equals(query,comparison)?1000:mod.Name.StartsWith(query,comparison)?350:
            mod.Name.Contains(query,comparison)?200:0;
        if(terms.Length>0)
        {
            var words=Terms(mod.Name);
            score+=150d*terms.Count(t=>words.Contains(t,StringComparer.OrdinalIgnoreCase))/terms.Length;
        }
        score+=30d*query.Length/Math.Max(query.Length,mod.Name.Length);
        if(overall)score+=20*Math.Log10(1d+Math.Max(0,mod.Downloads))+40*Math.Log10(1d+Math.Max(0,mod.Endorsements));
        return score;
    }

    static IEnumerable<Mod> Ranked(IEnumerable<Mod> mods,Feed feed,string sort,string direction)
    {
        if(sort==feed.Sort)return direction==feed.Direction?mods:mods.Reverse();
        var terms=Terms(feed.Query);
        IOrderedEnumerable<Mod> ordered=sort switch
        {
            "downloads"=>mods.OrderBy(m=>m.Downloads),
            "endorsements"=>mods.OrderBy(m=>m.Endorsements),
            "updated"=>mods.OrderBy(m=>m.Updated),
            _=>mods.OrderBy(m=>Score(m,feed.Query,terms,sort=="overall"))
        };
        var stable=ordered.ThenBy(m=>m.Id);
        return direction=="asc"?stable:stable.Reverse();
    }

    // Individual v3 mod pages have no updated_at. Match the two Nexus identifiers
    // before using a date from a catalog row. A title alone is never sufficient.
    async Task<Mod> WithCatalogDate(CatalogState state,Mod item,bool refresh,CancellationToken ct)
    {
        if(item.Updated!=null||!IsUid(item.Uid))return item;
        bool Same(Mod m)=>m.Id==item.Id&&m.Uid==item.Uid;
        var cutoff=DateTimeOffset.UtcNow.AddMinutes(-5);
        var row=refresh?null:state.Recent.Where(f=>f.LastUsed>=cutoff).SelectMany(f=>f.Rows).FirstOrDefault(Same);
        if(row==null && !refresh)row=state.Displayed.FirstOrDefault(Same);
        var title=item.Name.Trim();
        if(row==null&&title.Length>=2)
        {
            if(title.Length>100)title=title[..(char.IsHighSurrogate(title[99])?99:100)];
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                var lookup=new Feed(title,"updated","desc");
                await FetchBatch(state,lookup,deadline.Token);
                row=lookup.Rows.FirstOrDefault(Same);
            }
            catch(AccessError error) when(error.Status is 401 or 403 or 429 or 451){throw;}
            catch(Exception e) when(!ct.IsCancellationRequested&&e is IOException or InvalidDataException or OperationCanceledException)
            {
                // Missing optional metadata must not turn a real ID into an empty result.
            }
        }
        return row==null?item:item with {Updated=row.Updated,Summary=row.Summary,Adult=item.Adult||row.Adult};
    }

    internal async Task<Listing> Catalog(string query,string sort,string direction,string category,int page,
        bool refresh,CancellationToken ct,bool expand=false,Action<int,int>? progress=null)
    {
        query=query.Trim();
        category=category.Trim();
        if(category=="*"){expand=true;category="";}
        int id=ParseId(query);
        if(id==0&&(query.Length>100 || query.Length==1 || query.Contains("://",StringComparison.Ordinal)))
            throw new ArgumentException(Pick("请输入至少两个字符、MOD 编号或《红色沙漠》Nexus 链接。",
                "Use at least two characters, a mod ID or a Crimson Desert Nexus link."));
        if(page<1 || page>int.MaxValue/Screen || category.Length>256)throw BadData();
        direction=direction=="asc"?"asc":"desc";
        bool score=query!="" && sort is "overall" or "relevance";
        if(!score && sort is not ("downloads" or "endorsements" or "updated"))sort="updated";
        bool local=expand||category!=""||score;
        bool Matches(Mod m)=>category==""||category.Equals(m.Category,StringComparison.OrdinalIgnoreCase);
        var state=catalog;
        await catalogReader.WaitAsync(ct);
        try
        {
            CheckSession(state,ct);
            if(id>0)
            {
                var item=await ReadDetail(id,ct,true);
                CheckSession(state,ct);
                item=await WithCatalogDate(state,item,refresh,ct);
                CheckSession(state,ct);
                state.Displayed=[item];
                Mod[] result=Matches(item)?[VisibleSummary(item)]:[];
                return new(result,1,false,[item.Category],result.Length,false);
            }
            var now=DateTimeOffset.UtcNow;
            state.Recent.RemoveAll(f=>now-f.LastUsed>TimeSpan.FromMinutes(5)||refresh&&f.Query==query);
            var candidates=state.Recent.Where(f=>f.Query==query)
                .OrderByDescending(f=>f.Complete).ThenByDescending(f=>f.Rows.Count);
            var feed=candidates.FirstOrDefault(f=>f.Complete||f.Frozen||local||f.Sort==sort&&f.Direction==direction)
                ??new Feed(query,score?"downloads":sort,score?"desc":direction);
            state.Recent.Remove(feed);
            state.Recent.Insert(0,feed);
            if(state.Recent.Count>4)state.Recent.RemoveAt(4);

            if(!feed.Frozen||expand)
            {
                int batches=0;
                while(!feed.Complete && (local||feed.Rows.Count<page*Screen) && batches++<BatchesPerRequest)
                {
                    await FetchBatch(state,feed,ct);
                    if(local)progress?.Invoke(feed.Rows.Count,feed.Total);
                }
                feed.Frozen=!feed.Complete && (local||feed.Rows.Count<page*Screen);
            }
            await GameCategories(state,ct);
            CheckSession(state,ct);
            feed.LastUsed=DateTimeOffset.UtcNow;
            var categories=state.Categories.Concat(state.Recent.SelectMany(f=>f.Rows).Select(m=>m.Category))
                .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            var filtered=feed.Rows.Where(Matches).ToArray();
            int total=category==""&&!feed.Frozen?feed.Total:filtered.Length;
            page=Math.Min(page,1+Math.Max(0,filtered.Length-1)/Screen);
            state.Displayed=Ranked(filtered,feed,sort,direction).Skip((page-1)*Screen).Take(Screen).ToArray();
            var rows=state.Displayed.Select(VisibleSummary).ToArray();
            CheckSession(state,ct);
            return new(rows,page,page*Screen<total, categories,total,feed.Frozen);
        }
        finally {catalogReader.Release();}
    }
}
