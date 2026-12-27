using System.Text;
using System.Text.RegularExpressions;
using static CDSE.Core.Saves.Lang;
using static Pywel.ModFiles;

namespace Pywel;

internal sealed partial class ModManager
{
    internal sealed record Candidate(int Id,string Name,string Author,string Version,bool Exact,bool SameAuthor,
        bool Adult=false,bool Locked=false,string Uid="");
    internal sealed record MatchRow(string Key,string Title,string Author,string Digest,Candidate[] Candidates,int Suggested,string? Error);
    internal sealed record MatchSet(string Ticket,MatchRow[] Matches);
    internal sealed record Selection(string Key,int ModId);
    MatchSet? suggestions;

    internal static string Canonical(string text) => new(text.Normalize(NormalizationForm.FormKC)
        .Where(c=>char.IsLetterOrDigit(c) || c is '+' or '#').Select(char.ToUpperInvariant).ToArray());

    // Only public-facing registry titles are search terms. Never send local file paths, config or hashes.
    internal static string[] RegistryQueries(string title)
    {
        title=title.Normalize(NormalizationForm.FormKC).Trim();
        if(title.Length is <2 or >200 || title.Any(char.IsControl)||title.IndexOfAny(['\\','/',':','?','&','='])>=0)return [];
        var separate=Regex.Replace(title,@"(?<=[\p{Ll}\d])(?=\p{Lu})|(?<=\p{Lu})(?=\p{Lu}\p{Ll})"," ");
        separate=Regex.Replace(separate,@"[\s._\-–—]+"," ").Trim();
        var shortName=Regex.Split(title,@"\s+[-–—|]\s+|\s*[\(\[]|\s+[vV]?\d+\.\d+")[0].Trim();
        return new[]{title,separate,shortName}.Distinct(Ignore)
            .Where(q=>q.Length is >=2 and <=100 && q.Any(char.IsLetter) && NexusClient.ParseId(q)==0).ToArray();
    }

    public async Task<MatchSet> Matches(string key,CancellationToken ct,Action<Progress> report)
    {
        suggestions=null;
        var scan=Inspect();
        var local=(key.Length==0?scan.Items:[Item(scan,key)]).Where(m=>
            m.NexusId==0 && (key.Length!=0||!m.SkipMatch) && m.RegisteredName!=null && !m.Conflict &&
            m.DmmSource!=null && m.Kind is "asi" or "data").ToArray();
        var cache=new Dictionary<string,NexusClient.Results>(Ignore);
        var matches=new List<MatchRow>();
        for(int i=0;i<local.Length;i++)
        {
            ct.ThrowIfCancellationRequested();
            var item=local[i];
            string title=item.RegisteredName!,author=item.RegisteredAuthor??"";
            report(new(title,i+1,local.Length));
            var options=new Dictionary<int,Candidate>();
            string? error=null;
            bool limited=false,incomplete=false;
            try
            {
                foreach(var query in RegistryQueries(title))
                {
                    if(!cache.TryGetValue(query,out var results))
                    {
                        results=await nexus.Search(query,"endorsements",1,ct);
                        cache.Add(query,results);
                    }
                    incomplete|=results.Next;
                    foreach(var mod in results.Mods)
                    {
                        var exact=!mod.Locked&&Canonical(mod.Name)==Canonical(title);
                        options.TryAdd(mod.Id,new(mod.Id,mod.Name,mod.Author,mod.Version,exact,
                            author!="" && Canonical(author)==Canonical(mod.Author),mod.Adult,mod.Locked,mod.Uid));
                    }
                    // Further variants still require explicit confirmation. They never auto-link.
                    if(options.Values.Any(c=>c.Exact)||options.Count>=20)break;
                }
            }
            catch(IOException e) when(!ct.IsCancellationRequested)
            {
                error=e.Message;
                limited=e is NexusClient.AccessError{Status:401 or 429};
            }
            var choices=options.Values.OrderByDescending(x=>x.Exact).ThenByDescending(x=>x.SameAuthor).Take(20).ToArray();
            var exactMatches=options.Values.Where(x=>x.Exact).ToArray();
            int preferred=!incomplete && !options.Values.Any(c=>c.Locked) && exactMatches is [var hit] &&
                (author==""||hit.SameAuthor) && error==null ? hit.Id:0;
            matches.Add(new(item.Key,title,author,item.Digest,choices,preferred,error));
            if(limited)break;
        }
        return suggestions=new(Guid.NewGuid().ToString("N"),matches.ToArray());
    }

    public async Task<ModReport> LinkMatches(string ticket,Selection[] choices,CancellationToken ct)
    {
        if(suggestions==null || ticket!=suggestions.Ticket || choices.Length>suggestions.Matches.Length)throw Changed();
        var state=Read();
        string start=StateHash;
        var validated=new Dictionary<string,(MatchRow row,int id)>(Ignore);
        foreach(var entry in choices)
        {
            var row=suggestions.Matches.SingleOrDefault(x=>Ignore.Equals(x.Key,entry.Key))??throw Changed();
            var choice=row.Candidates.SingleOrDefault(x=>x.Id==entry.ModId)??throw Changed();
            if(!validated.TryAdd(entry.Key,(row,choice.Id)))throw Changed();
            var mod=await nexus.AllowedDetail(choice.Id,ct);
            // The search author is the uploader. The page author is a free-form credit.
            if(mod.Id!=choice.Id||(choice.Locked?string.IsNullOrEmpty(choice.Uid)||mod.Uid!=choice.Uid:
                !Ignore.Equals(mod.Name,choice.Name)))throw Changed();
        }
        var current=Inspect();
        foreach(var (key,(row,id)) in validated)
        {
            var item=Item(current,key);
            if(item.Conflict||item.NexusId>0||item.Digest!=row.Digest || item.RegisteredName!=row.Title ||
                (item.RegisteredAuthor??"")!=row.Author)throw Changed();
            SetLink(state,item,id);
        }
        ct.ThrowIfCancellationRequested();
        if(StateHash!=start)throw Changed();
        if(validated.Count>0)Save(Record,state);
        suggestions=null;
        CancelPlan();
        return Inspect();
    }
    void SetLink(ModLibrary state,ModItem item,int id)
    {
        var prior=state.Items.GetValueOrDefault(item.Key);
        bool adult=nexus.KnownAdult(id);
        if(prior is {NexusId:>0} && prior.NexusId==id)
        {
            if(adult&&!prior.Adult)state.Items[item.Key]=prior with {Adult=true};
            return;
        }
        state.Items[item.Key]=new(item.Name,item.Version,id,"",0,null,prior?.Files??new(Ignore),id==0,prior?.Paused,Adult:adult);
    }
}
