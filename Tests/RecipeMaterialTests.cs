using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class RecipeMaterialTests
{
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Recipe materials: " + detail);
    }

    // Every test starts with two timber in inventory and iron only in storage,
    // even if the original test slot has all ingredients or only one free slot.
    static string Fixture(string chosen, string root)
    {
        var source = Path.Combine(chosen, "save.save");
        var path = Path.Combine(root, "save.save");
        GameGuard.Running(source);
        GameGuard.Running(path);
        var file = File.ReadAllBytes(source);
        var doc = SaveDocument.Open(source);
        var bags = SaveRecords.Read(doc.blob, doc.Layout, "InventorySaveData").Fields.Named("_inventorylist")
            .Elements("InventoryElementSaveData").Where(b =>
                b.ChildFields.Named("_inventoryKey").Scalar(doc.blob, "InventoryKey", 2) is 2 or 8);
        var lists = bags.Select(b => b.ChildFields.Named("_itemList")).Where(l => l.Present);
        var empty = RecordLists.RewriteRegions(doc.blob, n => new byte[n], lists.Select(l =>
            (l.StartOffset, l.EndOffset, (Func<int, byte[]>)(_ => RecordLists.ListHeader(0)))));
        var seed = new SaveDocument(source, file, empty);
        seed.AddItems([710001], 2);
        seed.AddItems([720001], 18, bag: SaveDocument.StorageBag);
        File.WriteAllBytes(path, SaveContainer.Encode(file, seed.blob));
        File.Copy(Path.Combine(chosen, "lobby.save"), Path.Combine(root, "lobby.save"));
        return path;
    }

    public static void Run(string chosen, string home, string dlcHome)
    {
        bool hidden = DlcContent.Hidden;
        try
        {
            DlcContent.Hidden = true;
            var root = Path.Combine(GameGuard.TestDirectory, "recipe-materials-" + Guid.NewGuid().ToString("N"));
            GameGuard.Running(root);
            Directory.CreateDirectory(root);
            var path = Fixture(chosen, root);
            var original = File.ReadAllBytes(path);
            var session = new Session(home, backupHome: root);
            session.Open(path);
            SaveDocument Doc() => session.Active!.Main;
            int History() => JsonSerializer.SerializeToElement(session.Summary()).GetProperty("history").GetArrayLength();
            InventoryItem[] Rows(uint key, ushort bag = 2) => Doc().Items.Where(i =>
                i.Source == ItemSource.Inventory && i.Bag == bag && i.Key == key).ToArray();
            void Change(string op, object? args = null)
            {
                var input = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
                input["revision"] = session.Revision;
                session.Change(op, JsonSerializer.SerializeToElement(input));
            }
            object Recipe(uint key, uint recipeId, object copies, params uint[] choices) =>
                new { kind = "materials", key, recipeId, copies, choices };
            void Reject(object args)
            {
                var before = (session.Revision, Doc().BlobSha256, Doc().Position, History(), Doc().GeneratedNumber());
                try { Change("editProgress", args); }
                catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
                {
                    Check(before == (session.Revision, Doc().BlobSha256, Doc().Position, History(), Doc().GeneratedNumber()),
                        "rejected edit changed inventory, serials or history");
                    return;
                }
                throw new InvalidOperationException("Accepted invalid recipe " + JsonSerializer.Serialize(args));
            }

            var dlcRecipe = Recipe(1007011, 1019425, 2, 1005448, 721503);
            Reject(dlcRecipe);
            Reject(Recipe(uint.MaxValue, 1, 1, 710001, 720001));
            Reject(Recipe(10001, 4, 1, 710001, 720001)); // Recipe belongs to a different manual.
            Reject(Recipe(10001, 1, 1, 710001));
            Reject(Recipe(10001, 1, 1, 710001, 720001, 720001));
            Reject(Recipe(10001, 1, 1, 720001, 710001));
            Reject(Recipe(15008, 395, 2, 752001, 710001)); // Timber is not a fish.
            foreach (object copies in new object[] { 0, 101, -1, 1.5, "2" }) Reject(Recipe(10001, 1, copies, 710001, 720001));
            Reject(Recipe(1000092, 1000250, 1, 1002063, 1000543)); // Experimental material.
            Reject(Recipe(1005896, 1010157, 100, 710001, 720001)); // 250 occupied slots exceed even the maximum.

            var before = Doc().BlobSha256;
            var number = Rows(710001).Single().Number;
            ulong next = Doc().GeneratedNumber()!.Value + 1;
            var arrow = new { kind = "materials", key = 10001, recipeId = 1, choices = new[] { 710001, 720001 },
                copies = 21, quantity = 999, bag = 8 }; // Only the generated recipe determines amounts and destination.
            Change("editProgress", arrow);
            var after = Doc().BlobSha256;
            Check(Rows(710001).Single() is { Quantity: 105 } wood && wood.Number == number &&
                Rows(720001).Single() is { Quantity: 21 } iron && iron.Number == next && Rows(720001, 8).Single().Quantity == 18 &&
                Rows(50001).Length == 0 && Doc().BagSpace().Used == 3 && Doc().Position == 1 && History() == 1,
                "mixed patch and insertion, existing serial, displayed stack slots or unrelated storage");
            var packed = SaveContainer.Encode(original, Doc().blob);
            Check(new SaveDocument(path, packed, SaveContainer.Decode(packed).Blob).BlobSha256 == after, "compressed readback");
            Change("editProgress", arrow);
            Check(Doc().BlobSha256 == after && Doc().Position == 1 && History() == 1, "already sufficient materials");
            Change("undo");
            Check(Doc().BlobSha256 == before && !Doc().IsDirty, "one undo must restore the full inventory");
            Change("redo");
            Check(Doc().BlobSha256 == after, "redo");
            Change("historyToggle", new { index = 0, enabled = false });
            Check(Doc().BlobSha256 == before, "disabled recipe");
            Change("historyToggle", new { index = 0, enabled = true });
            Check(Doc().BlobSha256 == after, "replayed quantities, serials and timestamps");
            Change("editProgress", Recipe(10001, 1, 100, 710001, 720001));
            Check(Rows(710001).Single().Quantity == 500 && Rows(720001).Single().Quantity == 100 &&
                Doc().GeneratedNumber() == next, "patch-only refill at the copy limit");
            Change("undo");
            Check(Doc().BlobSha256 == after, "patch-only undo");
            Change("editProgress", Recipe(15008, 395, 2, 752001, 29801));
            Check(Rows(752001).Single().Quantity == 6 && Rows(29801).Single().Quantity == 2 &&
                Rows(1001241).Length == 0, "non-default group choice");
            Change("editProgress", Recipe(1005407, 1000036, 2, 1000081, 10026));
            Change("editProgress", Recipe(1005407, 1000036, 3, 1000081, 10026));
            var lanterns = Rows(10026);
            Check(Rows(1000081).Single().Quantity == 45 && lanterns.Length == 3 && lanterns.All(i => i.Quantity == 1) &&
                lanterns.DistinctBy(i => i.Number).Count() == 3, "unstackable items have separate rows and only missing copies are added");

            if (LocalAssets.Installed(home)?.HasDlc == true)
            {
                DlcContent.Hidden = false;
                session = new Session(dlcHome, backupHome: root);
                session.Open(path);
                Change("editProgress", dlcRecipe);
                Check(Rows(1005448).Single().Quantity == 20 && Rows(721503).Single().Quantity == 10, "DLC materials");
                Change("undo");
                Check(Doc().BlobSha256 == before, "DLC undo");
                DlcContent.Hidden = true;
            }

            // Additional combinations absent in the shipped recipes. A valid
            // first line must never be written when the second is disallowed.
            var catalog = Directory.CreateDirectory(Path.Combine(root, "catalog")).FullName;
            foreach (string name in new[] { "items.json", "item-layouts.json" })
                File.Copy(Path.Combine(home, "catalog", name), Path.Combine(catalog, name));
            var options = new ulong[] { 3, 0, ulong.MaxValue, SaveDocument.MaxQuantity - 1 }.Select((quantity, index) =>
                new { recipeId = index + 1, inputs = new[] {
                    new { quantity = 2UL, choices = new uint[] { 710001 } },
                    new { quantity, choices = new uint[] { 710001, 1001422, 1000309, 1000074, 53016 } } } });
            File.WriteAllBytes(Path.Combine(catalog, "craft-manuals.json"),
                JsonSerializer.SerializeToUtf8Bytes(new Dictionary<uint, object> { [10001] = new { options } }));
            session = new Session(root);
            session.Open(path);
            foreach (uint key in new uint[] { 1001422, 1000309, 1000074, 53016 })
                Reject(new { kind = "materials", key = 10001, recipeId = 1, copies = 2, choices = new uint[] { 710001, key },
                    riskAccepted = true, experimental = true });
            foreach (uint id in new uint[] { 2, 3, 4 }) Reject(Recipe(10001, id, 1, 710001, 710001));
            Change("editProgress", Recipe(10001, 1, 2, 710001, 710001));
            Check(Rows(710001).Single().Quantity == 10 && History() == 1, "sum duplicate inputs before subtracting inventory");

            // Only one serial remains. The recipe needs two new records and
            // would also increase an existing timber stack.
            var lobbyPath = Path.Combine(root, "lobby.save");
            var lobby = session.Active!.Lobby!;
            var raw = lobby.blob.ToArray();
            var counter = SaveRecords.Read(raw, lobby.Layout, "LobbySaveData").Fields.Named("_generateNo");
            BitConverter.GetBytes(long.MaxValue - 2).CopyTo(raw, counter.StartOffset);
            File.WriteAllBytes(lobbyPath, SaveContainer.Encode(File.ReadAllBytes(lobbyPath), raw));
            session = new Session(home, backupHome: root);
            session.Open(path);
            Reject(Recipe(1005406, 1000035, 1, 1000081, 710001, 10026));
            Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "source file changed");
        }
        finally { DlcContent.Hidden = hidden; }
        Console.WriteLine("PASS recipe validation, material deficits, capacity and serial limits, one-step undo and replay");
    }
}
