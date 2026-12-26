using System.Globalization;
using System.Text;
using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// Mounts, pets and vehicles share MercenarySaveData with workers and story characters.
// Only the explicitly supported groups and their own gear sets are editable.
internal static class Animals
{
    const string Block = "MercenaryClanSaveData";
    static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    static GearCatalog Gear => GearCatalog.Shared;
    static bool Animal(Companion c) => c.Group is "horse" or "special" or "experimental" or "dedicated" or "pet" or "wagon" or "ship";
    static bool ReadOnly(Companion c) => DlcContent.Hidden && DlcContent.Shared.Characters.Contains(c.Key);
    static InvalidOperationException Invalid() => new(Pick("请重新选择伙伴或载具并核对属性。", "Check the selected companion or vehicle and its attributes."));
    static InvalidOperationException InvalidGear() => new(Pick("装备或栏位不兼容，或物品已移动。请重新选择。", "The gear is incompatible or has moved. Select a compatible item again."));
    static InvalidDataException Unsupported() => new(Pick("不支持此伙伴的存档结构。", "Unsupported companion record format."));

    static Dictionary<ulong, SaveField> Roster(byte[] raw, ParcLayout layout) =>
        SaveRecords.Read(raw, layout, Block).Fields.Named("_mercenaryDataList").Elements("MercenarySaveData")
            .ToDictionary(row => row.ChildFields.Named("_mercenaryNo").Scalar(raw, "MercenaryNo", 8));

    // Bounds are for nonnegative values in the signed save fields, not inferred gameplay caps.
    sealed record Stat(string Id, string Zh, string En, string Field, string Type, int Size, ulong Max, bool Nested = false);
    static readonly Stat[] Fields =
    [
        new("level", "等级", "Level", "_level", "TLevel", 4, int.MaxValue, true),
        new("exp", "经验值", "Experience", "_exp", "TExperience", 8, long.MaxValue, true),
        new("skillPoints", "剩余技能点", "Unspent skill points", "_remainSkillPoint", "TSkillPoint", 2, (ulong)short.MaxValue),
        new("hp", "当前生命值", "Current HP", "_currentHp", "TStat", 8, long.MaxValue),
        new("mp", "当前 MP", "Current MP", "_currentMp", "TStat", 8, long.MaxValue)
    ];

    static IEnumerable<(Stat Stat, SaveField Parent, SaveField Field)> Available(SaveField row)
    {
        foreach (var stat in Fields)
        {
            var owner = stat.Nested ? row.ChildFields.Named("_levelData") : row;
            if (stat.Nested && (!owner.Present || owner.ChildTypeName != "ExperienceLevelSaveData")) continue;
            var field = owner.ChildFields.SingleOrDefault(f => f.Name == stat.Field);
            if (field is { MetaKind: 0 } && field.TypeName == stat.Type && field.MetaSize == stat.Size)
                yield return (stat, owner, field);
        }
    }

    static string SlotLabel(GearSlot slot)
    {
        if (slot.Types.Length > 1) return Pick($"机械臂 {slot.Number + 1}", $"Arm {slot.Number + 1}");
        var name = Gear.EquipTypes.GetValueOrDefault(slot.Types.SingleOrDefault())?.GetValueOrDefault("en");
        if (name == null) return Pick($"栏位 {slot.Number + 1}", $"Slot {slot.Number + 1}");
        return Pick(name switch
        {
            "Champron" => "马面", "Barding" => "马甲", "Saddle" => "马鞍", "Stirrups" => "马镫", "Horseshoes" => "马蹄铁",
            "Pet Helm" => "宠物头盔", "Pet Outfit" => "宠物服装", "Pet Accessories" => "宠物饰品",
            "Dragon Armor" => "龙铠", "Special Mount Armor" => "坐骑鞍具",
            "Wheel" => "车轮", "Lantern" => "马车灯", "Cargo Hold" => "货箱", "Driver's Seat" => "马夫座椅",
            "Figurehead" => "船首像", "Stern" => "船尾", "Sail" => "船帆", "Cannon" => "舰炮",
            "Bow Cannon" => "船首炮", "Transporter" => "传送装置", "Turtle Ship Bow Cannon" => "龟首船首炮",
            "Armor" => "机械装甲", "Inventory" => "推进器", "Footwear" => "机械底盘",
            _ => name
        }, name);
    }

