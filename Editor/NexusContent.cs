using System.Text.Json;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class NexusClient
{
    // Nexus applies its own access restrictions. This is an additional, local display
    // preference. Approval is per mod and per login unless explicitly remembered.
    internal sealed class AdultNotConfirmed() : IOException(Pick(
        "未确认成人内容，已跳过该项目。","Adult content was not confirmed. This mod was skipped."));
    readonly object contentLock=new();
    readonly HashSet<int> markedAdult=[];
    readonly HashSet<int> approvedAdult=[];
    readonly HashSet<int> withheldAdult=[];
    bool accountHidesAdult;
    int consentSession;
    bool? blurAdultImages;
    NexusAdultConsent? adultPreference;
    internal bool RememberAdult {get;private set;}
    internal Func<int,CancellationToken,Task<(bool Accepted,bool Remember)>>? AdultPrompt {get;set;}

    internal void LoadAdultPreference(string local)
    {
        adultPreference=new NexusAdultConsent(local);
        RememberAdult=adultPreference.Remembered;
    }
    internal void ResetAdultSession()
    {
        lock(contentLock)
        {
            consentSession++;
            gallery=null;
            markedAdult.Clear();
            approvedAdult.Clear();
            translations.Clear();
            withheldAdult.Clear();
            accountHidesAdult=false;
            blurAdultImages=null;
        }
    }
    internal void RestoreAdultWarning()
    {
        lock(contentLock)
        {
            adultPreference?.SetRemembered(false);
            consentSession++;
            RememberAdult=false;
            approvedAdult.Clear();
            foreach(int id in markedAdult)translations.Remove(id);
            gallery=null;
        }
    }
    internal void MarkAdult(int id)
    {
        if(id>0)lock(contentLock)markedAdult.Add(id);
    }
    internal bool KnownAdult(int id)
    {
        lock(contentLock)return markedAdult.Contains(id);
    }
    bool Allowed(int id)
    {
        lock(contentLock)return !accountHidesAdult&&!withheldAdult.Contains(id)&&(RememberAdult||approvedAdult.Contains(id));
    }
    internal bool LockedAdult(int id)
    {
        lock(contentLock)return markedAdult.Contains(id)&&!Allowed(id);
    }
    void Withhold(int id)
    {
        lock(contentLock)
        {
            markedAdult.Add(id);
            withheldAdult.Add(id);
            approvedAdult.Remove(id);
            translations.Remove(id);
            if(gallery?.ModId==id)gallery=null;
        }
    }
    internal void RequireApproved(int id)
    {
        if(LockedAdult(id))throw new AdultNotConfirmed();
    }
    void RequireApproved(Mod mod)
    {
        if(mod.Locked||(mod.Adult||mod.Details?.Adult==true)&&!Allowed(mod.Id))throw new AdultNotConfirmed();
        RequireApproved(mod.Id);
    }
    internal async Task<bool> ConfirmKnownAdult(int id,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        int session;
        lock(contentLock)
        {
            if(!LockedAdult(id))return true;
            if(accountHidesAdult||withheldAdult.Contains(id))throw Error(451);
            session=consentSession;
        }
        var prompt=AdultPrompt;
        if(prompt==null)return false;
        var choice=await prompt(id,ct);
        ct.ThrowIfCancellationRequested();
        if(!choice.Accepted)return false;
        lock(contentLock)
        {
            if(session!=consentSession||accountHidesAdult||withheldAdult.Contains(id))return false;
            if(choice.Remember&&adultPreference!=null)
            {
                adultPreference.SetRemembered(true);
                RememberAdult=true;
            }
            approvedAdult.Add(id);
            return true;
        }
    }

    // Preserve enough information for the protected row and sort order. Do not return
    // the title, description, author, filenames, tags or media of an unapproved entry.
    internal Mod VisibleSummary(Mod mod)
    {
        if(mod.Adult||mod.Details?.Adult==true)MarkAdult(mod.Id);
        if(!KnownAdult(mod.Id))return mod;
        if(Allowed(mod.Id))return mod with {Adult=true,Locked=false};
        return new(mod.Id,mod.Uid,"","","","",mod.Downloads,mod.Updated,
            Details:mod.Details==null?null:new("",mod.Category,[],mod.Endorsements,0,0,true,0),
            Category:mod.Category,Endorsements:mod.Endorsements,Adult:true,Locked:true);
    }

    async Task<bool> BlurImages(CancellationToken ct)
    {
        if(User==null)return true;
        var session=catalog;
        lock(contentLock)
        {
            if(accountHidesAdult)throw Error(451);
            if(blurAdultImages is { } cached)return cached;
        }
        try
        {
            var settings=Field(await Api("v3/content-settings",ct),"data");
            // Missing or ambiguous settings never opt the user out of blurring.
            bool blur=!Flag(settings,"adult")||Field(settings,"blur_adult_images").ValueKind!=JsonValueKind.False;
            lock(contentLock)
            {
                CheckSession(session,ct);
                if(Field(settings,"adult").ValueKind==JsonValueKind.False)
                {
                    accountHidesAdult=true;
                    throw Error(451);
                }
                blurAdultImages=blur;
                return blur;
            }
        }
        catch(AccessError e) when(e.Status==404){return true;}
    }

    internal async Task<Mod> VisibleDetail(Mod mod,CancellationToken ct)
    {
        var session=catalog;
        var visible=VisibleSummary(mod);
        if(!visible.Adult)return visible;
        var media=gallery;
        gallery=null;
        if(!await ConfirmKnownAdult(mod.Id,ct))return visible;
        bool blur;
        try {blur=await BlurImages(ct);}
        catch(AccessError e) when(e.Status is 403 or 451)
        {
            CheckSession(session,ct);
            Withhold(mod.Id);
            throw;
        }
        CheckSession(session,ct);
        RequireApproved(mod.Id);
        if(media?.ModId==mod.Id&&media.Adult)
        {
            var links=blur?media.Blurred:media.Links;
            if(links.Length>0)gallery=media with {Links=links};
        }
        var details=mod.Details;
        return mod with {Adult=true,Locked=false,Details=details==null?null:
            details with {Adult=true,ImageCount=gallery?.Links.Length??0}};
    }

    internal async Task<Mod> AllowedDetail(int id,CancellationToken ct)
    {
        if(!await ConfirmKnownAdult(id,ct))throw new AdultNotConfirmed();
        var mod=await Detail(id,ct);
        if(mod.Locked)throw new AdultNotConfirmed();
        return mod;
    }
}
