using System.Globalization;
using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class Session
{
    static InvalidDataException InvalidProgress() => new(Pick("所选记录无效或已改变，请重新选择。", "This selection is invalid or has changed. Select it again."));
    static uint[] ProgressKeys(JsonElement a, IEnumerable<uint> choices)
    {
        var allowed = choices.ToHashSet();
        var input = a.GetProperty("keys");
        if (input.ValueKind != JsonValueKind.Array || input.GetArrayLength() == 0 || input.GetArrayLength() > allowed.Count)
            throw InvalidProgress();
        return input.EnumerateArray().Select(k => k.TryGetUInt32(out uint key) && allowed.Remove(key) ? key : throw InvalidProgress()).ToArray();
    }

    static SaveField[] Vitals(SaveDocument d, Hero h)
    {
        var fields = h.Companion == null ? Fields(d, "CharacterStatusSaveData") : Fields(d, "MercenaryClanSaveData")
            .Named("_mercenaryDataList").Elements("MercenarySaveData").Single(r =>
                r.ChildFields.Named("_mercenaryNo").Scalar(d.blob, "MercenaryNo", 8) == h.Companion.Number).ChildFields;
        if (Number(d, fields.Named("_characterKey")) != h.Key) throw InvalidProgress();
        return [fields.Named("_currentHp"), fields.Named("_currentMp")];
    }

    static string? Vital(SaveDocument d, SaveField field) => field is { Present: true, TypeName: "TStat", MetaKind: 0, MetaSize: 8 } &&
        field.Scalar(d.blob, "TStat", 8) is ulong n and <= long.MaxValue ? n.ToString(CultureInfo.InvariantCulture) : null;

    static void SetVitals(SaveDocument d, JsonElement a)
    {
        var hero = Heroes(d).SingleOrDefault(h => h.Key == a.Key() && h.Number == a.Str("number")) ?? throw InvalidProgress();
        var fields = Vitals(d, hero);
        var data = (byte[])d.blob.Clone();
        bool changed = false;
        for (int i = 0; i < fields.Length; i++)
        {
            if (!a.TryGetProperty(i == 0 ? "hp" : "mp", out var v)) continue;
            if (Vital(d, fields[i]) == null || !long.TryParse(v.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out long n) ||
                n < (i == 0 ? 1 : 0)) throw InvalidProgress();
            BitConverter.GetBytes(n).CopyTo(data, fields[i].StartOffset);
            changed = true;
        }
        if (!changed) throw InvalidProgress();
        d.Transact(data, [hero.Companion == null ? "CharacterStatusSaveData" : "MercenaryClanSaveData"]);
    }

    static object Dyes(SaveDocument d)
    {
        var gear = GearCatalog.Shared;
        var targets = d.DyeCandidates().ToHashSet();
        var indices = d.Items.Select((item, index) => (item, index)).ToDictionary(x => x.item, x => x.index);
        return new
        {
            ready = d.CanDye, first = d.CanStartDyes,
            groups = gear.ColorGroups.Keys.Order().ToArray(), textures = GearCatalog.Textures,
            rows = d.ReadDyes().Where(p => targets.Contains(p.Item) && p.Item.Quantity == 1 &&
                p.Item.Number is not (0 or ulong.MaxValue) && !(DlcContent.Hidden && DlcContent.Shared.Items.Contains(p.Item.Key)))
                .Select(p => new
                {
                    index = indices[p.Item], key = p.Item.Key, serial = p.Item.Number.ToString(CultureInfo.InvariantCulture),
                    source = p.Item.Source.ToString(), bag = p.Item.Bag, slot = p.Item.Slot, owner = p.Item.OwnerCharacter,
                    parts = p.Parts, slots = gear.PartsOf(p.Item.Key).Select(n => new { part = n, material = gear.MaterialOf(p.Item.Key,n).ToString() })
                }).ToArray()
        };
    }

    static void DyeGear(SaveDocument d, InventoryItem item, JsonElement a)
    {
        if (item.Key != a.Key() || item.Number.ToString(CultureInfo.InvariantCulture) != a.Str("serial") ||
            !d.CanDye && (!d.CanStartDyes || !a.TryGetProperty("allowFirst", out var allow) || !allow.GetBoolean()))
            throw InvalidProgress();
        var slots = a.GetProperty("slots").Deserialize<int[]>() ?? throw InvalidProgress();
        DyePart? part = null;
        if (a.Str("action") == "paint")
        {
            var color = a.Str("rgb");
            if (color.Length != 6 || !uint.TryParse(color, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
                throw InvalidProgress();
            var grime = a.GetProperty("grime");
            byte? opacity = grime.ValueKind == JsonValueKind.Null ? null : grime.GetByte();
            if (opacity > 100) throw InvalidProgress();
            part = new(0, true, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, a.Key("group"),
                a.GetProperty("texture").GetUInt16(), opacity, a.GetProperty("hideSymbol").GetBoolean());
        }
        else if (a.Str("action") != "clear") throw InvalidProgress();
        d.ColorOwnedGear(item, slots, part);
    }

    static object Residents(SaveDocument d, string group)
    {
        var all = CompanionTypes.Shared;
        var roster = d.Layout.Blocks.Any(b => b.Name == "MercenaryClanSaveData") ? d.ReadCompanions() : [];
        bool canAdd = d.CanAddTo(group);
        var available = canAdd ? SaveDocument.ResidentChoices(group, roster).ToHashSet() : [];
        var count = SaveDocument.ResidentCount(group, roster);
        var links = roster.Any(c => c.Group == group) ? d.QuestLinked() : [];
        return new
        {
            canAdd, count = count.Counted, unique = count.Unique, limit = SaveDocument.ResidentLimit,
            rows = all.Residents.Where(p => all.Group(p.Key) == group && !(DlcContent.Hidden &&
                (DlcContent.Shared.Characters.Contains(p.Key) || DlcContent.Shared.Items.Contains(p.Value.Item))))
                .Select(p => new
                {
                    key = p.Key, item = p.Value.Item, unique = p.Value.Unique, add = available.Contains(p.Key),
                    owned = roster.Where(c => c.Key == p.Key).Select(c => new
                    {
                        number = c.Number.ToString(CultureInfo.InvariantCulture), canRemove = d.ReleaseBlock(c, links) == null
                    }).ToArray()
                }).ToArray()
        };
    }

    static void EditResident(SaveDocument d, string group, JsonElement a)
    {
        var all = CompanionTypes.Shared;
        uint key = a.Key();
        if (all.Group(key) != group || !all.Residents.TryGetValue(key, out var resident)) throw InvalidProgress();
        DlcContent.Refuse(DlcContent.Shared.Characters.Contains(key) || DlcContent.Shared.Items.Contains(resident.Item));
        switch (a.Str("action"))
        {
            case "add": d.AddCompanion(key); break;
            case "remove":
                var target = d.ReadCompanions().SingleOrDefault(c => c.Key == key &&
                    c.Number.ToString(CultureInfo.InvariantCulture) == a.Str("number")) ?? throw InvalidProgress();
                d.RemoveCompanion(target);
                break;
            default: throw InvalidProgress();
        }
    }

    object ReadProgress(SaveDocument d, JsonElement a)
    {
        string kind = a.Str("kind");
        switch (kind)
        {
            case "heroes":
                return new { rows = Heroes(d).Select(h =>
                {
                    var fields = Vitals(d, h);
                    return new { key = h.Key, number = h.Number, main = h.Companion == null, hp = Vital(d, fields[0]), mp = Vital(d, fields[1]) };
                }).ToArray() };
            case "guides": return new { keys = d.ReadPlayGuides() };
            case "tips": return new { keys = d.ReadTipHistory() };
            case "fishing":
                return new
                {
                    first = d.CanStartFishingRecords,
                    rows = d.ReadFishing().Where(f => !DlcContent.Hidden || !DlcContent.Shared.Knowledge.Contains(f.Fish.Key))
                        .Select(f => new
                        {
                            key = f.Fish.Key, group = f.Fish.GroupKey, name = f.Fish.Name, level = f.Level,
                            size = f.Size, supported = f.Fish.RecordSupported, ready = f.RecordTypeAvailable
                        }).ToArray()
                };
            case "dyes": return Dyes(d);
            case "stations": case "resources":
                var map = d.ReadMap();
                return new { seen = map.Discoveries.Keys, levels = map.Knowledge };
            case "fish": case "insect": return Residents(d, kind);
            case "furniture": case "collection": case "friends": return DlcProgress.Read(d, a, shared: true);
            default: throw InvalidProgress();
        }
    }

    void EditProgress(SaveDocument d, JsonElement a)
    {
        string kind = a.Str("kind");
        switch (kind)
        {
            case "heroes": SetVitals(d, a); break;
            case "materials": FillRecipeMaterials(d, a); break;
            case "guides": case "tips":
                using (var guides = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(home,"catalog","play-guides.json"))))
                {
                    var ids = guides.RootElement.EnumerateObject().Where(p => kind == "tips" || p.Value.GetProperty("journal").GetBoolean())
                        .Select(p => uint.Parse(p.Name, CultureInfo.InvariantCulture));
                    var selected = ProgressKeys(a, ids);
                    bool register = a.GetProperty("register").GetBoolean();
                    if (kind == "tips") d.SetTipHistory(selected, register);
                    else d.SetPlayGuides(selected, register);
                }
                break;
            case "fish": case "insect": EditResident(d, kind, a); break;
            case "fishing":
                if (a.Str("action") == "remove") d.RemoveFishingRecord(a.Key());
                else if (a.Str("action") == "size")
                {
                    if (d.CanStartFishingRecords && (!a.TryGetProperty("allowFirst", out var allow) || !allow.GetBoolean()))
                        throw InvalidProgress();
                    d.SetFishingRecord(a.Key(), a.GetProperty("size").GetDouble());
                }
                else throw InvalidProgress();
                break;
            case "furniture": case "collection": case "friends": DlcProgress.Apply(d, a, shared: true); break;
            case "stations": case "resources":
            {
                var scenes = a.GetProperty("scenes").Deserialize<string[]>() ?? throw InvalidProgress();
                int group = a.Int("group");
                if ((kind == "stations" ? group is < 9 or > 17 : group is < 23 or > 35) || scenes.Length == 0) throw InvalidProgress();
                var valid = MapAction.All[group].Scenes.ToHashSet();
                if (scenes.Any(scene => !valid.Remove(scene))) throw InvalidProgress();
                d.ActivateMapEntries(scenes.Select(scene => new MapEntry(group, Scene: scene)).ToArray());
                break;
            }
            case "journal":
            {
                uint root = a.Key("root");
                if (root is not (2 or 4 or 5 or 6 or 7 or 8 or 9 or 11 or 14 or 15 or 19 or 77 or 98)) throw InvalidProgress();
                var keys = ProgressKeys(a, KnowledgeCatalog.Shared.ItemPaths.Where(p => p.Value.Contains(root) &&
                    (!DlcContent.Hidden || !DlcContent.Shared.Knowledge.Contains(p.Key))).Select(p => p.Key));
                var action = a.Str("action") switch
                {
                    "learn" => KnowledgeAction.Learn, "max" => KnowledgeAction.LearnMaximum,
                    "forget" => KnowledgeAction.Unlearn, _ => throw InvalidProgress()
                };
                // Memory Fragment has an extra shared journal key outside the individual entries.
                if (root == 77 && action != KnowledgeAction.Unlearn)
                {
                    var memory = MapAction.All[19];
                    uint[] shared = memory.Keys.Except(memory.CountKeys ?? memory.Keys).ToArray();
                    d.EditKnowledgeKeys([.. keys, .. shared], action, 1);
                }
                else d.EditKnowledge(keys, action);
                break;
            }
            default: throw InvalidProgress();
        }
    }
}