    static bool ValidItem(uint key, HashSet<uint> installed) =>
        installed.Contains(key) && ItemRules.Visible(key) && ItemRules.Stack(key) == 1;

    // Wagon parts have standard, unstacked item rows but are not listed in
    // the general equipment factory. Check the active client's layout as well
    // as the vehicle-specific fit (WearablesFor on read, CanWear on write).
    static bool CanMake(Companion c, uint key, IReadOnlyDictionary<uint, string>? access) =>
        c.Group == "wagon" ? access?.GetValueOrDefault(key) is "normal" or "experimental" : Gear.CanMake(key);

    static bool CanTake(InventoryItem i) => i.Source == ItemSource.Inventory &&
        i.Bag is SaveDocument.InventoryBag or SaveDocument.StorageBag && i.Quantity == 1;

    internal static object[] Stats(SaveDocument doc, SaveField row) => Available(row).Select(p => new
        {
            id = p.Stat.Id, label = Pick(p.Stat.Zh, p.Stat.En),
            value = p.Field.Present ? p.Field.Scalar(doc.blob, p.Stat.Type, p.Stat.Size).ToString(Culture) : "",
            min = "0", max = p.Stat.Max.ToString(Culture)
        }).ToArray();

    internal static object[] Read(SaveDocument doc, IEnumerable<uint> keys, IReadOnlyDictionary<uint, string>? access = null)
    {
        if (!doc.Layout.Blocks.Any(b => b.Name == Block)) return [];
        var installed = keys.ToHashSet();
        var rows = Roster(doc.blob, doc.Layout);
        var details = doc.ReadCompanionDetails();
        var indices = doc.Items.Select((item, index) => (item, index)).ToDictionary(p => p.item, p => p.index);
        var owned = doc.Items.Where(i => CanTake(i) && Gear.Wearables.ContainsKey(i.Key) &&
            ValidItem(i.Key, installed) && doc.CanMoveGear(i)).ToArray();

        object Entry(InventoryItem i) => new
        {
            key = i.Key, number = i.Number.ToString(Culture), index = indices[i], bag = i.Bag, enchantLevel = i.EnchantLevel
        };

        return doc.ReadCompanions().Where(Animal).Select(c =>
        {
            var detail = details[c.Number];
            bool readOnly = ReadOnly(c);
            var slots = doc.GearOf(c).Select(s =>
            {
                var compatible = Gear.WearablesFor(c.Key, s.Number).Where(k => ValidItem(k, installed)).ToHashSet();
                bool locked = readOnly || s.Item != null && (!ItemRules.Visible(s.Item.Key) || !doc.CanMoveGear(s.Item));
                return new
                {
                    slot = s.Number, label = SlotLabel(s), required = s.Required, readOnly = locked,
                    item = s.Item == null ? null : Entry(s.Item),
                    choices = locked ? [] : compatible.Where(k => k != s.Item?.Key && CanMake(c, k, access)).Order().ToArray(),
                    owned = locked ? [] : owned.Where(i => compatible.Contains(i.Key)).Select(Entry).ToArray()
                };
            }).ToArray();
            var stats = Stats(doc, rows[c.Number]);
            return new
            {
                number = c.Number.ToString(Culture), key = c.Key, group = c.Group, name = c.Name ?? "",
                main = detail.Main, dead = detail.Dead, readOnly, slots, stats, experimental = SaveDocument.ExperimentalMount(c.Key)
            };
        }).ToArray();
    }

    static ulong Serial(JsonElement a, string property)
    {
        var text = a.Str(property);
        if (text == "" && property != "number") return 0;
        return ulong.TryParse(text, NumberStyles.None, Culture, out ulong n) && n is not (0 or ulong.MaxValue) ? n : throw Invalid();
    }

