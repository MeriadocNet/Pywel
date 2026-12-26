using System.Globalization;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

// HousingObject keys identify placed parts. An inventory item, when one exists,
// references the same GimmickInfo key. Neither the name nor the icon is a join key.
internal static class HousingObjects
{
    internal sealed record Part(string name, string en, string code, ushort group, byte kind, uint item, uint gimmick);

    static string Id(uint key, uint member) =>
        (((ulong)key << 32) | member).ToString(CultureInfo.InvariantCulture);

    static Dictionary<string, string> Labels(GameFiles game, string table, bool english)
    {
        string group = english ? "0020" : "0032", language = english ? "eng" : "zho-cn";
        var result = new Dictionary<string, string>();
        foreach (var (_, data) in game.ReadLayers(group, $"gamedata/stringtable/binary__/{language}/{table}.paloc"))
            foreach (var (id, text) in ClientTables.Strings(data))
                result[id] = text.Trim();
        return result;
    }

    internal static Dictionary<uint, Part> Build(GameFiles game, Dictionary<uint, ClientRecord> items,
        Dictionary<uint, string> names)
    {
        var itemByGimmick = new Dictionary<uint, uint>();
        foreach (var (key, item) in items)
        {
            uint gimmick = ClientTables.ItemU32(item, 88);
            if (gimmick != 0 && !itemByGimmick.TryAdd(gimmick, key))
                itemByGimmick[gimmick] = 0; // Never choose arbitrarily between multiple inventory items.
        }

        var parts = Labels(game, "housingobject", false);
        var partsEn = Labels(game, "housingobject", true);
        var inventory = Labels(game, "item", false);
        var inventoryEn = Labels(game, "item", true);
        var objects = Labels(game, "gimmick", false);
        var objectsEn = Labels(game, "gimmick", true);
        var result = new Dictionary<uint, Part>();
        foreach (var (key, (code, reader)) in ClientTables.Records16(game.Tables("housingobjectinfo")))
        {
            byte kind = reader.U8();
            reader.Take(11);
            uint icon = reader.U32(), gimmick = reader.U32();
            reader.Take(4);
            ushort group = reader.U16();
            uint item = itemByGimmick.GetValueOrDefault(gimmick);

            string Name(bool english)
            {
                // Paintings can share a generic "Picture Frame" label, while some
                // window gimmicks have no display name. Prefer their exact item title.
                string? label = item == 0 ? null : (english ? inventoryEn : inventory).GetValueOrDefault(Id(item, 0x70));
                if (label is null or "" or "[EMPTY]")
                    label = (english ? partsEn : parts).GetValueOrDefault(Id(key, 0x350));
                if (gimmick != 0 && label is null or "" or "[EMPTY]")
                    label = (english ? objectsEn : objects).GetValueOrDefault(Id(gimmick, 0x200));
                if (label is not (null or "" or "[EMPTY]")) return label;
                return code.Length > 0 ? code : names.GetValueOrDefault(icon, "");
            }
            result.Add(key, new(Name(false), Name(true), code, group, kind, item, gimmick));
        }
        return result;
    }
}
