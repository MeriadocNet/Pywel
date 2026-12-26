using CDSE.Core.Catalogs;

// A CharacterInfo is a template. Multiple FieldNPCs can share its key.
// 2.07.03: in 52 distinct save copies, friendly locals without a global
// row have 38/59 = 1/0, personal NPCs with a shared gauge have 1/1.
// Threat-only rows also exist for 0/1, so bit 59 alone is insufficient.
internal static class NpcRelations
{
    internal sealed record Profile(bool shared, string[] groups, string code, uint[] journal);

    internal static Dictionary<uint,Profile> Build(Dictionary<uint,ClientRecord> characters,
        Dictionary<uint,NpcOutfits.Outfit> outfits)
    {
        Dictionary<uint,Profile> data=[];
        foreach(var (key,row) in characters)
        {
            var r=new ClientReader(row.Bytes,row.Prefix);
            var flags=r.Take(60);
            if(flags[38]>1 || flags[59]>1 || !outfits.TryGetValue(key,out var actor))
                throw new InvalidDataException($"Unknown relationship layout for character {key}.");
            if(flags[38]==1 && !actor.groups.Contains("hero"))
                data.Add(key,new(flags[59]==1,actor.groups,actor.code,actor.journal));
        }
        if(!data.Values.Any(p=>p.shared)||!data.Values.Any(p=>!p.shared))
            throw new InvalidDataException("The relationship table lacks one of the expected NPC types.");
        return data;
    }
}
