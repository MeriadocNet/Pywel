using System.Text.Json;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class Session
{
    sealed record HiddenJournal(Dictionary<uint,uint[]> Paths,Dictionary<uint,uint> Levels,
        HashSet<uint> Skills,HashSet<uint> Map);
    HiddenJournal? hiddenJournal;

    HiddenJournal HiddenKnowledge()
    {
        if(hiddenJournal!=null)return hiddenJournal;
        var catalog=KnowledgeCatalog.Shared;
        var map=MapAction.All.SelectMany(a=>a.Keys).ToHashSet();
        using var data=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(home,"catalog","knowledge-hidden.json")));
        var paths=new Dictionary<uint,uint[]>();
        var limits=new Dictionary<uint,uint>();
        var skills=new HashSet<uint>();
        foreach(var pair in data.RootElement.GetProperty("paths").EnumerateObject())
        {
            uint key=uint.Parse(pair.Name,System.Globalization.CultureInfo.InvariantCulture);
            uint[] groups=pair.Value.EnumerateArray().Select(n=>n.GetUInt32()).ToArray();
            if(groups.Length==0 || catalog.ItemPaths.ContainsKey(key) ||
               DlcContent.Hidden && DlcContent.Shared.Knowledge.Contains(key) ||
               !catalog.LevelCounts.TryGetValue(key,out uint max) || max is 0 or >255)continue;
            paths.Add(key,groups);
            limits.Add(key,max);
            if(groups[0]==1 || SkillCatalog.Shared.Skills.ContainsKey(key))skills.Add(key);
        }
        map.IntersectWith(paths.Keys);
        return hiddenJournal=new(paths,limits,skills,map);
    }

    object HiddenState()
    {
        var h=HiddenKnowledge();
        return new {levels=h.Levels,skills=h.Skills,map=h.Map};
    }

    // A dragged range is recorded as exact keys, never as a text query, row
    // number or a range of numeric IDs. Filtered-out siblings stay unchanged.
    void KnowledgeSelection(SaveDocument doc,JsonElement arg)
    {
        bool hidden=arg.TryGetProperty("hidden",out var extra) && extra.GetBoolean();
        bool dlcOnly=arg.TryGetProperty("dlcOnly",out var scope) && scope.GetBoolean();
        DlcContent.Refuse(dlcOnly);
        uint group=arg.Key("group");
        var archive=hidden?HiddenKnowledge():null;
        var paths=archive?.Paths??KnowledgeCatalog.Shared.ItemPaths;
        if(hidden && (group==0 || !arg.TryGetProperty("confirmed",out var ok) || ok.ValueKind!=JsonValueKind.True))
            throw new InvalidDataException(Pick("请先确认修改隐藏知识的风险。","Confirm the risks of editing hidden knowledge first."));
        bool Eligible(uint key) =>
            (!DlcContent.Hidden||!DlcContent.Shared.Knowledge.Contains(key)) &&
            (!dlcOnly||DlcContent.Shared.Knowledge.Contains(key)) &&
            (group==0 || paths[key].Contains(group)) &&
            (archive==null || !archive.Map.Contains(key) && !archive.Skills.Contains(key));
        var selected=ProgressKeys(arg,paths.Keys.Where(Eligible));
        var command=arg.Str("action") switch {
            "learn"=>KnowledgeAction.Learn,"max"=>KnowledgeAction.LearnMaximum,
            "forget"=>KnowledgeAction.Unlearn,"level" when selected.Length==1=>KnowledgeAction.Level,
            _=>throw InvalidProgress()
        };
        uint level=command==KnowledgeAction.Level?arg.Key("value"):1;
        if(hidden)doc.EditKnowledgeKeys(selected,command,level);
        else doc.EditKnowledge(selected,command,level);
    }
}
