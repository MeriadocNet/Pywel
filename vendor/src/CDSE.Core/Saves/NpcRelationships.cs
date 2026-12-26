using System.Text.Json.Nodes;
using static CDSE.Core.Saves.Lang;

namespace CDSE.Core.Saves;

// FieldNPCs can share a CharacterKey. Only a personal relationship is mirrored
// in FriendlySaveData. Keep the field key (not an array index) for every local.
internal readonly record struct RelationshipId(uint Key, uint Instance, uint Playable);
internal sealed record RelationshipGauge(RelationshipId Id, SaveField? Global, SaveField[] Locals,
    uint[] Copies, byte? Marital, bool Ambiguous = false)
{
    internal IEnumerable<SaveField> Parts => Global is null ? Locals : Locals.Prepend(Global);
    internal static readonly string[] Counters = ["_gimmickEventDailyCountData", "_actionFrameEventDailyCountData",
        "_talkEventDailyCountData", "_shareKnowledgeRewardDailyCountData", "_presentDailyCountData"];

    internal static ulong? Experience(byte[] blob, SaveField field) =>
        field.ChildFields.Named("_exp") is { Present: true } exp ? exp.Scalar(blob, "TExperience", 8) : null;

    internal static bool HasLevel(byte[] blob, SaveField field) => field.ChildTypeName == "ExperienceLevelSaveData" &&
        field.ChildFields.Named("_level") is { Present: true } lv && lv.Scalar(blob, "TLevel", 4) == 0;

    internal (int? Value, bool Sync, bool Editable, int[] Daily) State(byte[] data)
    {
        var all = Parts.ToArray();
        var local = Locals.Select(f => Experience(data, f)).Distinct().ToArray();
        ulong? first = Global is null ? null : Experience(data, Global);
        ulong? display = local.Length == 1 && local[0].HasValue ? local[0] : first;
        bool canEdit = !Ambiguous && all.Length > 0 && local.Length <= 1 &&
            all.All(f => HasLevel(data, f) && Experience(data, f) is null or <= 100) &&
            (Id.Playable == 0 || display.HasValue);
        var daily = new HashSet<int>();
        for (int i = 0; i < Counters.Length; i++)
        foreach (var part in all)
        {
            var counter = part.ChildFields.FirstOrDefault(c => c.Name == Counters[i] && c.Present);
            if (counter?.ChildTypeName == "FriendlyDailyCountSaveData" &&
                counter.ChildFields.Named("_dailyCount") is { Present: true } count && count.Scalar(data, "uint32", 4) > 0)
                daily.Add(i);
        }
        return (display is <= 100 ? (int)display.Value : null, canEdit && Global is not null && local.Length != 0 &&
            local[0] != first, canEdit, daily.Order().ToArray());
    }
}

public sealed partial class SaveDocument
{
    const string FriendRoot = "FriendlySaveData", NpcRoot = "FieldNPCSaveData";
    internal sealed record RelationshipData(Dictionary<RelationshipId, RelationshipGauge> Gauges,
        HashSet<uint> RewardOnly, SaveField? List, bool CanCreate);

    internal RelationshipData ReadRelationships(IReadOnlySet<uint> personal) => Relationships(blob, Layout, personal);

