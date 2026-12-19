using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class Session
{
    sealed record ItemLayout(ushort bag, ulong stack, uint charges, bool cooldown);

    // Generate the list from the current game, not the subset marked addable.
    // The same decision controls the picker, edits and history replay.
    Dictionary<uint, string>? inventoryAccess;
    Dictionary<uint, string> ItemsForMode()
    {
        if (inventoryAccess != null) return inventoryAccess;
        var path = Path.Combine(home, "catalog", "item-layouts.json");
        var layouts = JsonSerializer.Deserialize<Dictionary<uint, ItemLayout>>(File.ReadAllBytes(path))
            ?? throw new InvalidDataException("Missing inventory layouts.");
        string Access(uint key)
        {
            if (!layouts.TryGetValue(key, out var row) || row.stack == 0 || row.stack != ItemRules.Stack(key))
                return "unknown";
            if (ItemRules.IsCollection(key)) return "collection";
            if (key == 1) return "money"; // Currency is recorded independently of the selected bag.
            if (row.charges != 1 || row.cooldown) return "charges";
            if (row.bag != 2 && !(row.bag == 4 && ItemRules.Reward(key) != null)) return "bag" + row.bag;
            return ItemRules.CanAdd(key) ? "normal" : "experimental";
        }
        return inventoryAccess = ReadKeys("items").Where(ItemRules.Visible).ToDictionary(k => k, Access);
    }

    void AddCatalogItem(SaveDocument d, JsonElement a)
    {
        uint key = a.Key(), count = a.Key("value");
        DlcContent.Refuse(DlcContent.Shared.Items.Contains(key));
        if (!ItemsForMode().TryGetValue(key, out var access))
            throw new InvalidDataException(Pick("当前游戏目录没有该物品。", "Item missing from the active game catalog."));
        ushort bag = SaveDocument.InventoryBag;
        if (a.TryGetProperty("bag", out var target) &&
            (target.ValueKind != JsonValueKind.Number || !target.TryGetUInt16(out bag)))
            throw new ArgumentOutOfRangeException("bag");
        bool experimental = a.TryGetProperty("experimental", out var flag) && flag.ValueKind == JsonValueKind.True;
        bool custom = a.TryGetProperty("attributes", out var attributes);
        if (access == "collection")
        {
            if (bag != 18 || count != 1 || custom || experimental)
                throw new InvalidOperationException(Pick("收藏品只能单件放入收藏箱。", "Add one collectible at a time to the collection box."));
            if (DlcProgress.CollectionBlock(d) is { } note) throw new InvalidOperationException(note);
            var item = d.ReadCollection().SingleOrDefault(c => c.Entry.Key == key);
            if (item?.Status != CollectionStatus.Missing || item.Entry.Quest && !d.CanReleaseImportantItems)
                throw new InvalidOperationException(Pick("已持有该收藏品，或存档不支持存放这份任务文件。",
                    "Already owned, or the save does not support storing this quest document."));
            d.FillCollection([key], learn: false);
            return;
        }
        if (bag is not (SaveDocument.InventoryBag or SaveDocument.StorageBag))
            throw new ArgumentOutOfRangeException("bag", Pick("请选择背包或个人仓库。", "Choose Inventory or Personal Storage."));
        if (access != (experimental ? "experimental" : "normal"))
            throw new InvalidOperationException(Pick("此项不支持直接添加，请在物品目录中查看说明。",
                "This item cannot be added directly. See the item catalog for details."));
        if (custom) d.AddCustomized(key, count, bag, Attributes(attributes), experimental);
        else d.AddBagRows([key], count, false, bag, experimental);
    }
}
