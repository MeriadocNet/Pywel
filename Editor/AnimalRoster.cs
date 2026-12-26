using System.Globalization;
using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static class AnimalRoster
{
    static readonly string[] Groups = ["horse", "special", "experimental", "pet", "wagon", "ship"];
    static bool Available(SaveDocument d) => d.Layout.Blocks.Any(b => b.Name == "MercenaryClanSaveData");
    static InvalidOperationException Invalid() => new(Pick("名单已变化或此类型不可增删，请重新选择。",
        "The roster changed or this type cannot be added or removed. Select again."));

    static string Blocked(SaveDocument d, string group, bool firstPet)
    {
        if (group == "ship" && DlcContent.Hidden)
            return Pick("船只需要启用「未知征途」模式。", "Ships require Charting the Unknown mode.");
        if (firstPet && !d.CanSpawnFirstPet)
            return Pick("请先在主世界保存游戏以确定首只宠物的位置。", "Save in the main world to set the first pet's location.");
        if (!firstPet && !d.CanAddTo(group == "experimental" ? "special" : group))
            return Pick("此存档缺少登记所需的数据。", "This save lacks the records needed for registration.");
        return "";
    }

    internal static object Read(SaveDocument d, IReadOnlySet<uint> installed)
    {
        if (!Available(d)) return new { groups = Array.Empty<object>(), owned = Array.Empty<object>() };
        var roster = d.ReadCompanions();
        var release = d.AnimalReleaseOptions(roster);
        var groups = Groups.Select(group =>
        {
            bool firstPet = group == "pet" && !roster.Any(c => c.Group == "pet");
            string blocked = Blocked(d, group, firstPet);
            bool firstVehicle = group is "wagon" or "ship" && !roster.Any(c => c.Group == group);
            bool trial = group == "experimental";
            IEnumerable<uint> keys = trial ? SaveDocument.ExperimentalMountChoices(roster, installed)
                : SaveDocument.CompanionChoices(group, roster).Order();
            var choices = keys.Select(key => new
                {
                    key, unique = SaveDocument.UniqueMount(key),
                    kind = CompanionTypes.Shared.Group(key),
                    noSlots = trial && GearCatalog.Shared.SlotsOf(key).Length == 0,
                    gear = GearCatalog.Shared.Comes.GetValueOrDefault(key, [])
                }).ToArray();
            return new { group, choices, blocked, firstPet, firstVehicle };
        }).ToArray();
        var owned = roster.Where(SaveDocument.RosterAnimal).Select(c => new
        {
            number = c.Number.ToString(CultureInfo.InvariantCulture), key = c.Key, group = c.Group,
            blocked = release[c.Number].Blocked, gear = release[c.Number].Gear
        }).ToArray();
        return new { groups, owned };
    }

    internal static void Edit(SaveDocument d, JsonElement a, IReadOnlySet<uint>? installed = null)
    {
        uint key = a.Key();
        var group = CompanionTypes.Shared.Group(key);
        if (!Available(d) || !Groups.Contains(group)) throw Invalid();
        DlcContent.Refuse(DlcContent.Shared.Characters.Contains(key));
        var roster = d.ReadCompanions();
        switch (a.Str("action"))
        {
            case "add":
                bool trial = a.TryGetProperty("experimental", out var flag) && flag.ValueKind == JsonValueKind.True;
                if (trial)
                {
                    if (installed == null) throw Invalid();
                    d.AddExperimentalMount(key, installed);
                    return;
                }
                if (!SaveDocument.CompanionChoices(group, roster).Contains(key)) throw Invalid();
                bool firstPet = group == "pet" && !roster.Any(c => c.Group == "pet");
                string blocked = Blocked(d, group, firstPet);
                if (blocked.Length != 0) throw new InvalidOperationException(blocked);
                if (firstPet) d.AddFirstPet(key);
                else d.AddCompanion(key);
                return;
            case "remove":
                if (!ulong.TryParse(a.Str("number"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                    id is 0 or ulong.MaxValue || roster.SingleOrDefault(c => c.Number == id && c.Key == key) is not { } animal)
                    throw Invalid();
                d.ReleaseAnimal(animal);
                return;
            default: throw Invalid();
        }
    }
}