    static RelationshipData Relationships(byte[] raw, ParcLayout layout, IReadOnlySet<uint> personal)
    {
        static uint Key(byte[] raw, SaveField[] fields) =>
            (uint)fields.Named("_characterKey").Scalar(raw, "CharacterKey", 4);
        var ledger = new Dictionary<RelationshipId, RelationshipGauge>();
        var rewardOnly = new HashSet<uint>();
        SaveField? list = null;
        bool create = false;
        void Register(SaveField source, uint playable)
        {
            foreach(var row in source.Elements("FriendlyElementSaveData"))
            {
                uint key = Key(raw, row.ChildFields);
                var level = row.ChildFields.Named("_levelData");
                if(playable == 0 && row.ChildFields.Named("_threatRewarded") is { Present:true } threat &&
                   threat.Scalar(raw,"bool",1)!=0 && RelationshipGauge.Experience(raw,level) is null)
                {
                    rewardOnly.Add(key);
                    continue;
                }
                var id = new RelationshipId(key,0,playable);
                if (!ledger.TryAdd(id,new(id,level,[],[],null))) throw InvalidData();
            }
        }
        if (layout.Blocks.Any(b=>b.Name==FriendRoot))
        {
            var fields = SaveRecords.Read(raw,layout,FriendRoot).Fields;
            list = fields.Named("_friendlyDataList");
            Register(list,0);
            var groups = fields.FirstOrDefault(f=>f.Name=="_playAbleAffinityDataList")?.Elements("AffinityElementSaveData") ?? [];
            if (groups.Length != 0 && groups.Length != Playables.Length) throw InvalidData();
            for(int i=0;i<groups.Length;i++)Register(groups[i].ChildFields.Named("_affinityDataList"),Playables[i]);
            create = list.MetaKind==6 && SavedGameVersion(raw,layout) is >= 0x020700 and <= 0x020703 && KnownFriendSchema(layout);
        }

        var pending = new Dictionary<RelationshipId,List<(uint Instance,SaveField Value,byte? State)>>();
        if (layout.Blocks.Any(b=>b.Name==NpcRoot))
        foreach (var obj in SaveRecords.ReadObjects(raw,layout,NpcRoot))
        {
            var fs=obj.Fields;
            uint key=Key(raw,fs);
            uint field = fs.Named("_fieldNpcSaveDataKey") is {Present:true} instance
                ? checked((uint)instance.Scalar(raw,"FieldNPCSaveDataKey",4)) : 0;
            void Add(SaveField value,uint playable,byte? state)
            {
                if(!value.Present || value.ChildTypeName!="ExperienceLevelSaveData")return;
                var global = new RelationshipId(key,0,playable);
                bool mirrored=ledger.ContainsKey(global);
                if(!mirrored && (!RelationshipGauge.HasLevel(raw,value) || field==0 ||
                   (playable!=0 && RelationshipGauge.Experience(raw,value)==null)))return;
                if(rewardOnly.Contains(key) && playable==0 && RelationshipGauge.Experience(raw,value)==null)return;
                var id=mirrored ? global : new RelationshipId(key,field,playable);
                if(!pending.TryGetValue(id,out var values))pending[id]=values=[];
                values.Add((field,value,state));
            }
            Add(fs.Named("_friendly"),0,null);
            var bonds=fs.FirstOrDefault(f=>f.Name=="_affinityList")?.Elements("ExperienceLevelSaveData") ?? [];
            if(bonds.Length==0)continue;
            var states=fs.Named("_npcMaritialStateDataList").Elements("FieldNPCMaritialStateSaveData");
            if(bonds.Length!=Playables.Length || states.Length!=0 && (states.Length!=Playables.Length ||
                !states.Select(s=>(uint)s.ChildFields.Named("_playableCharacterKey").Scalar(raw,"CharacterKey",4)).SequenceEqual(Playables)))
                throw InvalidData();
            for(int i=0;i<bonds.Length;i++)
            {
                // Empty slots exist for every actor, including non-romance NPCs.
                if(!bonds[i].ChildFields.Any(v=>v.Present && v.Name is "_level" or "_exp"))continue;
                byte? state=states.Length>i && states[i].ChildFields.Named("_maritalState") is {Present:true} marital ?
                    (byte)marital.Scalar(raw,"NpcMaritalStateType",1) : null;
                Add(bonds[i],Playables[i],state);
            }
        }
        foreach(var (id,v) in pending)
        {
            bool ambiguous=id.Instance!=0 && v.Count!=1 || v.Select(x=>x.State).Distinct().Count()>1 ||
                v.Any(x=>x.Instance==0) || v.Select(x=>x.Instance).Distinct().Count()!=v.Count;
            ledger[id]=new(id,ledger.GetValueOrDefault(id)?.Global,v.Select(x=>x.Value).ToArray(),
                v.Select(x=>x.Instance).Order().ToArray(),v[0].State,ambiguous);
        }
        // A non-personal NPC must not get a newly synthesized global row.
        foreach(var id in ledger.Keys.Where(i=>i.Instance==0 && i.Playable==0 && !personal.Contains(i.Key) &&
            ledger[i].Locals.Length>1).ToArray())ledger[id]=ledger[id] with{Ambiguous=true};
        return new(ledger,rewardOnly,list,create);
    }