    internal static void Edit(SaveDocument doc, JsonElement a, IEnumerable<uint> keys, IReadOnlyDictionary<uint, string>? access = null)
    {
        ulong number = Serial(a, "number");
        var c = doc.ReadCompanions().SingleOrDefault(row => row.Number == number);
        if (c == null || c.Key != a.Key() || !Animal(c)) throw Invalid();
        DlcContent.Refuse(ReadOnly(c));
        switch (a.Str("action"))
        {
            case "stats": EditStats(doc, c, a); return;
            case "gear": break;
            default: throw Invalid();
        }
        int slot = a.Int("slot");
        var current = doc.GearOf(c).SingleOrDefault(s => s.Number == slot) ?? throw InvalidGear();
        var previous = Serial(a, "previous");
        var source = Serial(a, "source");
        var item = a.Key("item");
        if (!a.GetProperty("bag").TryGetUInt16(out var bag) || bag is not (SaveDocument.InventoryBag or SaveDocument.StorageBag)
            || previous != (current.Item?.Number ?? 0) ||
            current.Item is { } old && (!ItemRules.Visible(old.Key) || !doc.CanMoveGear(old))) throw InvalidGear();
        if (item == 0)
        {
            if (current.Required || current.Item == null || source != 0) throw InvalidGear();
        }
        else
        {
            if (!ValidItem(item, keys.ToHashSet()) || !Gear.CanWear(c.Key, slot, item)) throw InvalidGear();
            if (source == 0)
            {
                if (item == current.Item?.Key || !CanMake(c, item, access)) throw InvalidGear();
            }
            else if (!doc.Items.Any(i => CanTake(i) && i.Number == source && i.Key == item && i.Bag == bag &&
                     doc.CanMoveGear(i))) throw InvalidGear();
        }
        doc.ChangeWornItem(c, slot, previous, item, source, bag, current.Required);
    }

    internal static void EditSkillGear(SaveDocument doc, JsonElement a, string home, IEnumerable<uint> keys)
    {
        ulong number = Serial(a, "number");
        var c = doc.ReadCompanions().SingleOrDefault(row => row.Number == number && row.Key == a.Key());
        if (c == null || !Animal(c)) throw Invalid();
        DlcContent.Refuse(ReadOnly(c));
        uint skill = a.Key("skill");
        bool enable = a.GetProperty("enable").GetBoolean();
        var set = AnimalSkills.GearFor(home, c.Key, skill);
        if (set.Length == 0 || set.Select(x => x.slot).Distinct().Count() != set.Length)
            throw InvalidGear();
        var slots = doc.GearOf(c).ToDictionary(s => s.Number);
        var changes = a.GetProperty("parts").EnumerateArray().ToDictionary(p => p.Int("slot"));
        // Only change slots whose current gear differs from the requested set state.
        var needed = set.Where(x => slots.TryGetValue(x.slot, out var s) && (s.Item?.Key == x.item) != enable).ToArray();
        if (needed.Length == 0 || changes.Count != needed.Length || set.Any(x => !slots.ContainsKey(x.slot))) throw InvalidGear();
        doc.ChangeCompanionSet(staged =>
        {
            foreach (var (slot, item) in needed)
            {
                if (!changes.TryGetValue(slot, out var part) || part.Key("item") != (enable ? item : 0)) throw InvalidGear();
                Edit(staged, JsonSerializer.SerializeToElement(new
                {
                    number = c.Number.ToString(Culture), key = c.Key, action = "gear", slot,
                    previous = part.Str("previous"), source = part.Str("source"), item = part.Key("item"), bag = part.Int("bag")
                }), keys);
            }
            var after = staged.GearOf(c).ToDictionary(s => s.Number);
            if (set.Any(x => (after[x.slot].Item?.Key == x.item) != enable)) throw InvalidGear();
        });
    }

