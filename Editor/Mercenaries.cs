using System.Globalization;
using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static class Mercenaries
{
    static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    static CompanionTypes Types => CompanionTypes.Shared;
    static InvalidOperationException Invalid() => new(Pick("佣兵或外观已变更，或不支持此操作。请重新选择。",
        "The mercenary or outfit changed, or this action isn't supported. Select again."));
    static bool ReadOnly(Companion c) => Types.ShopStaff(c.Key) ||
        DlcContent.Hidden && (Types.Characters[c.Key] == 73 || DlcContent.Shared.Characters.Contains(c.Key));

    static ulong Number(string text) => ulong.TryParse(text, NumberStyles.None, Culture, out ulong number) &&
        number is not (0 or ulong.MaxValue) ? number : throw Invalid();

    static HashSet<uint> Catalog(string home, string file)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(home, "catalog", file + ".json")));
        return json.RootElement.EnumerateObject().Select(p => uint.Parse(p.Name, Culture)).ToHashSet();
    }

    sealed record Level(uint level, uint exp, uint[] skills);

    static Dictionary<uint, Level[]> Levels(string home)
    {
        var data = JsonSerializer.Deserialize<Dictionary<uint, Level[]>>(
            File.ReadAllBytes(Path.Combine(home, "catalog", "mercenary-levels.json")));
        if (data == null || data.Any(p => p.Value.Length is not (1 or 5) ||
            p.Value.Where((level, i) => level.level != i + 1 || level.skills == null ||
                (i + 1 == p.Value.Length) != (level.exp == 0)).Any()))
            throw new InvalidDataException(Pick("请重新生成佣兵等级目录。", "Rebuild the mercenary level catalog."));
        return data;
    }

    static void CheckLevel(uint key, uint level, string home)
    {
        if (!Levels(home).TryGetValue(key, out var path) || level < 1 || level > path.Length)
            throw new InvalidOperationException(Pick("该佣兵不支持此等级。", "This level is unavailable for this mercenary."));
    }

    static uint[] Recruits(SaveDocument d, Companion[] roster, string home)
    {
        if (!d.CanAddWorkers) return [];
        var characters = Catalog(home, "characters");
        return SaveDocument.WorkerChoices(roster).Where(characters.Contains).ToArray();
    }

    static Dictionary<ulong, SaveField> Rows(SaveDocument d) =>
        SaveRecords.Read(d.blob, d.Layout, "MercenaryClanSaveData").Fields.Named("_mercenaryDataList")
            .Elements("MercenarySaveData").ToDictionary(r => r.ChildFields.Named("_mercenaryNo").Scalar(d.blob, "MercenaryNo", 8));

    // Do not discard a worker's belongings, detach a quest, or leave a dangling camp assignment.
    static string? Blocked(Companion c, CompanionDetail detail, SaveField row, HashSet<ulong> faction, HashSet<ulong> quests)
    {
        if (Types.ShopStaff(c.Key)) return Pick("商店雇员由游戏管理。", "Shop staff are managed by the game.");
        if (ReadOnly(c)) return Pick("请先切换到扩展内容模式。", "Switch to expansion mode first.");
        if (detail.Main || !SaveDocument.IsWorker(c.Key) || quests.Contains(c.Number))
            return Pick("剧情角色及任务关联佣兵不可解雇。", "Story and quest-linked mercenaries cannot be dismissed.");
        if (SaveDocument.RemoveBlock(c, detail, faction) != null ||
            row.ChildFields.Any(f => f.Present && f.Name is "_workStartTime" or "_workCompleteTime" or "_workKeyNameHash"))
            return Pick("请先在游戏内解除工作及营地指派。", "Clear work and camp assignments in game first.");
        if (row.ChildFields.Any(f => f.Present && (f.Name == "_recoveryItemNo" ||
            f.ListElements.Length != 0 && f.Name is "_equipItemList" or "_inventoryItemList" or "_sealedDropResultSubSaveItemList" or "_useItemReserveSlotSaveList")))
            return Pick("该佣兵仍携带物品或有装备关联。", "This worker still carries items or has equipment links.");
        return null;
    }

    static string SlotName(int slot) => slot switch
    {
        3 => Pick("头部", "Head"), 4 => Pick("盔甲", "Armor"), 5 => Pick("手套", "Gloves"),
        6 => Pick("鞋子", "Boots"), 15 => Pick("披风", "Cloak"), _ => throw Invalid()
    };

    // Copy the appearance, never transfer a real inventory item. Outfit copies have no serial.
    static bool Source(InventoryItem i) => i.Number is not (0 or ulong.MaxValue) && i.Quantity == 1 &&
        (i.Source == ItemSource.Equipment || i.Source == ItemSource.Inventory && i.Bag is 2 or 8);

    internal static object Read(SaveDocument d, string home)
    {
        const int limit = SaveDocument.GuestWorkerLimit;
        if (!d.Layout.Blocks.Any(b => b.Name == "MercenaryClanSaveData"))
            return new { members = Array.Empty<object>(), recruits = Array.Empty<uint>(), limit, count = 0 };
        var roster = d.ReadCompanions();
        var rows = Rows(d);
        var details = d.ReadCompanionDetails();
        var items = Catalog(home, "item-layouts");
        var progression = Levels(home);
        var indices = d.Items.Select((item, index) => (item, index)).ToDictionary(p => p.item, p => p.index);
        var owned = d.Items.Where(Source).GroupBy(i => i.Number).Where(g => g.Count() == 1).Select(g => g.Single()).ToArray();
        object[] Sources(HashSet<uint> keys) => owned.Where(i => keys.Contains(i.Key)).Select(i => new
        {
            key = i.Key, number = i.Number.ToString(Culture), index = indices[i], bag = i.Bag,
            equipped = i.Source == ItemSource.Equipment
        }).ToArray();
        var editable = roster.Any(c => SaveDocument.IsWorker(c.Key) && !ReadOnly(c));
        HashSet<ulong> faction = editable ? d.FactionWorkers() : [];
        HashSet<ulong> quests = editable ? SaveDocument.QuestLinks(d.blob, d.Layout).Select(q => q.Number).ToHashSet() : [];
        var members = roster.Where(c => c.Group == "mercenary").Select(c =>
        {
            var row = rows[c.Number];
            var detail = details[c.Number];
            bool readOnly = ReadOnly(c);
            var levels = progression.GetValueOrDefault(c.Key, []);
            var blocked = Blocked(c, detail, row, faction, quests);
            var slots = d.OutfitOf(c).Select(s =>
            {
                bool locked = readOnly || s.Item != null && !ItemRules.Visible(s.Item.Key);
                // Keep the native list intact. The opt-in list contains only additional models for this exact slot.
                bool Native(uint key) => GearCatalog.Shared.CanDress(c.Key, s.Number, key);
                HashSet<uint> extra = locked ? [] : SaveDocument.OutfitChoices(c, s.Number, crossHero: true).Where(items.Contains).ToHashSet();
                var compatible = extra.Where(Native).ToHashSet();
                extra.ExceptWith(compatible);
                return new
                {
                    slot = s.Number, label = SlotName(s.Number), readOnly = locked,
                    item = s.Item == null ? null : new { key = s.Item.Key, index = indices[s.Item] },
                    choices = compatible.Where(ItemRules.CanAdd).Order().ToArray(), owned = Sources(compatible),
                    crossChoices = extra.Where(ItemRules.CanAdd).Order().ToArray(), crossOwned = Sources(extra),
                    crossWorn = s.Item is { } worn && !Native(worn.Key) &&
                        GearCatalog.Shared.CanDress(c.Key, s.Number, worn.Key, crossHero: true)
                };
            }).ToArray();
            return new
            {
                key = c.Key, number = c.Number.ToString(Culture), name = c.Name ?? "", group = c.Group, type = Types.Characters[c.Key],
                main = detail.Main, dead = detail.Dead, workplace = detail.Workplace, readOnly, blocked, removable = blocked == null,
                stats = Animals.Stats(d, row), levels, skills = levels.SelectMany(l => l.skills).ToArray(), slots
            };
        }).ToArray();
        return new { members, recruits = Recruits(d, roster, home), limit, count = SaveDocument.GuestWorkerCount(roster) };
    }

    internal static void Edit(SaveDocument d, JsonElement a, string home)
    {
        uint key = a.Key();
        var roster = d.ReadCompanions();
        string action = a.Str("action");
        if (action == "recruit")
        {
            if (!Recruits(d, roster, home).Contains(key)) throw Invalid();
            d.AddWorker(key);
            return;
        }
        ulong number = Number(a.Str("number"));
        var c = roster.SingleOrDefault(c => c.Number == number && c.Key == key && c.Group == "mercenary") ?? throw Invalid();
        if (ReadOnly(c)) throw Invalid();
        switch (action)
        {
            case "level":
                uint target = a.Key("level");
                CheckLevel(key, target, home);
                if ((d.ReadCompanionDetails()[number].Level ?? 1) == target) return;
                Animals.EditStats(d, c, JsonSerializer.SerializeToElement(new { stats = new { level = target.ToString(Culture), exp = "" } }));
                return;
            case "stats":
                if (a.TryGetProperty("stats", out var stats) && stats.TryGetProperty("level", out var field) && field.GetString() != "")
                {
                    if (!uint.TryParse(field.GetString(), NumberStyles.None, Culture, out var level)) throw Invalid();
                    CheckLevel(key, level, home);
                }
                Animals.EditStats(d, c, a);
                return;
            case "remove":
                var note = Blocked(c, d.ReadCompanionDetails()[number], Rows(d)[number], d.FactionWorkers(),
                    SaveDocument.QuestLinks(d.blob, d.Layout).Select(q => q.Number).ToHashSet());
                if (note != null) throw new InvalidOperationException(note);
                d.RemoveWorker(c);
                return;
            case "reset":
                var looks = d.OutfitOf(c).Where(s => s.Item != null).ToArray();
                if (looks.Length == 0 || looks.Any(s => !ItemRules.Visible(s.Item!.Key))) throw Invalid();
                d.ResetOutfit(c);
                return;
            case "outfit":
                int slot = a.Int("slot");
                var current = d.OutfitOf(c).SingleOrDefault(s => s.Number == slot) ?? throw Invalid();
                if ((current.Item?.Key ?? 0) != a.Key("previous") || current.Item != null && !ItemRules.Visible(current.Item.Key)) throw Invalid();
                uint item = a.Key("item");
                string source = a.Str("source");
                bool crossHero = a.TryGetProperty("crossHero", out var flag) && flag.ValueKind == JsonValueKind.True;
                InventoryItem? copy = null;
                if (item == 0)
                {
                    if (current.Item == null || source != "") throw Invalid();
                }
                else
                {
                    if (!Catalog(home, "item-layouts").Contains(item) || !SaveDocument.OutfitChoices(c, slot, crossHero).Contains(item)) throw Invalid();
                    if (source != "")
                    {
                        ulong serial = Number(source);
                        copy = d.Items.SingleOrDefault(i => Source(i) && i.Number == serial);
                        if (copy?.Key != item) throw Invalid();
                    }
                    else if (!ItemRules.CanAdd(item)) throw Invalid();
                }
                d.SetOutfit(c, slot, item, copy, crossHero);
                return;
            default: throw Invalid();
        }
    }
}
