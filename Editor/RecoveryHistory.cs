using CDSE.Core.Saves;

namespace Pywel;

// These are references from the game's own history, not a list of deletions.
internal static class RecoveryHistory
{
    internal sealed record Hit(uint Key, string Kind, long UnixTime, uint? Quantity, ulong? Number, uint? HostKey = null);

    internal static Hit[] Read(SaveDocument d)
    {
        var hits = new List<Hit>();
        foreach (var block in d.Layout.Blocks)
        {
            string? list = block.Name switch
            {
                "ContentsMiscSaveData" => "_alertHistorySaveDataList",
                "InventoryItemContentsSaveData" => "_minusItemDataList",
                "FieldSaveData" => "_fieldGimmickSaveDataList_lostFieldGimmick",
                _ => null
            };
            if (list == null) continue;
            var fields = ParcReader.Read(d.blob, d.Layout, block).Fields;
            if (Field(fields, list) is not { MetaKind: 6 } history) continue;
            foreach (var row in history.ListElements)
            {
                var data = row.ChildFields;
                if (block.Name == "ContentsMiscSaveData")
                {
                    if (row.ChildTypeName != "AlertHistorySaveData" || Key(data) is not uint key) continue;
                    var type = Value(data, "_alertType", "AlertType", 1);
                    if (type == 12)
                        hits.Add(new(key, "alert12", Time(data), null, null));
                    // One socket reference per row. Preserve duplicates and order,
                    // including two identical gems recorded within the same second.
                    if (type == 35 && Key(data, "_subItemKey") is uint gem)
                        hits.Add(new(gem, "alert35", Time(data), 1, null, key));
                    continue;
                }

                bool lost = block.Name == "FieldSaveData";
                if (lost && row.ChildTypeName != "FieldGimmickSaveData") continue;
                var item = Field(data, "_item");
                if (lost && item?.ChildTypeName != "ItemSaveData") continue;
                var source = item?.ChildTypeName == "ItemSaveData" ? item.ChildFields : data;
                if (Key(source) is not uint id) continue;
                var count = Value(source, "_stackCount", "TStackCount", 8);
                var number = Value(source, "_itemNo", "ItemNo", 8);
                // Push time describes an inventory insertion, not the event.
                hits.Add(new(id, lost ? "lost" : "minus", Time(data),
                    count is > 0 and <= uint.MaxValue ? (uint)count : null,
                    number is 0 or ulong.MaxValue ? null : number));
            }
        }
        return hits.ToArray();

        ulong Value(SaveField[] fields, string name, string type, int size)
        {
            var f = Field(fields, name);
            return f != null && f.TypeName == type && f.MetaKind is 0 or 2 && f.MetaSize == size
                ? f.Scalar(d.blob, type, size) : 0;
        }
        uint? Key(SaveField[] fields, string name = "_itemKey")
        {
            var key = Value(fields, name, "ItemKey", 4);
            return key is 0 or uint.MaxValue ? null : (uint)key;
        }
        long Time(SaveField[] fields)
        {
            var seconds = Value(fields, "_generatedLocalTime", "Ctc64", 8);
            return seconds <= 253402300799 ? (long)seconds : 0;
        }
    }

    static SaveField? Field(SaveField[] fields, string name)
        => fields.FirstOrDefault(f => f.Name == name && f.Present);
}