    static InvalidDataException InvalidData() => new(Pick("好感度记录已变化或不支持这项操作。请重新选择人物。",
        "The relationship changed or does not support this edit. Select the character again."));

    static bool KnownFriendSchema(ParcLayout layout)
    {
        ParcType? Type(string name)=>layout.Types.FirstOrDefault(t=>t.Name==name);
        return Type("FriendlyElementSaveData")?.Is(("_characterKey","CharacterKey",0,4),("_levelData","ReflectObject",4,8),
            ("_threatRewarded","bool",0,1),("_readMemoryRewarded","bool",0,1),("_nextFeedTime","uint64",0,8),("_prevFeedTime","uint64",0,8))==true &&
            Type("ExperienceLevelSaveData")?.Is([("_level","TLevel",0,4),("_exp","TExperience",0,8),
                .. RelationshipGauge.Counters.Select(n=>(n,"ReflectObject",4,8))])==true &&
            Type("FriendlyDailyCountSaveData")?.Is(("_lastUpdateTime","uint64",0,8),("_dailyCount","uint32",0,4))==true;
    }

    static RecordLists.Nested NewFriend(uint key,int exp)
    {
        Dictionary<string,object> fields = new() { ["_level"]=BitConverter.GetBytes(0u), ["_exp"]=BitConverter.GetBytes((ulong)exp) };
        foreach(string name in RelationshipGauge.Counters)
            fields[name]=new RecordLists.Nested("FriendlyDailyCountSaveData",new Dictionary<string,object>());
        return new("FriendlyElementSaveData",new Dictionary<string,object>
        {
            ["_characterKey"]=BitConverter.GetBytes(key),
            ["_levelData"]=new RecordLists.Nested("ExperienceLevelSaveData",fields)
        });
    }

