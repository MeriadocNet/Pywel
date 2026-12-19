using System.Globalization;
using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static class AnimalSkills
{
    const string Block = "MercenaryClanSaveData";
    sealed record Unlock(uint skill, uint knowledge, uint level);
    sealed record Progress(uint max, Unlock[] skills);
    sealed record Catalog(Dictionary<uint, Progress> characters, Dictionary<uint, uint> gear);
    static InvalidOperationException Invalid() => new(Pick("请核对坐骑或宠物、技能及等级。", "Check the mount or pet, ability and level."));
    static InvalidDataException Unsupported() => new(Pick("此存档中的能力标记不受支持。", "Unsupported ability flag in this save."));
    static bool Supported(Companion c) => c.Group is "horse" or "pet" or "special" or "dedicated" or "ship";
    static bool Hidden(uint key) => DlcContent.Hidden && DlcContent.Shared.Characters.Contains(key);
    static Catalog Load(string home) => JsonSerializer.Deserialize<Catalog>(
        File.ReadAllBytes(Path.Combine(home, "catalog", "animal-skills.json"))) ?? throw Invalid();

    static string Label(uint id) => id switch
    {
        9136 => Pick("保持依附", "Stay attached"),
        9137 => Pick("协同攻击", "Assist in combat"),
        9138 => Pick("狩猎采集", "Hunt and gather"),
        9139 => Pick("海洋探索套装", "Marine exploration set"),
        11860 => Pick("潜水套装", "Diving set"),
        11840 => Pick("陆地活动", "Ground movement"),
        11850 => Pick("水中活动", "Water movement"),
        11851 => Pick("空中活动", "Flight"),
        75080 => Pick("凤凰被动能力", "Phoenix passive"),
        12001 => Pick("待机", "Idle"),
        12009 => Pick("耐力检测", "Stamina check"),
        >= 12002 and <= 12005 => Pick($"移动 {id - 12001}", $"Movement {id - 12001}"),
        12341 => Pick("特殊坐骑移动 4", "Special mount movement 4"),
        1000011 => Pick("海豹探测", "Seal detection"),
        1000014 => Pick("水雷", "Sea mine"),
        1000020 => Pick("海豚探测", "Dolphin detection"),
        1000021 => Pick("蝠鲼电击", "Manta ray stun"),
        1000022 => Pick("虎鲸撕咬", "Orca bite"),
        1000023 => Pick("鲨鱼撕咬", "Shark bite"),
        1000024 => Pick("翻车鱼气泡", "Sunfish bubble"),
        1000025 => Pick("海龟护盾", "Sea turtle shield"),
        1000053 => Pick("船舶探测", "Ship detection"),
        _ => Pick($"技能 {id}", $"Skill {id}")
    };

    static string Name(Unlock skill, Dictionary<uint, string> names)
    {
        if (skill.skill is >= 12001 and <= 12005 or 12009 or 12341 ||
            !names.TryGetValue(skill.knowledge, out string? name) || string.IsNullOrWhiteSpace(name))
            return Label(skill.skill);
        // The game's button hints contain input binding tokens the editor cannot resolve.
        int hint = name.IndexOfAny(['(', '（']);
        return hint > 0 && name.Contains("{Key:") ? name[..hint].TrimEnd() : name;
    }

    static IEnumerable<(int slot, uint item, uint skill)> Gear(Catalog data, uint key)
    {
        if (Hidden(key)) yield break;
        var catalog = GearCatalog.Shared;
        int count = catalog.SlotsOf(key).Length;
        foreach (var (item, skill) in data.gear)
        {
            if (skill is not (9136 or 9137 or 9138 or 9139 or 11860) || !ItemRules.Visible(item)) continue;
            for (int slot = 0; slot < count; slot++)
                if (catalog.CanWear(key, slot, item)) yield return (slot, item, skill);
        }
    }

    internal static (int slot, uint item)[] GearFor(string home, uint key, uint skill) =>
        Gear(Load(home), key).Where(g => g.skill == skill).Select(g => (g.slot, g.item)).OrderBy(g => g.slot).ToArray();

    static Dictionary<ulong, SaveField> Rows(byte[] blob, ParcLayout layout) =>
        SaveRecords.Read(blob, layout, Block).Fields.Named("_mercenaryDataList").Elements("MercenarySaveData")
            .ToDictionary(row => row.ChildFields.Named("_mercenaryNo").Scalar(blob, "MercenaryNo", 8));

    static SaveField? Flag(SaveField row) => row.ChildFields.SingleOrDefault(
        f => f is { Name: "_isBlockedAbility", MetaKind: 0, TypeName: "bool", MetaSize: 1 });

    internal static object[] Read(SaveDocument d, string home)
    {
        if (!d.Layout.Blocks.Any(b => b.Name == Block)) return [];
        var data = Load(home);
        var labels = JsonSerializer.Deserialize<Dictionary<uint, string>>(File.ReadAllBytes(
            Path.Combine(home, "catalog", English ? "knowledge-en.json" : "knowledge.json"))) ?? throw Invalid();
        var rows = Rows(d.blob, d.Layout);
        var details = d.ReadCompanionDetails();
        return d.ReadCompanions().Where(Supported).Select(c =>
        {
            var row = rows[c.Number];
            var flag = Flag(row);
            var info = data.characters.GetValueOrDefault(c.Key);
            var slots = d.GearOf(c);
            uint level = details[c.Number].Level ?? 1;
            bool locked = Hidden(c.Key);
            return new
            {
                number = c.Number.ToString(CultureInfo.InvariantCulture), key = c.Key, level,
                max = info?.max ?? 0, readOnly = locked, canBlock = !locked && flag != null,
                blocked = flag is { Present: true } && flag.Scalar(d.blob, "bool", 1) == 1,
                skills = (info?.skills ?? []).Select(s => new
                {
                    s.skill, label = Name(s, labels), level = Math.Max(1u, s.level),
                    passive = s.level == 0, active = s.level <= level
                }).ToArray(),
                gear = Gear(data, c.Key).Select(g => new
                {
                    g.item, g.skill, g.slot, label = Label(g.skill), active = slots[g.slot].Item?.Key == g.item
                }).ToArray()
            };
        }).ToArray();
    }

    internal static void Edit(SaveDocument d, JsonElement a, string home)
    {
        if (!ulong.TryParse(a.Str("number"), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
            number is 0 or ulong.MaxValue || d.ReadCompanions().SingleOrDefault(c => c.Number == number) is not { } animal ||
            animal.Key != a.Key() || !Supported(animal) || Hidden(animal.Key)) throw Invalid();
        switch (a.Str("action"))
        {
            case "block":
                SetBlock(d, animal, a.GetProperty("blocked").GetBoolean());
                return;
            case "level":
                uint target = a.Key("level");
                if (!Load(home).characters.TryGetValue(animal.Key, out var info) || info.max is not (3 or 5) ||
                    target == 0 || target > info.max) throw Invalid();
                if ((d.ReadCompanionDetails()[number].Level ?? 1) == target) return;
                // A fresh level has no partial XP. Level one is the game's implicit default.
                Animals.EditStats(d, animal, JsonSerializer.SerializeToElement(new
                {
                    stats = new { level = target == 1 ? "" : target.ToString(CultureInfo.InvariantCulture), exp = "" }
                }));
                return;
            default: throw Invalid();
        }
    }

    // This is the animal-wide flag in MercenarySaveData, not a per-skill toggle.
    static void SetBlock(SaveDocument d, Companion animal, bool blocked)
    {
        var row = Rows(d.blob, d.Layout)[animal.Number];
        var field = Flag(row) ?? throw Unsupported();
        if ((field.Present && field.Scalar(d.blob, "bool", 1) == 1) == blocked) return;
        if (BitConverter.ToUInt16(d.blob, row.StartOffset) != row.ChildMaskByteCount ||
            field.FieldIndex / 8 >= row.ChildMaskByteCount) throw Unsupported();
        int offset = row.StartOffset + 2 + field.FieldIndex / 8;
        int bit = 1 << (field.FieldIndex % 8);
        var raw = RecordLists.Relocate(d.blob, [(field.StartOffset, field.EndOffset, blocked ? [1] : [])], n => new byte[n]);
        raw[offset] = (byte)(blocked ? raw[offset] | bit : raw[offset] & ~bit);
        d.Transact(raw, [Block], (layout, _) =>
        {
            var changed = Rows(raw, layout)[animal.Number];
            if (changed.ChildFields.Named("_characterKey").Scalar(raw, "CharacterKey", 4) != animal.Key ||
                Flag(changed) is not { } check || check.Present != blocked ||
                blocked && check.Scalar(raw, "bool", 1) != 1) throw Unsupported();
        });
    }
}
