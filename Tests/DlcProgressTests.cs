using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class DlcProgressTests
{
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("DLC progress: " + detail);
    }

    // Old base-game saves include the affinity schema but have no bonds. In
    // a second in-memory fixture only, give one NPC three distinct gauges.
    static void SyntheticBonds(SaveDocument d)
    {
        if (!d.Layout.Blocks.Any(b => b.Name == "FriendlySaveData") ||
            !d.Layout.Blocks.Any(b => b.Name == "FieldNPCSaveData")) return;
        var rows = SaveRecords.Read(d.blob, d.Layout, "FriendlySaveData").Fields
            .FirstOrDefault(f => f.Name == "_playAbleAffinityDataList")?.Elements("AffinityElementSaveData");
        if (rows is not { Length: 3 } || rows.Any(r => r.ChildFields.Named("_affinityDataList").Present)) return;
        var npc = d.ReadFriendship().FirstOrDefault(n => n.Editable && n.Fields.Length > 0);
        if (npc is null) return;
        var copies = SaveRecords.ReadObjects(d.blob, d.Layout, "FieldNPCSaveData")
            .Where(o => o.Fields.Named("_characterKey").Scalar(d.blob, "CharacterKey", 4) == npc.Key)
            .Select(o => o.Fields.Named("_affinityList").Elements("ExperienceLevelSaveData")).ToArray();
        if (copies.Length == 0 || copies.Any(c => c.Length != 3)) return;
        var regions = new List<(int, int, Func<int, byte[]>)>();
        void Replace(SaveField field, RecordLists.Nested value) =>
            regions.Add((field.StartOffset, field.EndOffset, offset => RecordLists.ObjectBytes(d.Layout, value, offset)));
        for (int i = 0; i < 3; i++)
        {
            var level = new RecordLists.Nested("ExperienceLevelSaveData", new Dictionary<string, object>
                { ["_level"] = BitConverter.GetBytes(0u), ["_exp"] = BitConverter.GetBytes(20ul + (ulong)i) });
            var entry = new RecordLists.Nested("FriendlyElementSaveData", new Dictionary<string, object>
                { ["_characterKey"] = BitConverter.GetBytes(npc.Key), ["_levelData"] = level });
            Replace(rows[i], new("AffinityElementSaveData", new Dictionary<string, object> { ["_affinityDataList"] = new[] { entry } }));
            foreach (var copy in copies) Replace(copy[i], level);
        }
        var fixture = RecordLists.RewriteRegions(d.blob, size => new byte[size], regions);
        var file = SaveContainer.Encode(File.ReadAllBytes(d.SourcePath), fixture);
        var doc = new SaveDocument(d.SourcePath, file, SaveContainer.Decode(file).Blob);
        var original = doc.BlobSha256;
        foreach (uint playable in new uint[] { 1, 6, 4 })
        {
            void Set(int value) => DlcProgress.Apply(doc, JsonSerializer.SerializeToElement(new { kind = "friends", key = npc.Key, playable, value }));
            Set(79);
            var after = doc.ReadFriendship().Single(n => n.Key == npc.Key);
            Check(after.Value == npc.Value && after.Affinity.Length == 3 && after.Affinity.Select((bond, i) =>
                !bond.NeedsSync && bond.Value == (bond.Playable == playable ? 79ul : 20ul + (ulong)i)).All(v => v),
                "independent bond and matching field copies");
            bool refused = false;
            try { Set(78); } catch (InvalidDataException) { refused = true; }
            Check(refused, "bond reduction");
            doc.Undo();
            Check(doc.BlobSha256 == original, "bond undo");
        }
        Console.WriteLine("PASS three playable-character bonds (synthetic values)");
    }

    // Tests/Program.cs supplies an opened private copy. Only mutate it in memory.
    public static void Run(Session session)
    {
        bool hidden = DlcContent.Hidden;
        try
        {
            SaveDocument Main() => session.Active!.Main;
            JsonElement Read(string kind) => JsonSerializer.SerializeToElement(
                session.Read("dlcProgress", JsonSerializer.SerializeToElement(new { kind })));
            JsonElement[] Rows(string kind) => Read(kind).GetProperty("rows").EnumerateArray().ToArray();
            int Actions() => JsonSerializer.SerializeToElement(session.Summary()).GetProperty("history").GetArrayLength();
            void Change(string command, object? arg = null)
            {
                var data = JsonSerializer.SerializeToNode(arg ?? new { })!.AsObject();
                data["revision"] = session.Revision;
                session.Change(command, JsonSerializer.SerializeToElement(data));
            }
            void Reject(object arg)
            {
                var before = (session.Revision, Main().BlobSha256, Actions());
                try { Change("editDlcProgress", arg); }
                catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
                {
                    Check(before == (session.Revision, Main().BlobSha256, Actions()), "rejected request mutated the session");
                    return;
                }
                throw new InvalidOperationException("Invalid DLC progress edit accepted");
            }
            void Edit(object arg)
            {
                int count = Actions();
                Change("editDlcProgress", arg);
                Check(Actions() == count + 1, "expected one action");
            }

            var original = Main().BlobSha256;
            var originalQuest = JsonSerializer.Serialize(Journal.Read(Main()));
            var lobby = session.Active!.Lobby?.BlobSha256;
            int start = Actions();
            DlcContent.Hidden = true;
            foreach (var kind in new[] { "plots", "furniture", "collection", "friends" })
            {
                bool refused = false;
                try { Read(kind); } catch (InvalidOperationException) { refused = true; }
                Check(refused, "base mode exposed " + kind);
                Reject(new { kind, keys = new[] { 1000463 }, key = 704, playable = 0, value = 35, learn = true });
            }

            DlcContent.Hidden = false;
            SyntheticBonds(Main());
            Reject(new { kind = "plots", keys = new[] { 1000257 } }); // story home
            Reject(new { kind = "collection", keys = new[] { CollectionCatalog.Shared.Items.First(c => c.Base).Key }, learn = false });
            Reject(new { kind = "furniture", keys = new[] { FurnitureCatalog.Shared.Furniture.First(f => f.Base).Key } });
            Reject(new { kind = "friends", key = uint.MaxValue, playable = 1, value = 50 });

            var plots = Rows("plots");
            var furniture = Rows("furniture");
            var collection = Rows("collection");
            Check(plots.Length is 0 or 15 && plots.All(p => DlcContent.Shared.Knowledge.Contains(p.Key("knowledge"))), "DLC plots");
            Check(furniture.Length == 409 && furniture.All(p => DlcContent.Shared.Items.Contains(p.Key("item"))), "DLC furniture");
            Check(collection.Length == 264 && collection.All(p => DlcContent.Shared.Items.Contains(p.Key())), "DLC collectibles");

            uint[] pending = plots.Where(p => !p.GetProperty("done").GetBoolean()).Take(2).Select(p => p.Key()).ToArray();
            if (pending.Length > 0)
            {
                Reject(new { kind = "plots", keys = new[] { pending[0], pending[0] } });
                Edit(new { kind = "plots", keys = pending });
                var actual = Main().ReadHousing();
                var known = Main().ReadKnowledge();
                Check(pending.All(k => actual.Single(p => p.Key == k) is { Owned: true, Kind: HouseKind.Small } plot &&
                    known[plot.Info.Knowledge] > 0), "plot and corresponding knowledge");
            }
            var parts = furniture.Where(p => !p.GetProperty("done").GetBoolean()).Select(p => p.Key()).ToArray();
            if (Main().HasFurnitureBook && parts.Length > 0)
            {
                Reject(new { kind = "furniture", keys = new[] { parts[0], uint.MaxValue } });
                Edit(new { kind = "furniture", keys = parts });
                Check(Rows("furniture").All(p => p.GetProperty("done").GetBoolean()), "batch register furniture");
            }

            var missing = collection.Where(p => !p.GetProperty("done").GetBoolean() && !p.GetProperty("elsewhere").GetBoolean() &&
                (!p.GetProperty("quest").GetBoolean() || Main().CanReleaseImportantItems)).Take(3).Select(p => p.Key()).ToArray();
            if (missing.Length > 0 && Read("collection").GetProperty("note").ValueKind == JsonValueKind.Null && lobby != null)
            {
                Reject(new { kind = "collection", keys = missing, learn = "true" });
                var originalNumbers = Main().Items.Select(i => i.Number).ToHashSet();
                Edit(new { kind = "collection", keys = missing, learn = true });
                var after = Main().ReadCollection();
                Check(missing.All(k => after.Single(c => c.Entry.Key == k) is { Status: CollectionStatus.Collected, Learned: true } &&
                    !originalNumbers.Contains(Main().Items.Single(i => i.Bag == 18 && i.Key == k).Number)), "collection IDs and knowledge");
                var editedBox = Main().BlobSha256;
                Change("undo");
                Change("redo");
                Check(Main().BlobSha256 == editedBox, "collection undo / redo");
            }
            foreach (var p in Rows("friends").Where(r => r.GetProperty("editable").GetBoolean()).DistinctBy(r => r.Key("playable")))
            {
                uint key = p.Key(), playable = p.Key("playable"), value = p.Key("value");
                Reject(new { kind = "friends", key, playable, value = 101 });
                if (playable != 0 && value > 0) Reject(new { kind = "friends", key, playable, value = value - 1 });
                if (playable != 0 && value == 100) continue;
                uint next = value == 100 ? 99 : value + 1;
                Edit(new { kind = "friends", key, playable, value = next });
                var row = Rows("friends").Single(r => r.Key() == key && r.Key("playable") == playable);
                Check(row.Key("value") == next && !row.GetProperty("sync").GetBoolean(), "friendship and bond synchronization");
            }

            var edited = Main().BlobSha256;
            int total = Actions() - start;
            Check(session.Active!.Lobby?.BlobSha256 == lobby && JsonSerializer.Serialize(Journal.Read(Main())) == originalQuest, "unchanged lobby and story progress");
            var packed = SaveContainer.Encode(File.ReadAllBytes(Main().SourcePath), Main().blob);
            var reopened = new SaveDocument(Main().SourcePath, packed, SaveContainer.Decode(packed).Blob);
            Check(reopened.BlobSha256 == edited, "compressed round trip");
            if (total > 1)
            {
                Change("historyToggle", new { index = start, enabled = false });
                Check(Main().BlobSha256 != edited, "selective undo");
                Change("historyToggle", new { index = start, enabled = true });
                Check(Main().BlobSha256 == edited, "selective replay");
            }
            for (int i = 0; i < total; i++) Change("undo");
            Check(Main().BlobSha256 == original, "full undo");
            Console.WriteLine($"PASS DLC progress, {total} actions, {plots.Length} plots, {parts.Length} new designs, {collection.Length} collectibles");
        }
        finally { DlcContent.Hidden = hidden; }
    }
}
