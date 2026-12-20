using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using Pywel;

internal static class VehicleCargoTests
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("Vehicle cargo: " + reason);
    }

    public static void Run(string path, string home, string backupHome)
    {
        GameGuard.Running(path);
        var original = File.ReadAllBytes(path);
        var session = new Session(home, backupHome: backupHome);
        session.Open(path);
        SaveDocument Doc() => session.Active!.Main;
        JsonElement Read() => JsonSerializer.SerializeToElement(session.Read("vehicleCargo", JsonSerializer.SerializeToElement(new { })));
        void Change(object data, string op = "editCargo")
        {
            var args = JsonSerializer.SerializeToNode(data)!.AsObject();
            args["revision"] = session.Revision;
            session.Change(op, JsonSerializer.SerializeToElement(args));
        }
        void Reject(object data, string op = "editCargo")
        {
            var before = (session.Revision, Doc().BlobSha256);
            try { Change(data, op); }
            catch (Exception e) when (e is InvalidOperationException or InvalidDataException)
            {
                Check(before == (session.Revision, Doc().BlobSha256), "rejection changed the save");
                return;
            }
            throw new InvalidOperationException("Unexpectedly accepted " + data);
        }
        SaveDocument Copy()
        {
            var bytes = SaveContainer.Encode(original, Doc().blob);
            var copy = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
            Check(copy.BlobSha256 == Doc().BlobSha256, "container round trip");
            return copy;
        }

        bool dlc = !DlcContent.Hidden;
        uint key = dlc ? 1004538u : 1000288u;
        int capacity = dlc ? 14 : 9;
        const uint packed = 1001725, fish = 1001241;
        Change(new { action = "add", key }, "rosterAnimal");
        var vehicle = Doc().ReadCompanions().Last();
        var number = vehicle.Number.ToString();
        JsonElement Hold() => Read().GetProperty("vehicles").EnumerateArray().Single(c => c.Str("number") == number);
        JsonElement Item(uint type) => Hold().GetProperty("items").EnumerateArray().Single(i => i.Key() == type);
        object Remove() => new { action = "remove", key, number };
        void Delete(uint type)
        {
            var row = Item(type);
            Change(new { action = "delete", key, number, item = type, source = row.Str("number"), slot = row.Int("slot") });
        }
        var empty = Doc().BlobSha256;
        Check(Hold().Int("capacity") == capacity && Hold().Int("used") == 0 && Hold().Str("blocked") == "", "empty hold");
        var choices = Read().GetProperty("choices").EnumerateArray().Select(c => c.GetUInt32()).ToArray();
        Check(choices.Contains(packed) && choices.Contains(fish) && choices.Contains(1005419u) == dlc, "mode and type filters");
        ushort bag = Doc().HasPersonalStorage && Doc().BagSpace(8).Used < Doc().BagSpace(8).Total ? (ushort)8 : (ushort)2;
        uint item = choices.First(k => ItemRules.Stack(k) == 50 &&
            !Doc().Items.Any(i => i.Source == ItemSource.Inventory && i.Bag == bag && i.Key == k));
        Reject(new { action = "add", key, number, item = 4, value = 1 });
        Reject(new { action = "add", key, number, item, value = 51 });
        Reject(new { action = "add", key, number, item, value = 0 });
        Change(new { action = "add", key, number, item, value = 42 });
        var row = Item(item);
        var source = row.Str("number");
        Check(row.Int("max") == capacity * 50 && row.Int("slot") == 0, "stack limit");
        Reject(Remove(), "rosterAnimal");
        Reject(new { action = "delete", key, number, item, source, slot = 1 });
        Change(new { action = "quantity", key, number, item, source, value = capacity * 50 - 3 });
        Check(Hold().GetProperty("limits").GetProperty(item.ToString()).GetInt32() == 3 &&
            Hold().GetProperty("limits").GetProperty(fish.ToString()).GetInt32() == 0, "partial stack in a full hold");
        Change(new { }, "undo");
        Change(new { action = "quantity", key, number, item, source, value = capacity * 50 });
        Check(Hold().Int("used") == capacity, "multi-slot quantity");
        Reject(new { action = "quantity", key, number, item, source, value = capacity * 50 + 1 });
        Reject(new { action = "add", key, number, item = fish, value = 1 });
        Change(new { }, "undo");
        Check(Item(item).Str("value") == "42", "quantity undo");

        if (Doc().BagSpace(bag).Used < Doc().BagSpace(bag).Total)
        {
            var loaded = Doc().BlobSha256;
            Reject(new { action = "unload", key, number, item, source, bag = 9 });
            Change(new { action = "unload", key, number, item, source, bag });
            Check(Hold().Int("used") == 0 && Copy().Items.Single(i => i.Number.ToString() == source).Bag == bag, "unload identity");
            var unloaded = Doc().BlobSha256;
            Change(new { }, "undo");
            Check(Doc().BlobSha256 == loaded, "undo must restore both containers");
            Change(new { }, "redo");
            Check(Doc().BlobSha256 == unloaded, "redo unload");
            Reject(new { action = "load", key, number, item, source, bag, value = 43 });
            Change(new { action = "load", key, number, item, source, bag, value = 20 });
            var split = Item(item).Str("number");
            Check(split != source && Item(item).Str("value") == "20" &&
                Doc().Items.Single(i => i.Number.ToString() == source).Quantity == 22, "split conservation");
            Change(new { action = "load", key, number, item, source, bag });
            Check(Item(item).Str("number") == split && Item(item).Str("value") == "42" &&
                !Doc().Items.Any(i => i.Number.ToString() == source), "whole transfer and merge");
        }
        Delete(item);

        Change(new { action = "add", key, number, item = packed, value = 5 });
        var packNo = Item(packed).Str("number");
        Reject(new { action = "unload", key, number, item = packed, source = packNo, bag = 2 });
        if (Item(packed).GetProperty("targets").GetArrayLength() == 1 &&
            !Doc().Items.Any(i => i.Bag == 9 && i.Key == packed) && Doc().Items.Where(i => i.Bag == 9).Sum(SaveDocument.RowSlots) < 240)
        {
            Change(new { action = "unload", key, number, item = packed, source = packNo, bag = 9 });
            Check(Read().GetProperty("sources").EnumerateArray().Any(i => i.Str("number") == packNo && i.Int("bag") == 9), "trade storage");
            Change(new { action = "load", key, number, item = packed, source = packNo, bag = 9 });
            Check(Item(packed).Str("number") == packNo, "trade storage return");
        }
        Delete(packed);

        Change(new { action = "add", key, number, item = fish, value = 7 });
        if (dlc && Doc().BagSpace(bag).Used < Doc().BagSpace(bag).Total && !Doc().Items.Any(i => i.Bag == bag && i.Key == fish))
        {
            // A ship's crew can leave unnumbered catches. Simulate one on a detached copy.
            var raw = Doc().blob.ToArray();
            var serial = SaveRecords.Read(raw, Doc().Layout, "MercenaryClanSaveData").Fields.Named("_mercenaryDataList")
                .Elements("MercenarySaveData").Single(r => r.ChildFields.Named("_mercenaryNo").Scalar(raw, "MercenaryNo", 8) == vehicle.Number)
                .ChildFields.Named("_inventoryItemList").Elements("ItemSaveData").Single().ChildFields.Named("_itemNo");
            BitConverter.GetBytes(ulong.MaxValue).CopyTo(raw, serial.StartOffset);
            var detached = new SaveDocument(path, original, raw);
            VehicleCargo.Edit(detached, JsonSerializer.SerializeToElement(new { action = "unload", key, number,
                item = fish, source = ulong.MaxValue.ToString(), slot = 0, bag }), home);
            Check(detached.Items.Single(i => i.Bag == bag && i.Key == fish) is { Number: > 0 and < ulong.MaxValue, Quantity: 7 }, "crew catch identity");
        }
        Delete(fish);
        Check(Hold().Int("used") == 0 && Copy().BlobSha256 == empty, "empty hold round trip");
        Change(Remove(), "rosterAnimal");
        Check(!Doc().ReadCompanions().Contains(vehicle), "empty vehicle removal");
        Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "original save changed");
        Console.WriteLine($"PASS {vehicle.Group} cargo limits, load, unload, split, merge, removal and undo");
    }
}