    internal static void EditStats(SaveDocument doc, Companion c, JsonElement a)
    {
        var raw = doc.blob;
        var row = Roster(raw, doc.Layout)[c.Number];
        var fields = Available(row).ToDictionary(p => p.Stat.Id);
        var edits = new List<(SaveField Parent, SaveField Field, byte[] Value)>();
        if (a.TryGetProperty("name", out var name))
        {
            if (name.ValueKind != JsonValueKind.String) throw Invalid();
            var text = name.GetString()!.Trim();
            if (text.Length > SaveDocument.MaxCompanionName || text.Any(char.IsControl))
                throw new InvalidDataException(Pick("名称最多 64 个字符，不能包含控制字符。",
                    "Names support up to 64 characters without control characters."));
            var f = row.ChildFields.Named("_mercenaryName");
            if (f.TypeName != "staticstringA" || f.MetaKind != 1) throw Unsupported();
            var encoded = new UTF8Encoding(false, true).GetBytes(text);
            edits.Add((row, f, text.Length == 0 ? [] : [.. BitConverter.GetBytes(encoded.Length), .. encoded]));
        }
        if (a.TryGetProperty("stats", out var stats))
        {
            if (stats.ValueKind != JsonValueKind.Object) throw Invalid();
            foreach (var property in stats.EnumerateObject())
            {
                if (!fields.Remove(property.Name, out var p) || property.Value.ValueKind != JsonValueKind.String)
                    throw Invalid();
                var input = property.Value.GetString()!;
                byte[] bytes = [];
                if (input.Length != 0)
                {
                    if (!ulong.TryParse(input, NumberStyles.None, Culture, out var value) || value > p.Stat.Max)
                        throw new InvalidDataException(Pick($"{p.Stat.Zh}必须为 0 到 {p.Stat.Max} 的整数。",
                            $"{p.Stat.En} must be an integer from 0 to {p.Stat.Max}."));
                    bytes = BitConverter.GetBytes(value)[..p.Stat.Size];
                }
                edits.Add((p.Parent, p.Field, bytes));
            }
        }
        if (edits.Count == 0) throw Invalid();
        edits.RemoveAll(e => raw.AsSpan(e.Field.StartOffset, e.Field.EndOffset - e.Field.StartOffset).SequenceEqual(e.Value));
        if (edits.Count == 0) return;

        // Optional fields can share both mask bytes and insertion offsets. Combine each group in schema
        // order so a single transaction can materialize level, experience, HP and MP on a new pet.
        var regions = new List<(int Start, int End, Func<int, byte[]> Encode)>();
        var masks = new Dictionary<int, byte>();
        foreach (var (parent, field, value) in edits)
        {
            if (BitConverter.ToUInt16(raw, parent.StartOffset) != parent.ChildMaskByteCount ||
                field.FieldIndex / 8 >= parent.ChildMaskByteCount) throw Unsupported();
            int offset = parent.StartOffset + 2 + field.FieldIndex / 8;
            int bit = 1 << (field.FieldIndex % 8);
            int mask = masks.GetValueOrDefault(offset, raw[offset]);
            masks[offset] = (byte)(value.Length == 0 ? mask & ~bit : mask | bit);
        }
        foreach (var (offset, value) in masks)
            if (value != raw[offset]) regions.Add((offset, offset + 1, _ => [value]));
        foreach (var group in edits.GroupBy(e => e.Field.StartOffset))
        {
            var bytes = group.OrderBy(e => e.Field.FieldIndex).SelectMany(e => e.Value).ToArray();
            regions.Add((group.Key, group.Max(e => e.Field.EndOffset), _ => bytes));
        }
        var candidate = RecordLists.RewriteRegions(raw, n => new byte[n], regions);
        doc.Transact(candidate, [Block], (layout, _) =>
        {
            var after = Roster(candidate, layout)[c.Number];
            if (after.ChildFields.Named("_characterKey").Scalar(candidate, "CharacterKey", 4) != c.Key) throw Unsupported();
            foreach (var edit in edits)
            {
                var parent = edit.Parent == row ? after : after.ChildFields.Named("_levelData");
                var field = parent.ChildFields.Named(edit.Field.Name);
                if (field.Present != (edit.Value.Length > 0) ||
                    !candidate.AsSpan(field.StartOffset, field.EndOffset - field.StartOffset).SequenceEqual(edit.Value))
                    throw Unsupported();
            }
        });
    }
}
