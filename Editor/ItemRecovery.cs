using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class Session
{
    // Inventory transfers, outfitting, and socketing do not destroy items.
    // A worn item can also be referenced by the inventory. Count it once.
    sealed class Stock(SaveDocument document)
    {
        internal readonly InventoryItem[] Items = document.Items.Where(i => i.Source != ItemSource.Vendor && i.Quantity > 0)
            .DistinctBy(i => (i.Key, i.Number, i.Number == ulong.MaxValue ? i.RecordOffset : 0)).ToArray();
        internal readonly Dictionary<uint,ulong> Sold = Counts(document.Items.Where(i => i.Source == ItemSource.Vendor));
        internal Dictionary<uint,ulong> Loose => loose ??= Counts(Items);
        internal Dictionary<uint,ulong> Total => total ??= WithGems();
        Dictionary<uint,ulong>? loose, total;

        static Dictionary<uint,ulong> Counts(IEnumerable<InventoryItem> items) =>
            items.GroupBy(i=>i.Key).ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(n,i)=>checked(n+i.Quantity)));
        Dictionary<uint,ulong> WithGems()
        {
            var result = new Dictionary<uint,ulong>(Loose);
            foreach (var gem in Items.SelectMany(i=>i.Sockets.Slots).Where(g=>g.HasGem && g.Key>0))
                result[gem.Key] = checked(result.GetValueOrDefault(gem.Key)+1);
            return result;
        }

        internal InventoryItem? Host(uint key, ulong serial) => Items.SingleOrDefault(i =>
            i.Key == key && i.Number == serial && i.Number is not (0 or ulong.MaxValue) &&
            i.Source is ItemSource.Inventory or ItemSource.Equipment && i.Sockets.Error == null &&
            i.Sockets.Unlocked > 0 && i.Sockets.Unlocked <= i.Sockets.Slots.Count);

        internal ulong Deficit(Stock prior,uint key)
        {
            // Net out newly sold copies. Store buyback is still available separately.
            static ulong Less(ulong a,ulong b) => a>b ? a-b : 0;
            return Less(Less(prior.Total.GetValueOrDefault(key),Total.GetValueOrDefault(key)),
                Less(Sold.GetValueOrDefault(key),prior.Sold.GetValueOrDefault(key)));
        }
    }

    // Commands capture a small, validated snapshot. Undo/redo never rereads a
    // rotating log, an autosave, or a backup that might have been removed.
    sealed record RecoveryPlan(uint Key, uint Max, Dictionary<uint,ulong> Counts, ulong? Host = null,
        uint[]? Before = null, uint[]? After = null, ItemAttributes? Gear = null);
    sealed record RecoveryRow(string Id,string Kind,uint Key,string Status,uint Max,ulong Owned,ulong? Earlier,ulong Sold,
        long Time,int Events,uint[]? Gems = null,uint[]? Before = null,uint[]? After = null,string? Host = null,
        string? File = null,int? Line = null,string? Event = null,ItemAttributes? Gear = null,bool Assumed = false,
        [property:JsonIgnore] RecoveryPlan? Plan = null);
    sealed record RecoveryPreview(int Revision, string? Source, RecoveryRow[] Rows, RecoveryLogs.Hit[] Logs);
    RecoveryPreview? recovery;

    static uint[] Keys(InventoryItem host) => host.Sockets.Slots.Take(host.Sockets.Unlocked)
        .Select(g=>g.HasGem ? g.Key : 0u).ToArray();
    static string Token() => Guid.NewGuid().ToString("N");
    static InvalidOperationException StaleRecovery() => new(Pick("找回记录或持有数量已变化，请重新扫描。",
        "The recovery evidence or owned quantities changed. Scan again."));

    // A type 35 alert carries an equipment key and a gear key, but no serial
    // or socket index. Only a matching old instance can supply that mapping.
    RecoveryRow SocketEvidence(Stock now, Stock? old, RecoveryHistory.Hit[] group)
    {
        uint hostKey = group[0].HostKey!.Value;
        var gems = group.Select(h=>h.Key).ToArray();
        var row = new RecoveryRow(Token(),"sockets",hostKey,"unverified",0,now.Total.GetValueOrDefault(hostKey),
            old?.Total.GetValueOrDefault(hostKey),0,group[0].UnixTime,gems.Length,gems);
        if (old == null || group[0].UnixTime <= 0) return row;
        var matches = old.Items.Where(i=>i.Key==hostKey && old.Host(i.Key,i.Number)!=null &&
                Keys(i).Where(k=>k!=0).SequenceEqual(gems))
            .Select(i=>(past:i,live:now.Host(i.Key,i.Number))).Where(p=>p.live!=null).Take(2).ToArray();
        if (matches is not [var match]) return row;
        var item = match.live!;
        var before = Keys(item);
        var original = Keys(match.past);
        var after = before.ToArray();
        var access = ItemsForMode();
        var needed = Enumerable.Range(0,Math.Min(original.Length,before.Length))
            .Where(i=>before[i]==0 && original[i]!=0).GroupBy(i=>original[i]);
        foreach (var slots in needed)
        {
            uint gem = slots.Key;
            if (!access.ContainsKey(hostKey) || !access.ContainsKey(gem) || !ItemRules.CanInsert(hostKey,gem) ||
                now.Deficit(old,gem)<(ulong)slots.Count()) continue;
            foreach (var index in slots) after[index] = gem;
        }
        uint max = (uint)after.Where((value,index)=>value!=before[index]).Count();
        var counts = gems.Distinct().ToDictionary(k=>k,k=>now.Total.GetValueOrDefault(k));
        return row with { Before=before, After=after, Host=item.Number.ToString(CultureInfo.InvariantCulture), Max=max,
            Status=max>0 ? "ready" : before.SequenceEqual(original) ? "present" : "protected",
            Plan=max>0 ? new(hostKey,max,counts,item.Number,before,after) : null };
    }

    // When a single ordinary piece is missing, retain the supported basic
    // stats. A new instance never inherits serials, embedded loot or links.
    static ItemAttributes? RecoveryGear(Stock now, Stock? old, uint key, uint max)
    {
        if (old==null || max!=1 || !ItemRules.CanCustomize(key) || ItemRules.Stack(key)!=1) return null;
        var existing = now.Items.Select(i=>i.Number).ToHashSet();
        var absent = old.Items.Where(i=>i.Key==key && !existing.Contains(i.Number)).Take(2).ToArray();
        if (absent is not [var gear] || gear.HoldsContents || gear.Quantity!=1 || gear.Sockets.Error!=null ||
            gear.Sockets.Unlocked>ItemRules.Sockets(key) || gear.EnchantLevel>gear.MaxEnchant) return null;
        return new(gear.MaxEnchant>0 ? gear.EnchantLevel : null,gear.Endurance,gear.Sharpness,gear.Locked,
            gear.Sockets.Unlocked>0 ? gear.Sockets.Unlocked : null);
    }

    IEnumerable<RecoveryRow> ItemEvidence(Stock now, Stock? old, RecoveryHistory.Hit[] history, RecoveryLogs.Hit[] external)
    {
        var events = history.Where(h=>h.Kind!="alert35").ToLookup(h=>h.Key);
        var logs = external.ToDictionary(h=>h.Key);
        var keys = events.Select(g=>g.Key).Concat(logs.Keys).Concat(old?.Loose.Keys.AsEnumerable() ?? []).Distinct();
        var access = ItemsForMode();
        foreach (var key in keys)
        {
            var hit = events[key].OrderByDescending(h=>h.Kind=="lost").ThenByDescending(h=>h.Kind=="minus")
                .ThenByDescending(h=>h.UnixTime).FirstOrDefault();
            logs.TryGetValue(key,out var log);
            ulong owned = now.Total.GetValueOrDefault(key);
            ulong? earlier = old?.Total.GetValueOrDefault(key);
            ulong sold = now.Sold.GetValueOrDefault(key);
            ulong looseBefore = old?.Loose.GetValueOrDefault(key) ?? 0;
            ulong looseNow = now.Loose.GetValueOrDefault(key);
            ulong missing = old==null || looseBefore<=looseNow ? 0 : Math.Min(looseBefore-looseNow,now.Deficit(old,key));
            if (hit==null && log==null && missing==0 && !(sold>0 && looseBefore>looseNow)) continue;

            bool specific = hit?.Kind is "lost" or "minus" || log!=null;
            uint? amount = hit?.Kind is "lost" or "minus" ? hit.Quantity : log?.Quantity;
            string kind = hit?.Kind is "lost" or "minus" ? hit.Kind : log!=null ? "external" :
                missing>0 ? "difference" : hit!=null ? "notice" : "sold";
            // One explicit loss can suggest at most its stated quantity. An
            // acquisition notice on its own never authorizes replacement.
            bool onlyLog = specific && owned==0 && sold==0 && missing==0 && earlier.GetValueOrDefault()==0;
            if (onlyLog) missing = amount ?? 1;
            if (specific && amount.HasValue) missing = Math.Min(missing,amount.Value);
            string status = missing==0 ? sold>0 ? "sold" : owned>0 ? "present" : "unverified" :
                access.GetValueOrDefault(key)!="normal" || !ItemRules.CanAdd(key) ? "restricted" : "ready";
            uint max = status=="ready" ? (uint)Math.Min(missing,SaveDocument.MaxQuantity) : 0;
            var gear = max>0 ? RecoveryGear(now,old,key,max) : null;
            yield return new(Token(),kind,key,status,max,owned,earlier,sold,hit?.UnixTime??0,events[key].Count()+(log!=null?1:0),
                File:log?.File,Line:log?.Line,Event:log?.Event,Gear:gear,Assumed:onlyLog && amount==null,
                Plan:max>0 ? new(key,max,new(){[key]=owned},Gear:gear) : null);
        }
    }

    object ScanRecovery(JsonElement arg)
    {
        recovery = null;
        var now = new Stock(Doc);
        var history = RecoveryHistory.Read(Doc);
        var logs = RecoveryLogs.Scan(LocalAssets.Installed(backupHome ?? home)?.game);
        var sources = RecoverySources.List(Current);
        var choice = arg.TryGetProperty("source",out var field) ? field.GetString() : null;
        bool automatic = string.IsNullOrEmpty(choice);
        var currentDate = SlotMetadata.Read(Current.Lobby).GameDate ??
            File.GetLastWriteTime(Current.FileName).ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture);
        var groups = history.Where(h=>h.Kind=="alert35" && h.HostKey.HasValue)
            .GroupBy(h=>(h.HostKey,h.UnixTime)).OrderByDescending(g=>g.Key.UnixTime).Select(g=>g.ToArray()).ToArray();
        RecoverySources.Source? selected = null;
        Stock? best = null;
        // Search beyond an unchanged autosave for a corroborating pre-loss copy.
        var logged = history.Where(h=>h.Kind is "lost" or "minus").Select(h=>h.Key)
            .Concat(logs.Hits.Select(h=>h.Key)).Distinct().Where(k=>ItemsForMode().ContainsKey(k)).ToArray();
        int fullScore = groups.Sum(g=>g.Length)+logged.Length;
        int skipped=0, scanned=0, bestScore=-1;
        foreach (var source in sources)
        {
            if (automatic ? string.CompareOrdinal(source.Date,currentDate)>0 : source.Id!=choice) continue;
            try
            {
                var candidate = new Stock(RecoverySources.Load(source));
                scanned++;
                // A newer autosave may already contain the loss. Prefer a source
                // that explains the actual empty sockets on this instance.
                int score = groups.Sum(g=>(int)SocketEvidence(now,candidate,g).Max)
                    + logged.Count(k=>now.Deficit(candidate,k)>0);
                if (score>bestScore) (best,selected,bestScore) = (candidate,source,score);
                if (score==fullScore) break;
            }
            catch (Exception ex) when (automatic && ex is IOException or InvalidDataException or UnauthorizedAccessException
                or InvalidOperationException or ArgumentException or OverflowException) { skipped++; }
        }
        if (!automatic && choice!="none" && selected==null) throw StaleRecovery();
        var rows = groups.Select(g=>SocketEvidence(now,best,g))
            .Concat(ItemEvidence(now,best,history,logs.Hits))
            .OrderByDescending(r=>r.Max>0).ThenBy(r=>r.Kind switch {"sockets"=>0, "difference"=>2, _=>1})
            .ThenByDescending(r=>r.Time).ThenBy(r=>r.Key).ToArray();
        recovery = new(Revision,selected?.Id,rows,logs.Hits);
        return new { sources, selected=selected?.Id, rows, scanned, skipped, currentDate,
            entries=history.Length, files=logs.Files, unresolved=logs.Unresolved, truncated=logs.Truncated };
    }

    JsonElement PrepareRecovery(JsonElement arg)
    {
        if (recovery==null || recovery.Revision!=Revision ||
            recovery.Rows.SingleOrDefault(r=>r.Id==arg.Str("candidate"))?.Plan is not { } plan ||
            arg.Key()!=plan.Key || recovery.Source!=null && !RecoverySources.List(Current).Any(s=>s.Id==recovery.Source))
            throw StaleRecovery();
        var hit = recovery.Logs.FirstOrDefault(h=>h.Key==plan.Key);
        if (hit!=null && plan.Host==null && !RecoveryLogs.Scan(LocalAssets.Installed(backupHome ?? home)?.game).Hits.Contains(hit))
            throw StaleRecovery();
        uint value=arg.Key("value"), bag=arg.Key("bag");
        if (value<1 || value>plan.Max || (plan.Host!=null ? bag!=0 || value!=plan.Max : bag is not (2 or 8)))
            throw StaleRecovery();
        return JsonSerializer.SerializeToElement(new { plan, value, bag,
            label=arg.TryGetProperty("label",out var label) ? label.GetString() : Pick("找回物品","Recover item") });
    }

    void ApplyRecovery(SaveDocument d, JsonElement arg)
    {
        var plan = arg.GetProperty("plan").Deserialize<RecoveryPlan>() ?? throw StaleRecovery();
        var now = new Stock(d);
        if (plan.Counts.Any(p=>now.Total.GetValueOrDefault(p.Key)!=p.Value)) throw StaleRecovery();
        var access = ItemsForMode();
        if (plan.Host is ulong serial)
        {
            var host = now.Host(plan.Key,serial);
            if (host==null || !access.ContainsKey(plan.Key) || !Keys(host).SequenceEqual(plan.Before!) ||
                plan.After!.Any(k=>k!=0 && (!access.ContainsKey(k) || !ItemRules.CanInsert(plan.Key,k)))) throw StaleRecovery();
            d.SetSockets(host,plan.After!);
            return;
        }
        if (access.GetValueOrDefault(plan.Key)!="normal" || !ItemRules.CanAdd(plan.Key)) throw StaleRecovery();
        ushort bag=checked((ushort)arg.Key("bag"));
        uint value=arg.Key("value");
        if (plan.Gear!=null) d.AddCustomized(plan.Key,value,bag,plan.Gear);
        else d.AddBagRows([plan.Key],value,false,bag,false);
    }
}
