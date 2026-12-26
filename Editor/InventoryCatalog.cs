using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class Session
{
    sealed record ItemLayout(ushort bag, ulong stack, uint charges, bool cooldown, bool kukuPot = false);

    // Generate the list from the current game, not the subset marked addable.
    // The same decision controls the picker, edits and history replay.
    Dictionary<uint, string>? inventoryAccess;
    readonly HashSet<uint> storyItemKeys = [];
    Dictionary<uint, ItemLayout>? inventoryLayouts;
    Dictionary<uint, ItemLayout> InventoryLayouts() => inventoryLayouts ??=
        JsonSerializer.Deserialize<Dictionary<uint, ItemLayout>>(File.ReadAllBytes(Path.Combine(home, "catalog", "item-layouts.json")))
        ?? throw new InvalidDataException("Missing inventory layouts.");
    bool FitsKukuPot(uint key) => InventoryLayouts().TryGetValue(key, out var row) && row.kukuPot &&
        row.stack > 0 && row.stack == ItemRules.Stack(key) && row.charges > 0 &&
        ItemsForMode().GetValueOrDefault(key) is "bag13" or "normal" or "experimental" or "charges";

    uint[] QuestItemKeys()
    {
        var available = ItemsForMode();
        return InventoryLayouts().Where(p => p.Value.bag == 5 && available.ContainsKey(p.Key)).Select(p => p.Key).Order().ToArray();
    }

    // Story labels cover a few regular items too. Only the original pickup bag
    // decides whether a record may be written to Quest Items.
    static bool StoryLabel(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return false;
        if (item.TryGetProperty("code", out var code) && code.GetString()?.Split('_').Any(token =>
            token.Equals("Quest", StringComparison.OrdinalIgnoreCase) || token.Equals("Story", StringComparison.OrdinalIgnoreCase)) == true)
            return true;
        return item.TryGetProperty("groups", out var groups) && groups.ValueKind == JsonValueKind.Array &&
            groups.EnumerateArray().Any(group => group.ValueKind == JsonValueKind.Array && group.GetArrayLength() > 0 &&
                group[0].GetString() is "任务物品" or "重要物品" or "特殊重要物品" or "任务奖励");
    }
    Dictionary<uint, string> ItemsForMode()
    {
        if (inventoryAccess != null) return inventoryAccess;
        var layouts = InventoryLayouts();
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
        using var catalog = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(home, "catalog", "items.json")));
        var access = new Dictionary<uint, string>();
        foreach (var entry in catalog.RootElement.EnumerateObject())
        {
            uint key = uint.Parse(entry.Name, System.Globalization.CultureInfo.InvariantCulture);
            if (!ItemRules.Visible(key)) continue;
            access.Add(key, Access(key));
            if (layouts.GetValueOrDefault(key)?.bag == 5 || StoryLabel(entry.Value)) storyItemKeys.Add(key);
        }
        return inventoryAccess = access;
    }

    void AddCatalogItem(SaveDocument d, JsonElement a)
    {
        uint key = a.Key(), count = a.Key("value");
        DlcContent.Refuse(DlcContent.Shared.Items.Contains(key));
        bool accepted = a.TryGetProperty("riskAccepted", out var risk) && risk.ValueKind == JsonValueKind.True;
        if (!ItemsForMode().TryGetValue(key, out var access))
        {
            if (!accepted || !ItemRules.ReferenceItems.Any(r => r.ItemKey == key))
                throw new InvalidDataException(Pick("当前游戏目录没有该物品。", "Item missing from the active game catalog."));
            access = "archived";
        }
        ushort bag = SaveDocument.InventoryBag;
        if (a.TryGetProperty("bag", out var target) &&
            (target.ValueKind != JsonValueKind.Number || !target.TryGetUInt16(out bag)))
            throw new ArgumentOutOfRangeException("bag");
        bool experimental = a.TryGetProperty("experimental", out var flag) && flag.ValueKind == JsonValueKind.True;
        bool custom = a.TryGetProperty("attributes", out var attributes);
        if (bag == SaveDocument.KukuPotBag)
        {
            if (!accepted || custom || experimental || !FitsKukuPot(key))
                throw new InvalidOperationException(Pick("请确认风险并选择铁锅可接收的物品。", "Confirm the risks and select an item accepted by the Kuku Pot."));
            var potItem = InventoryLayouts()[key];
            d.AddConfirmedBagRecord(key, count, bag, potItem.charges, potItem.cooldown || potItem.charges != 1);
            return;
        }
        if (!accepted && (storyItemKeys.Contains(key) || access == "collection" && bag == 18))
            throw new InvalidOperationException(Pick("请先确认添加这件物品的风险。", "Confirm the risks before adding this item."));
        if (access == "collection" && bag == 18)
        {
            if (count != 1 || custom || experimental)
                throw new InvalidOperationException(Pick("收藏品只能单件放入收藏箱。", "Add one collectible at a time to the collection box."));
            if (DlcProgress.CollectionBlock(d) is { } note) throw new InvalidOperationException(note);
            var item = d.ReadCollection().SingleOrDefault(c => c.Entry.Key == key);
            if (item?.Status != CollectionStatus.Missing || item.Entry.Quest && !d.CanReleaseImportantItems)
                throw new InvalidOperationException(Pick("已持有该收藏品，或存档不支持存放这份任务文件。",
                    "Already owned, or the save does not support storing this quest document."));
            d.FillCollection([key], learn: false);
            return;
        }
        bool questTarget = bag == 5 && accepted && access != "archived" && InventoryLayouts().GetValueOrDefault(key)?.bag == 5;
        if (!questTarget && bag is not (SaveDocument.InventoryBag or SaveDocument.StorageBag))
            throw new ArgumentOutOfRangeException("bag", Pick("请选择背包或个人仓库。", "Choose Inventory or Personal Storage."));
        // A confirmed direct addition only creates an inventory row. Do not grant
        // knowledge, advance a quest or create missing bags.
        if (accepted && access is not ("normal" or "experimental"))
        {
            if (custom || experimental)
                throw new InvalidOperationException(Pick("风险添加不接受自定义属性或试加选项。",
                    "Risky additions cannot use custom attributes or the experimental option."));
            uint charges = 1;
            bool timed = false;
            if (access != "archived")
            {
                if (!InventoryLayouts().TryGetValue(key, out var layout) || layout.charges == 0 ||
                    layout.stack == 0 || layout.stack != ItemRules.Stack(key))
                    throw new InvalidDataException(Pick("物品堆叠或充能数据缺失或不匹配。",
                        "Missing or incompatible stack or charge information."));
                if (layout.bag == 5 && access == "collection" && (count != 1 || d.Items.Any(i => i.Key == key)))
                    throw new InvalidOperationException(Pick("任务收藏品仅可在尚未持有时添加一件。",
                        "Only one copy of a missing quest collectible can be added."));
                charges = layout.charges;
                timed = layout.cooldown || charges != 1;
            }
            d.AddConfirmedBagRecord(key, count, bag, charges, timed);
            return;
        }
        if (access != (experimental ? "experimental" : "normal"))
            throw new InvalidOperationException(Pick("此项不支持直接添加，请在物品目录中查看说明。",
                "This item cannot be added directly. See the item catalog for details."));
        if (custom) d.AddCustomized(key, count, bag, Attributes(attributes), experimental);
        else d.AddBagRows([key], count, false, bag, experimental);
    }
}
