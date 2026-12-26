using System.Text.Json;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class Session
{
    // The WebView chooses an ID, never a write offset, storage class or eligibility.
    HashSet<uint>? personalNpcs;
    HashSet<uint> PersonalNpcs()
    {
        if(personalNpcs!=null)return personalNpcs;
        using var table=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(home,"catalog","npc-relations.json")));
        HashSet<uint> ids=[];
        foreach(var row in table.RootElement.EnumerateObject())
        {
            uint key=uint.Parse(row.Name,System.Globalization.CultureInfo.InvariantCulture);
            if(key==0 || key is 1 or 4 or 6)throw InvalidProgress();
            if(row.Value.GetProperty("shared").GetBoolean() && (!DlcContent.Hidden || !DlcContent.Shared.Characters.Contains(key)))
                ids.Add(key);
        }
        return personalNpcs=ids;
    }

    object ReadRelationships(SaveDocument doc)
    {
        var data=doc.ReadRelationships(PersonalNpcs());
        bool Visible(uint key)=>key is not (1 or 4 or 6) && (!DlcContent.Hidden || !DlcContent.Shared.Characters.Contains(key));
        return new
        {
            canCreate=data.CanCreate,
            topics=doc.ReadTopics().Where(t=>Visible(t.Key)).Select(t=>new {
                key=t.Key, supported=t.Supported,
                keys=t.Keys.Select(k=>k==0||SaveDocument.VisibleJournalEntry(k)?(uint?)k:null).ToArray()
            }).ToArray(),
            rewardOnly=data.RewardOnly.Where(Visible).Order().ToArray(),
            rows=data.Gauges.Values.Where(v=>Visible(v.Id.Key) && (!DlcContent.Hidden || v.Id.Playable==0)).Select(v=>
            {
                var s=v.State(doc.blob);
                return new { key=v.Id.Key, instance=v.Id.Instance, playable=v.Id.Playable,
                    copies=v.Copies, value=s.Value, editable=s.Editable, sync=s.Sync, daily=s.Daily, marital=v.Marital };
            }).ToArray()
        };
    }

    void EditRelationship(SaveDocument doc,JsonElement a)
    {
        var id=new RelationshipId(a.Key(),a.Key("instance"),a.Key("playable"));
        if(id.Key is 0 or 1 or 4 or 6)throw InvalidProgress();
        bool create=a.TryGetProperty("create",out var consent) && consent.ValueKind==JsonValueKind.True;
        int? value=null;
        if(a.TryGetProperty("value",out var n))
        {
            if(n.ValueKind!=JsonValueKind.Number||!n.TryGetInt32(out int v)||v is <0 or >100)
                throw new InvalidDataException(Pick("请输入 0 到 100 的整数。","Enter a whole number from 0 to 100."));
            value=v;
        }
        int[] reset=[];
        if(a.TryGetProperty("reset",out var counter))
        {
            if(value!=null || create || counter.ValueKind!=JsonValueKind.Array || counter.GetArrayLength() is 0 or >5)
                throw InvalidProgress();
            reset=counter.EnumerateArray().Select(e=>e.ValueKind==JsonValueKind.Number && e.TryGetInt32(out int i)
                ? i : throw InvalidProgress()).ToArray();
        }
        doc.ChangeRelationship(PersonalNpcs(),id,value,reset,create);
    }
}
