using System.Globalization;
using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using Pywel;

internal static class WarehouseTests
{
    sealed record Row(uint key, string number, int index, string quantity, bool canMove, bool canEdit, bool canDelete, int[] targets);
    sealed record Bag(int bag, bool present, decimal used, int total, bool readOnly, bool canCreate,
        uint[] choices, Dictionary<uint, ulong> limits, Row[] rows);

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Warehouses: " + detail);
    }

    public static void Run(string path, string home, string backupHome)
    {
        GameGuard.Running(path);
        var source = File.ReadAllBytes(path);
        var session = new Session(home, backupHome: backupHome);
        session.Open(path);
        SaveDocument Doc() => session.Active!.Main;
        var initial = Doc().BlobSha256;
        Bag[] Read() => JsonSerializer.SerializeToElement(session.Read("warehouses",
            JsonSerializer.SerializeToElement(new { }))).GetProperty("bags").Deserialize<Bag[]>()!;
        Bag Get(int bag) => Read().Single(b => b.bag == bag);
        void Change(object data, string op = "editWarehouse")
        {
            var args = JsonSerializer.SerializeToNode(data)!.AsObject();
            args["revision"] = session.Revision;
            session.Change(op, JsonSerializer.SerializeToElement(args));
        }
        void Undo() => Change(new { }, "undo");
        void Reject(object data)
        {
            var before = (Doc().BlobSha256, session.Revision);
            try { Change(data); }
            catch (Exception e) when (e is InvalidOperationException or InvalidDataException)
            {
                Check(before == (Doc().BlobSha256, session.Revision), "partial edit after refusal");
                return;
            }
            throw new InvalidOperationException("Unexpected warehouse edit " + data);
        }
        SaveDocument RoundTrip()
        {
            var bytes = SaveContainer.Encode(source, Doc().blob);
            var copy = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
            Check(copy.BlobSha256 == Doc().BlobSha256, "compressed readback");
            return copy;
        }
        var bags = Read().ToDictionary(b => b.bag);
        Check(bags[2].present && bags[8].present && bags[10].readOnly && bags[18].readOnly, "base stores");
        Check(bags[8].rows.All(r => Doc().Items[r.index].Number.ToString(CultureInfo.InvariantCulture) == r.number), "row identity");
        Check(bags[15].choices.Contains(9102u) && !bags[16].choices.Contains(9102u), "wardrobe and cooler item filters");
        Check(bags[9].choices.Contains(1001725u) && !bags[9].choices.Contains(9102u), "trade cargo filter");
        Check(bags[2].choices.Contains(1001422u) && bags[8].choices.Contains(1001422u), "edition bonus in ordinary stores");
        Change(new { action = "add", bag = 8, key = 1001422, value = 1 });
        Check(RoundTrip().Items.Count(i=>i.Key==1001422 && i.Bag==8)==bags[8].rows.Count(r=>r.key==1001422)+1,
            "bonus add to Personal Storage");
        Undo();
        Reject(new { action = "create", bag = 8 });
        Reject(new { action = "create", bag = 6 });
        Reject(new { action = "create", bag = 999 });
        Reject(new { action = "add", bag = 10, key = 9102, value = 1 });
        Reject(new { action = "add", bag = 16, key = 9102, value = 1 });
        Reject(new { action = "add", bag = 9, key = 1001725, value = 999999999 });
        if (DlcContent.Hidden)
        {
            Check(!bags.ContainsKey(22), "island in base mode");
            Reject(new { action = "create", bag = 22 });

            // Simulate a save that has never registered personal storage. Work entirely in memory.
            var doc = Doc();
            var list = SaveRecords.Read(doc.blob, doc.Layout, "InventorySaveData").Fields.Named("_inventorylist");
            var storage = list.Elements("InventoryElementSaveData").Single(row =>
                row.ChildFields.Named("_inventoryKey").Scalar(doc.blob, "InventoryKey", 2) == 8);
            var without = RecordLists.RewriteRegions(doc.blob, n => new byte[n], [
                (list.StartOffset + 1, list.StartOffset + 5, _ => BitConverter.GetBytes(list.ListElements.Length - 1)),
                (storage.StartOffset, storage.EndOffset, _ => [])
            ]);
            var blank = new SaveDocument(path, SaveContainer.Encode(source, without), without);
            Check(!blank.HasPersonalStorage, "missing store fixture");
            Warehouses.Edit(blank, JsonSerializer.SerializeToElement(new { action = "create", bag = 8 }), home);
            Warehouses.Edit(blank, JsonSerializer.SerializeToElement(new { action = "add", bag = 8, key = 9102, value = 2 }), home);
            var bytes = SaveContainer.Encode(source, blank.blob);
            var readback = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
            Check(readback.HasPersonalStorage && readback.Items.Count(i => i.Bag == 8 && i.Key == 9102) == 2,
                "new base warehouse with two individual items");
        }
        else
        {
            var count = 0;
            foreach (var id in new[] { 22, 23, 24 })
            {
                if (!bags[id].present)
                {
                    Check(bags[id].canCreate, "missing island is not available");
                    Change(new { action = "create", bag = id });
                    count++;
                    Check(Get(id).rows.Length == 0 && RoundTrip().WarehouseKeys().Count(k => k == id) == 1, "island registration");
                }
                Reject(new { action = "create", bag = id });
            }
            var present = Read().Where(b => b.bag >= 22).ToArray();
            Check(present.Length == 3 && present.All(b => b.present && !b.canCreate), "DLC stores");
            if (present.All(b => b.limits.GetValueOrDefault(9102u) > 0))
            {
                Change(new { action = "add", bag = 22, key = 9102, value = 1 });
                var right = Doc().Items.Last(i => i.Bag == 22 && i.Key == 9102);
                var serial = right.Number.ToString(CultureInfo.InvariantCulture);
                var before = Doc().BlobSha256;
                Change(new { action = "move", bag = 22, key = 9102, number = serial, target = 23 });
                Check(RoundTrip().Items.Single(i => i.Number == right.Number).Bag == 23, "island-to-island transfer");
                Undo();
                Check(before == Doc().BlobSha256, "island transfer undo");
                Undo();
            }
            for (int i = 0; i < count; i++) Undo();
            Check(Doc().BlobSha256 == initial, "undo registrations");
        }

        if (bags[15].limits.GetValueOrDefault(9102u) > 0 && bags[8].limits.GetValueOrDefault(9102u) > 0)
        {
            Change(new { action = "add", bag = 15, key = 9102, value = 1 });
            var armor = Doc().Items.Last(i => i.Bag == 15 && i.Key == 9102);
            var number = armor.Number.ToString(CultureInfo.InvariantCulture);
            var row = Get(15).rows.Single(r => r.number == number);
            Check(row.canMove && !row.canEdit && row.canDelete && row.targets.Contains(8) && !row.targets.Contains(16), "armor targets");
            Reject(new { action = "move", bag = 15, key = 9102, number, target = 16 });
            Reject(new { action = "quantity", bag = 15, key = 9102, number, value = 2 });
            Change(new { action = "move", bag = 15, key = 9102, number, target = 8 });
            Check(RoundTrip().Items.Single(i => i.Number == armor.Number).Bag == 8, "preserve armor serial");
            Reject(new { action = "remove", bag = 15, key = 9102, number });
            Change(new { action = "remove", bag = 8, key = 9102, number });
            Check(!RoundTrip().Items.Any(i => i.Number == armor.Number), "physical removal");
            for (int i = 0; i < 3; i++) Undo();
            Check(Doc().BlobSha256 == initial, "undo armor sequence");
        }
        if (bags[16].limits.GetValueOrDefault(10033u) >= 5 && bags[11].limits.GetValueOrDefault(10033u) >= 15 &&
            !bags[16].rows.Concat(bags[11].rows).Any(r => r.key == 10033))
        {
            Change(new { action = "add", bag = 16, key = 10033, value = 3 });
            var food = Get(16).rows.Single(r => r.key == 10033);
            Check(food.canEdit && food.quantity == "3", "food stack");
            Change(new { action = "quantity", bag = 16, key = 10033, food.number, value = 5 });
            Change(new { action = "add", bag = 11, key = 10033, value = 10 });
            Change(new { action = "move", bag = 16, key = 10033, food.number, target = 11 });
            Check(RoundTrip().Items.Single(i => i.Bag is 11 or 16 && i.Key == 10033) is { Bag: 11, Quantity: 15 }, "merge stacks");
            for (int i = 0; i < 4; i++) Undo();
            Check(Doc().BlobSha256 == initial, "undo merged stacks");
        }
        if (bags[9].limits.GetValueOrDefault(1001725u) > 0 && bags[19].limits.GetValueOrDefault(30010u) > 0)
        {
            session.Open(path);
            Change(new { action = "add", bag = 9, key = 1001725, value = 1 });
            Change(new { action = "add", bag = 19, key = 30010, value = 1 });
            var both = Doc().BlobSha256;
            Change(new { index = 0, enabled = false }, "historyToggle");
            Check(Doc().BlobSha256 != both, "disable earlier edit");
            Change(new { index = 0, enabled = true }, "historyToggle");
            Check(RoundTrip().BlobSha256 == both, "replay both stores");
        }
        Check(File.ReadAllBytes(path).SequenceEqual(source), "test source unchanged");
        Console.WriteLine($"PASS warehouses {(DlcContent.Hidden ? "base" : "DLC")} ({bags.Count} inventories)");
    }
}
