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
        void Reject(object args, string op = "add")
        {
            var before = (session.Revision, Doc().BlobSha256);
            try { Change(op, args); }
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

        using var layouts = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "catalog", "item-layouts.json")));
        var questKeys = cfg.GetProperty("questItems").Deserialize<HashSet<uint>>()!;
        var storyKeys = cfg.GetProperty("storyItems").Deserialize<HashSet<uint>>()!;
        Check(questKeys.IsSubsetOf(storyKeys) && storyKeys.IsSubsetOf(installed), "story membership");
        Check(questKeys.SetEquals(layouts.RootElement.EnumerateObject().Where(p => p.Value.GetProperty("bag").GetUInt16() == 5)
            .Select(p => uint.Parse(p.Name)).Where(installed.Contains)), "native quest bag membership");
        Check(JsonSerializer.SerializeToElement(session.Summary()).GetProperty("hasQuestBag").GetBoolean() == Doc().HasQuestBag,
            "quest bag availability");
        static ulong Held(SaveDocument doc, uint key, ushort bag) => doc.Items
            .Where(i => i.Source == ItemSource.Inventory && i.Key == key && i.Bag == bag).Aggregate(0UL, (n, i) => n + i.Quantity);
        static HashSet<uint> Moved(SaveDocument doc) => SaveRecords.Read(doc.blob, doc.Layout, "InventorySaveData")
            .Fields.Named("_inventoryChangedItemDataList").ListElements
            .Select(r => checked((uint)r.ChildFields.Named("_itemKey").Scalar(doc.blob, "ItemKey", 4))).ToHashSet();
        var moved = Moved(Doc());
        var quest = access.First(p => p.Value == "bag5" && ItemRules.Stack(p.Key) == 1 && !moved.Contains(p.Key) &&
            !Doc().Items.Any(i => i.Key == p.Key)).Key;
        var document = Doc().ReadCollection().First(c => c.Entry.Quest && c.Status == CollectionStatus.Missing &&
            questKeys.Contains(c.Entry.Key) && !moved.Contains(c.Entry.Key)).Entry.Key;
        var charged = access.First(p => p.Value == "charges" && ItemRules.Stack(p.Key) == 1 &&
            layouts.RootElement.GetProperty(p.Key.ToString()).GetProperty("charges").GetUInt32() > 1).Key;
        var active = dlc ? access.First(p => p.Value == "bag5" && DlcContent.Shared.Items.Contains(p.Key)).Key : quest;
        foreach (var key in new uint[] { 1006026, 1000309, 1002519, 1004827 })
        {
            bool experimental = access[key] == "experimental";
            Check(storyKeys.Contains(key) && !questKeys.Contains(key) && (experimental || access[key] == "normal"),
                "story item outside the quest bag");
            Reject(new { key, bag = 2, value = 1, experimental });
            Reject(new { key, bag = 2, value = 1, experimental, riskAccepted = "true" });
            Reject(new { key, bag = 5, value = 1, experimental, riskAccepted = true });
            Change("add", new { key, bag = 8, value = 1, experimental, riskAccepted = true });
            Change("undo");
        }
        Reject(new { key = active, bag = 2, value = 1, riskAccepted = "true" });
        Reject(new { key = active, bag = 8, value = 1, riskAccepted = false });
        Reject(new { key = active, bag = 2, value = 1, riskAccepted = true, experimental = true });
        Reject(new { key = active, bag = 8, value = 1, riskAccepted = true, attributes = new { locked = true } });
        Reject(new { key = uint.MaxValue, bag = 8, value = 1, riskAccepted = true });
        Reject(new { key = charged, bag = 5, value = 1, riskAccepted = true });
        Reject(new { key = 410011, bag = 5, value = 1, riskAccepted = true });
        Reject(new { key = 200997, bag = 8, value = 1, riskAccepted = true });
        Reject(new { key = quest, bag = 2, value = 0, riskAccepted = true });
        Reject(new { key = quest, bag = 2, value = 241, riskAccepted = true });
        Reject(new { key = quest, bag = 8, value = 1001, riskAccepted = true });
        Reject(new { key = quest, bag = 5, value = 301, riskAccepted = true });
        Reject(new { key = 11, bag = 8, value = 1000000000, riskAccepted = true });
        Reject(new { key = document, bag = 5, value = 2, riskAccepted = true });
        Reject(new { key = document, bag = 5, value = 1 });
        Reject(new { key = archived.Keys.First(), bag = 5, value = 1, riskAccepted = true });
        if (!dlc) Reject(new { key = 1007081, bag = 8, value = 1, riskAccepted = true });
        foreach (uint key in moved.Where(questKeys.Contains).Take(2))
            Reject(new { key, bag = 5, value = 1, riskAccepted = true });

        var accepted = new[] { "money", "bag1", "bag3", "bag9", "bag13", "bag14" }
            .Select(kind => access.First(p => p.Value == kind).Key).Append(charged).Append(active).Append(document);
        // Archived records include both formerly addable and formerly restricted items.
        var legacy = archived.Keys.GroupBy(ItemRules.CanAdd).ToArray();
        Check(legacy.Length == 2, "both types of archived records");
        foreach (var group in legacy) Reject(new { key = group.First(), bag = 8, value = 1 });
        foreach (ushort bag in new ushort[] { 2, 8 })
        {
            session.Open(path);
            int spare = (int)(Doc().BagSpace(bag).Total - Doc().BagSpace(bag).Used);
            var keys = accepted.Concat(!dlc && bag == 8 ? archived.Keys : legacy.Select(g => g.First()));
            foreach (var batch in keys.Chunk(spare))
            {
                session.Open(path);
                var before = batch.ToDictionary(k => k, k => Held(Doc(), k, bag));
                var numbers = Doc().Items.Select(i => i.Number).ToHashSet();
                foreach (uint key in batch) Change("add", new { key, bag, value = 1, riskAccepted = true });
                var after = RoundTrip();
                if (batch.Contains(document))
                    Reject(new { index = Array.FindIndex(Doc().Items.ToArray(), i => i.Key == document), value = 2 }, "quantity");
                var added = after.Items.Where(i => !numbers.Contains(i.Number)).ToArray();
                Check(batch.All(k => Held(after, k, bag) == before[k] + 1) && added.All(i => i.Source == ItemSource.Inventory &&
                    i.Bag == bag && i.Number is > 0 and < long.MaxValue) && added.DistinctBy(i => i.Number).Count() == added.Length,
                    $"confirmed additions, bag {bag}");
                if (!batch.Contains(charged)) continue;
                var newCharge = added.Single(i => i.Key == charged);
                var row = SaveRecords.Read(after.blob, after.Layout, "InventorySaveData").Fields.Named("_inventorylist").ListElements
                    .SelectMany(b => b.ChildFields.Named("_itemList").ListElements).Single(r => r.StartOffset == newCharge.RecordOffset);
                Check(row.ChildFields.Named("_maxChargeUseableCount").Scalar(after.blob, "uint32", 4) ==
                    layouts.RootElement.GetProperty(charged.ToString()).GetProperty("charges").GetUInt32() &&
                    row.ChildFields.Named("_chargedUseableCount").Scalar(after.blob, "TickCount64", 8) == 0, "charge limit and initial timer");
            }
        }

        session.Open(path);
        var baseline = Doc().BlobSha256;
        var progress = JsonSerializer.Serialize(Doc().ReadQuestJournal());
        var knowledge = Doc().ReadKnowledge();
        var free = Doc().BagSpace(5);
        Check(free.Total == 300, "quest bag limit");
        if (Doc().HasQuestBag && free.Total - free.Used >= 2)
        {
            Change("add", new { key = quest, bag = 5, value = 1, riskAccepted = true });
            Change("add", new { key = document, bag = 5, value = 1, riskAccepted = true });
            var after = RoundTrip();
            Check(Held(after, quest, 5) == 1 && Held(after, document, 5) == 1 && after.BagSpace(5).Used == free.Used + 2 &&
                Moved(after).SetEquals(moved) && JsonSerializer.Serialize(after.ReadQuestJournal()) == progress &&
                after.ReadKnowledge().OrderBy(p => p.Key).SequenceEqual(knowledge.OrderBy(p => p.Key)), "quest bag without progression");
            Reject(new { key = document, bag = 8, value = 1, riskAccepted = true });
            Reject(new { key = document, bag = 5, value = 1, riskAccepted = true });
            var serial = after.Items.Single(i => i.Key == document).Number;
            Change("historyToggle", new { index = 0, enabled = false });
            Check(Held(Doc(), quest, 5) == 0 && Doc().Items.Single(i => i.Key == document).Number == serial, "confirmed add replay serial");
            Change("historyToggle", new { index = 0, enabled = true });
            Check(Doc().BlobSha256 == after.BlobSha256, "confirmed add replay");
            Change("undo");
            Change("undo");
            Check(Doc().BlobSha256 == baseline, "confirmed add undo");
            uint stackable = access.First(p => p.Value == "bag5" && ItemRules.Stack(p.Key) > 1 &&
                !moved.Contains(p.Key) && !Doc().Items.Any(i => i.Key == p.Key)).Key;
            Change("add", new { key = stackable, bag = 5, value = 1, riskAccepted = true });
            Reject(new { index = Array.FindIndex(Doc().Items.ToArray(), i => i.Key == stackable), value = 999999999 }, "quantity");
            Change("undo");
        }
        Console.WriteLine($"PASS confirmed restricted, archived and quest additions, charges, progress and history (DLC {dlc})");

        // Both names must point to usable item records, even if the current inventory is empty.
        foreach (uint key in new uint[] { 410011, 410012 })
        {
            Check(access[key] == "normal", $"Muskan clone #{key} hidden from catalog");
            foreach (ushort bag in new ushort[] { 2, 8 })
            {
                session.Open(path);
                long Count(SaveDocument doc) => doc.Items.Where(i => i.Key == key && i.Bag == bag &&
                    i.Source == ItemSource.Inventory).Sum(i => (long)i.Quantity);
                long before = Count(Doc());
                Change("add", new { key, bag, value = 1 });
                Check(Count(RoundTrip()) == before + 1, $"Muskan clone #{key} in bag {bag}");
            }
        }
        Console.WriteLine($"PASS Muskan clones in inventory and personal storage (DLC {dlc})");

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
                foreach (var key in batch) Change("add", new { key, bag, value = 1, riskAccepted = storyKeys.Contains(key) });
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
            Reject(new { key = collectible, bag = 18, value = 1 });
            Reject(new { key = collectible, bag = 18, value = 2, riskAccepted = true });
            Reject(new { key = collectible, bag = 18, value = 1, experimental = true, riskAccepted = true });
            Reject(new { key = collectible, bag = 18, value = 1, attributes = new { locked = true }, riskAccepted = true });
            var request = new { key = collectible, bag = 18, value = 1, riskAccepted = true };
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
