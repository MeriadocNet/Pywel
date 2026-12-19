using System.Text.Json;
using CDSE.Core.Saves;

namespace CDSE.Core.Catalogs;

// Per-item limits from the shipped catalog or the last game sync, swapped as one so a reader never sees a mix.
public static class ItemRules
{
    private sealed record Catalog(Rule[] Items);
    internal sealed record Classification(int DetailKey);
    internal sealed record Rule(uint ItemKey, int SocketLimit, ulong MaxStack, uint GearTag = 0, uint[]? GearTags = null, bool Addable = false,
        Classification? GameClassification = null, string Name = "", string InternalName = "");
    private sealed record Limits(Rule[] Index, Dictionary<uint, int> Sockets, Dictionary<uint, ulong> Stacks, Dictionary<uint, int> Enchants,
        Dictionary<uint, uint> GearTags, Dictionary<uint, uint[]> EquipTags, HashSet<uint> Addable, HashSet<uint> Equipment);
    private static readonly Lazy<HashSet<uint>> CollectionBox = new(() => CollectionCatalog.Shared.Items.Select(i => i.Key).ToHashSet());
    // Read on first use: the editor loads the synced cache at startup, and parsing the shipped catalog first would be wasted.
    // A load that lands while another thread reads the shipped one is kept.
    private static volatile Limits? loaded;
    private static Limits Rules => loaded ?? LoadShipped();
    private static Limits LoadShipped()
    {
        var shipped = Shipped();
        return Interlocked.CompareExchange(ref loaded, shipped, null) ?? shipped;
    }

    public static int Sockets(uint key) => Rules.Sockets.GetValueOrDefault(key);
    /// <summary>How many of an item the game shows in one slot: 1 for items that never stack, 0 for an unknown item.</summary>
    public static ulong Stack(uint key) => Rules.Stacks.GetValueOrDefault(key, WinterFurniture(key) ? 50ul : key == 1007081 ? 10ul : 0ul);
    // These five ordinary furniture stacks were added after the pinned catalog.
    // Build 27464221: bag 2, one charge, no cooldown, zero sockets. Session
    // also requires that the item exists in the installed client catalog.
    internal static bool WinterFurniture(uint key) => key is >= 1007082 and <= 1007086;
    /// <summary>Whether the game lets this equipment hold this Abyss Gear. Without known tags nothing is ruled out.</summary>
    public static bool Fits(uint equipment, uint gear) => !Rules.EquipTags.TryGetValue(equipment, out var tags) ||
        !Rules.GearTags.TryGetValue(gear, out uint tag) || tags.Contains(tag);
    // Inserting a gear requires positive evidence on both sides. Fits alone accepts unknown keys.
    internal static bool CanInsert(uint equipment, uint gear) => Rules.GearTags.TryGetValue(gear, out var tag) &&
        Rules.EquipTags.TryGetValue(equipment, out var tags) && tags.Contains(tag) && CanAdd(gear);
    internal static bool CanCustomize(uint key) => Rules.Equipment.Contains(key);
    // Keep every known name searchable, even if a newer client no longer ships that ID.
    internal static IEnumerable<Rule> ReferenceItems => Rules.Index;
    internal static bool IsCollection(uint key) => CollectionBox.Value.Contains(key);
    internal static bool Visible(uint key) => !DlcContent.Hidden || !DlcContent.Shared.Items.Contains(key);

    // Editions overlap. The Collector's Edition includes both Deluxe and Ultimate.
    // Keep Portal separate from the five-piece PlayStation armor set.
    internal static string? Reward(uint key) => key switch
    {
        1001422 or (>= 1005282 and <= 1005289) => "preorder",
        13604 or 1000521 or 1000524 or 1000546 or 1000560 or 1000567 or
            1000591 or 1512009 or 1513009 or 1562354751 => "deluxe",
        300023 or 1000082 or 1000083 or 10044 or 1511001 or 1512001 or 1513001 or 1514001 => "ultimate",
        1000303 or 697368607 or 1473348912 or 1955057078 or 2094675372 => "ps5",
        1002555 or (>= 1003188 and <= 1003208) => "scout",
        1004909 or 1005102 or 1005305 or 1005306 or 1005585 or 1005591 or 1006026 or 1006234 => "ocean",
        1007080 => "portal",
        _ => null
    };

    public static bool CanAdd(uint key) => (Rules.Addable.Contains(key) || WinterFurniture(key) ||
        (Reward(key) != null && Stack(key) == 1)) && !IsCollection(key) && Visible(key);

    // Only the item picker can explicitly opt in after checking the installed row layout.
    // Never relax the rules used by socket insertion, dye presets or other callers.
    internal static bool CanAddToBag(uint key, bool experimental) => experimental
        ? Stack(key) > 0 && !IsCollection(key) && Visible(key) && !CanAdd(key)
        : CanAdd(key);
    // -1 for an item without enchant levels.
    internal static int Enchant(uint key) => Rules.Enchants.GetValueOrDefault(key, -1);

    internal static Rule[] ReadItems(Stream stream)
    {
        var items = JsonSerializer.Deserialize<Catalog>(stream, Embedded.Options)?.Items ?? throw new InvalidDataException("Missing item limits.");
        if (items.Any(i => i is null || i.ItemKey == 0 || i.SocketLimit is < 0 or > 5)) throw new InvalidDataException("Invalid socket limits.");
        if (items.Select(i => i.ItemKey).Distinct().Count() != items.Length) throw new InvalidDataException("Duplicate item limits.");
        return items;
    }

    private static Limits Read(Stream items, Stream enchantLimits)
    {
        var rules = ReadItems(items);
        var enchants = JsonSerializer.Deserialize<Dictionary<uint, int>>(enchantLimits) ?? throw new InvalidDataException("Invalid enchant limits.");
        if (enchants.Any(p => p.Key == 0 || p.Value is < 0 or > 10)) throw new InvalidDataException("Invalid enchant limits.");
        return new(rules, rules.ToDictionary(i => i.ItemKey, i => i.SocketLimit), rules.ToDictionary(i => i.ItemKey, i => i.MaxStack), enchants,
            rules.Where(i => i.GearTag != 0).ToDictionary(i => i.ItemKey, i => i.GearTag),
            rules.Where(i => i.GearTags is not null).ToDictionary(i => i.ItemKey, i => i.GearTags!),
            rules.Where(i => i.Addable).Select(i => i.ItemKey).ToHashSet(),
            // Game detail groups from one-handed weapons through armour, accessories, mount and pet gear.
            rules.Where(i => i.MaxStack == 1 && (i.GameClassification?.DetailKey is >= 18279 and <= 18297 ||
                enchants.ContainsKey(i.ItemKey) || i.SocketLimit > 0)).Select(i => i.ItemKey).ToHashSet());
    }

    private static Limits Shipped()
    {
        using var items = Embedded.Open("ItemCatalog.json");
        using var enchants = Embedded.Open("MaxEnchant.json");
        return Read(items, enchants);
    }

    public static void Reset() => loaded = null;
    public static void LoadCache(string root)
    {
        using var items = File.OpenRead(Path.Combine(root, "data/item_names.json"));
        using var enchants = File.OpenRead(Path.Combine(root, "data/max_enchant_map.json"));
        loaded = Read(items, enchants);
    }
}