    internal void ChangeRelationship(IReadOnlySet<uint> personal, RelationshipId id, int? value, int[] reset, bool allowCreate)
    {
        if(id.Key==0 || id.Playable!=0 && (DlcContent.Hidden || !Playables.Contains(id.Playable)) ||
            value is <0 or >100 || reset.Any(i=>i<0||i>=RelationshipGauge.Counters.Length) ||
            reset.Length!=reset.Distinct().Count() || (value==null && reset.Length==0))throw InvalidData();
        DlcContent.Refuse(DlcContent.Shared.Characters.Contains(id.Key));
        var before=ReadRelationships(personal);
        var prior=before.Gauges.GetValueOrDefault(id);
        List<(int Start,int End,Func<int,byte[]> Encode)> regions=[];
        if(prior is null)
        {
            if(!allowCreate || !before.CanCreate || id.Instance!=0 || id.Playable!=0 || !personal.Contains(id.Key) ||
                value is null or 0 || reset.Length!=0 || before.RewardOnly.Contains(id.Key) ||
                before.Gauges.Keys.Any(k=>k.Key==id.Key && k.Playable==0))throw InvalidData();
            var list=before.List!;
            var row=NewFriend(id.Key,value.Value);
            if(list.Present)
            {
                int count=list.ListElements.Length;
                if(!blob.AsSpan(list.StartOffset,ParcReader.ListHeaderSize).SequenceEqual(RecordLists.ListHeader(count)))throw InvalidData();
                regions.Add((list.StartOffset+1,list.StartOffset+5,_=>BitConverter.GetBytes(checked(count+1))));
                regions.Add((list.EndOffset,list.EndOffset,at=>RecordLists.ObjectBytes(Layout,row,at)));
            }
            else
            {
                if(list.EndOffset-list.StartOffset!=1 || blob[list.StartOffset]!=1)throw InvalidData();
                int mask=Layout.Blocks.Single(b=>b.Name==FriendRoot).Offset+2+list.FieldIndex/8;
                regions.Add((mask,mask+1,_=>[(byte)(blob[mask]|(1<<(list.FieldIndex%8)))]));
                regions.Add((list.StartOffset,list.EndOffset,at=>[..RecordLists.ListHeader(1),
                    ..RecordLists.ObjectBytes(Layout,row,at+ParcReader.ListHeaderSize)]));
            }
        }
        else
        {
            var gauge=prior.State(blob);
            if(!gauge.Editable || id.Playable!=0 && value<gauge.Value || reset.Any(i=>!gauge.Daily.Contains(i)))throw InvalidData();
            foreach(var part in prior.Parts)
            {
                var exp=part.ChildFields.Named("_exp");
                if(value.HasValue && !exp.Present)
                {
                    // A zero gauge can omit the scalar. Preserve every daily counter.
                    var json=ObjectJson(blob,part,"NPC",false);
                    if(!ObjectBytes(Layout,json,part.StartOffset,"NPC",false).AsSpan().SequenceEqual(
                        blob.AsSpan(part.StartOffset,part.EndOffset-part.StartOffset)))throw InvalidData();
                    json["_exp"]=JsonValue.Create((ulong)value.Value);
                    foreach(int index in reset)
                        if(json[RelationshipGauge.Counters[index]] is JsonObject c && c.ContainsKey("_dailyCount"))
                            c["_dailyCount"]=JsonValue.Create(0u);
                    regions.Add((part.StartOffset,part.EndOffset,at=>ObjectBytes(Layout,json,at,"NPC",false)));
                    continue;
                }
                if(value.HasValue && RelationshipGauge.Experience(blob,part)!=(ulong)value.Value)
                    regions.Add((exp.StartOffset,exp.EndOffset,_=>BitConverter.GetBytes((ulong)value.Value)));
                foreach(int index in reset)
                {
                    var obj=part.ChildFields.FirstOrDefault(f=>f.Name==RelationshipGauge.Counters[index]);
                    if(obj is not {Present:true,ChildTypeName:"FriendlyDailyCountSaveData"})continue;
                    var count=obj.ChildFields.Named("_dailyCount");
                    if(count.Present && count.Scalar(blob,"uint32",4)>0)regions.Add((count.StartOffset,count.EndOffset,_=>new byte[4]));
                }
            }
        }
        if(regions.Count==0)return;
        var candidate=RecordLists.RewriteRegions(blob,EditBuffer,regions);
        Transact(candidate,[FriendRoot,NpcRoot],(layout,_)=>{
            var after=Relationships(candidate,layout,personal);
            if(!after.Gauges.TryGetValue(id,out var row) || !row.Copies.SequenceEqual(prior?.Copies??[]) ||
                after.Gauges.Count!=before.Gauges.Count+(prior==null?1:0))throw InvalidData();
            var result=row.State(candidate);
            if(value.HasValue && (result.Value!=value || result.Sync) || result.Daily.Intersect(reset).Any())throw InvalidData();
            foreach(var (other,g) in before.Gauges)
            {
                if(other==id)continue;
                if(!after.Gauges.TryGetValue(other,out var echo) || !g.Copies.SequenceEqual(echo.Copies) ||
                   !g.Parts.Select(f=>RelationshipGauge.Experience(blob,f)).SequenceEqual(echo.Parts.Select(f=>RelationshipGauge.Experience(candidate,f))))
                    throw InvalidData();
            }
        });
    }
}
