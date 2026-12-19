using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using Pywel;

internal static class InventoryCatalogTests
{
    // Independent membership lists catch a missing or misclassified reward in the editor.
    static readonly Dictionary<string, uint[]> Extras = new()
    {
        ["deluxe"] = [13604, 1000521, 1000524, 1000546, 1000560, 1000567, 1000591, 1512009, 1513009, 1562354751],
        ["ultimate"] = [300023, 1000082, 1000083, 10044, 1511001, 1512001, 1513001, 1514001],
        ["ps5"] = [1000303, 697368607, 1473348912, 1955057078, 2094675372],
        ["scout"] = [1002555, .. Enumerable.Range(1003188, 21).Select(i => (uint)i)],
        ["ocean"] = [1004909, 1005102, 1005305, 1005306, 1006026],
        ["portal"] = [1007080]
    };
    static readonly uint[] Ship = [1005585, 1005591, 1006234];

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Inventory catalog: " + detail);
    }

    public static void Run(string folder, string home, string dlcHome)
    {
        var path = Path.Combine(folder, "save.save");
        GameGuard.Running(path); // Test guard rejects any path outside the private copies.
        var original = File.ReadAllBytes(path);
        bool hidden = DlcContent.Hidden;
        try
        {
            CheckMode(path, original, home, false);
            if (LocalAssets.Installed(home)?.HasDlc == true) CheckMode(path, original, dlcHome, true);
        }
        finally { DlcContent.Hidden = hidden; }
        Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "source copy changed on disk");
    }

    static void CheckMode(string path, byte[] original, string root, bool dlc)
    {
        DlcContent.Hidden = !dlc;
        var session = new Session(root, backupHome: GameGuard.TestDirectory);
        session.Open(path);
        SaveDocument Doc() => session.Active!.Main;
        SaveDocument RoundTrip()
        {
            var bytes = SaveContainer.Encode(original, Doc().blob);
            var read = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
            Check(read.BlobSha256 == Doc().BlobSha256, "container roundtrip");
            return read;
        }
        void Change(string op, object? args = null)
        {
            var input = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
            input["revision"] = session.Revision;
            session.Change(op, JsonSerializer.SerializeToElement(input));
        }
        void Reject(object args)
        {
            var before = (session.Revision, Doc().BlobSha256);
            try { Change("add", args); }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or ArgumentOutOfRangeException)
            {
                Check(before == (session.Revision, Doc().BlobSha256), "rejected add changed the save or history");
                return;
            }
            throw new InvalidOperationException("Unexpected inventory addition: " + args);
        }

        var cfg = JsonSerializer.SerializeToElement(session.Read("config", JsonSerializer.SerializeToElement(new { })));
        var access = cfg.GetProperty("itemAccess").Deserialize<Dictionary<uint, string>>()!;
        var rewards = cfg.GetProperty("rewards").Deserialize<Dictionary<uint, string>>()!;
        var archived = cfg.GetProperty("archivedItems").Deserialize<Dictionary<uint, JsonElement>>()!;
        var gear = cfg.GetProperty("customizable").Deserialize<HashSet<uint>>()!;
        using var items = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "catalog", "items.json")));
        var installed = items.RootElement.EnumerateObject().Select(e => uint.Parse(e.Name)).ToHashSet();
        Check(installed.SetEquals(access.Keys), "missing installed items");
        Check(archived.Keys.ToHashSet().SetEquals(ItemRules.ReferenceItems.Select(r => r.ItemKey)
            .Where(k => !installed.Contains(k) && (dlc || !DlcContent.Shared.Items.Contains(k)))), "archive coverage");
        Check(cfg.GetProperty("addable").Deserialize<HashSet<uint>>()!.SetEquals(
            access.Where(p => p.Value == "normal").Select(p => p.Key)), "ordinary picker membership");
        foreach (var (group, ids) in Extras)
        {
            var expected = group == "ocean" && dlc ? ids.Concat(Ship) : ids;
            Check(rewards.Where(p => p.Value == group).Select(p => p.Key).ToHashSet().SetEquals(expected), group);
        }
        Check(rewards.All(p => access[p.Key] == "normal" && ItemRules.Stack(p.Key) == 1 &&
            gear.Contains(p.Key) == (p.Key != 1006026 && !Ship.Contains(p.Key))), "reward layout or customization");

        // Exercise shared rewards in base mode and the three additional ship parts with DLC.
        // Keep chunks within the actual free space and compress once per chunk.
        var additions = dlc ? Ship : Extras.Values.SelectMany(v => v).ToArray();
        foreach (ushort bag in new ushort[] { 2, 8 })
        {
            session.Open(path);
            var space = Doc().BagSpace(bag);
            foreach (var batch in additions.Chunk((int)(space.Total - space.Used)))
            {
                session.Open(path);
                var before = Doc().Items.Select(i => i.Number).ToHashSet();
                foreach (var key in batch) Change("add", new { key, bag, value = 1 });
                var added = RoundTrip().Items.Where(i => !before.Contains(i.Number)).ToArray();
                Check(added.Length == batch.Length && added.Select(i => i.Key).ToHashSet().SetEquals(batch) &&
                    added.All(i => i.Source == ItemSource.Inventory && i.Bag == bag && i.Quantity == 1) &&
                    added.Select(i => i.Number).Distinct().Count() == added.Length, $"rewards in bag {bag}");
            }
        }

        session.Open(path);
        const uint cargo = 1007081;
        if (dlc)
        {
            Check(access[cargo] == "experimental" && ItemRules.Stack(cargo) == 10, "DLC cargo layout");
            var before = Doc().BlobSha256;
            Change("add", new { key = cargo, bag = 8, value = 1, experimental = true });
            Check(RoundTrip().Items.Any(i => i.Key == cargo && i.Bag == 8), "DLC cargo");
            Change("undo");
            Check(Doc().BlobSha256 == before, "DLC cargo undo");
        }
        else
        {
            Check(!access.Keys.Concat(archived.Keys).Any(DlcContent.Shared.Items.Contains), "DLC item leaked");
            foreach (var key in Ship) Reject(new { key, bag = 2, value = 1 });
            Reject(new { key = cargo, bag = 8, value = 1, experimental = true });
            Reject(new { key = uint.MaxValue, bag = 2, value = 1, experimental = true });
            foreach (var key in archived.Keys.Take(1))
            {
                Reject(new { key, bag = 2, value = 1 });
                Reject(new { key, bag = 8, value = 1, experimental = true });
            }
            foreach (var kind in new[] { "money", "charges", "bag1", "bag3", "bag5", "bag9", "bag13", "bag14" })
            {
                var key = access.First(p => p.Value == kind).Key;
                Reject(new { key, bag = 2, value = 1 });
                Reject(new { key, bag = 8, value = 1, experimental = true });
            }
            const uint sword = 200997, sample = 1006028;
            Check(access[sword] == "experimental" && gear.Contains(sword) && access[111996] == "experimental" &&
                access[sample] == "experimental" && ItemRules.Stack(sample) == 100, "test equipment and QA records");
            Reject(new { key = sword, bag = 2, value = 1 });
            Reject(new { key = sword, bag = 5, value = 1, experimental = true });
            Reject(new { key = 13604, bag = 2, value = 1, experimental = true });
            Reject(new { key = 13604, bag = 18, value = 1 });
            var before = Doc().BlobSha256;
            var used = Doc().BagSpace(8).Used;
            var numbers = Doc().Items.Select(i => i.Number).ToHashSet();
            Change("add", new { key = sample, bag = 8, value = 200, experimental = true });
            Check(Doc().BagSpace(8).Used == used + 2, "experimental stack accounting");
            Change("add", new { key = sword, bag = 2, value = 1, experimental = true, attributes = new { enchant = 2 } });
            var added = RoundTrip().Items.Single(i => i.Key == sword && !numbers.Contains(i.Number));
            Check(added.EnchantLevel == 2 && added.Bag == 2, "experimental attributes");
            var both = Doc().BlobSha256;
            Change("historyToggle", new { index = 0, enabled = false });
            Check(Doc().BagSpace(8).Used == used && Doc().Items.Any(i => i.Number == added.Number &&
                i.Key == sword && i.EnchantLevel == 2), "selective replay shifted the sword identity");
            Change("historyToggle", new { index = 0, enabled = true });
            Check(Doc().BlobSha256 == both, "experimental replay");
            Change("undo");
            Change("undo");
            Check(Doc().BlobSha256 == before, "experimental undo");

            var entry = Doc().ReadCollection().First(c => !c.Entry.Quest && c.Status == CollectionStatus.Missing);
            var collectible = entry.Entry.Key;
            Check(access[collectible] == "collection", "collection listing");
            Reject(new { key = collectible, bag = 2, value = 1 });
            Reject(new { key = collectible, bag = 8, value = 1, experimental = true });
            Reject(new { key = collectible, bag = 18, value = 2 });
            Reject(new { key = collectible, bag = 18, value = 1, experimental = true });
            Reject(new { key = collectible, bag = 18, value = 1, attributes = new { locked = true } });
            var request = new { key = collectible, bag = 18, value = 1 };
            if (DlcProgress.CollectionBlock(Doc()) == null)
            {
                Change("add", request);
                Check(RoundTrip().Items.Count(i => i.Bag == 18 && i.Key == collectible) == 1, "collection route");
                Reject(request);
                Change("undo");
                Check(Doc().BlobSha256 == before, "collectible undo");
            }
            else Reject(request);
        }
        Console.WriteLine($"PASS {(dlc ? "DLC" : "base")} inventory: {access.Count} installed, {archived.Count} archived, {additions.Length} new rewards in both bags, layout and mode checks");
    }
}
