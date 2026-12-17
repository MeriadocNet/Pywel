using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class RegionTests
{
    private static readonly HashSet<bool> Seen = [];

    public static void Run(Session session)
    {
        // Exercise a native bounty when available, and a save which needs its first bounty type.
        string path = session.Active!.Main.SourcePath;
        bool hadBounty = session.Active.Main.Layout.Blocks.Any(b => b.Name == SaveDocument.WantedBlock);
        if (!Seen.Add(hadBounty)) return;
        var s = new Session(Path.GetDirectoryName(path)!);
        s.Open(path);
        SaveDocument Main() => s.Active!.Main;
        JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
        JsonElement State() => Json(s.Read("regionStats", Json(new { })));
        JsonElement Find(string list, string key, int value) =>
            State().GetProperty(list).EnumerateArray().Single(x => x.GetProperty(key).GetInt32() == value);
        JsonElement Region(int key) => Find("regions", "key", key);
        JsonElement Wanted(int faction) => Find("wanted", "faction", faction);
        void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidDataException($"Regional edit failed: {label}");
        }
        void Change(object args, string op = "editRegion")
        {
            var request = JsonSerializer.SerializeToNode(args)!.AsObject();
            request["revision"] = s.Revision;
            s.Change(op, Json(request));
        }
        void Reject(Action action)
        {
            string before = Main().BlobSha256;
            int at = Main().Position;
            try { action(); }
            catch (InvalidDataException)
            {
                Check(before == Main().BlobSha256 && Main().Position == at, "rejected edit was not atomic");
                return;
            }
            throw new InvalidOperationException("Expected rejection of an invalid regional edit.");
        }

        string original = Main().BlobSha256;
        Check(State().GetProperty("regions").GetArrayLength() == 6 &&
            State().GetProperty("crimes").GetArrayLength() == 7, "region and crime tables");
        Reject(() => Change(new { kind = "contribution", key = 521, level = 5 }));
        Reject(() => Change(new { kind = "contribution", key = 604, level = 101 }));
        Reject(() => Change(new { kind = "contribution", key = 604, level = 5, highest = 2 }));
        Reject(() => Change(new { kind = "contribution", key = 604, xp = 100 }));
        Reject(() => Change(new { kind = "wanted", faction = 1000048, active = true, crime = 7, price = 5 }));
        Reject(() => Change(new { kind = "wanted", faction = 1000000, active = true, crime = 2, price = 2 }));
        int amount = Region(604).GetProperty("available").GetInt32() == 7 ? 8 : 7;
        var untouched = Region(601);
        Change(new { kind = "contribution", key = 604, level = -1, highest = 8, xp = 99, available = amount });
        Check(Main().Position == 1 && Region(604).GetProperty("level").GetInt32() == -1 &&
            Region(604).GetProperty("highest").GetInt32() == 8 && Region(604).GetProperty("xp").GetInt32() == 99 &&
            Main().Items.Single(i => i.Key == 1001755 && i.Bag == 1).Quantity == (ulong)amount, "signed levels and currency");
        string changed = Main().BlobSha256;
        Change(new { }, "undo");
        Check(Main().BlobSha256 == original, "combined undo");
        Change(new { }, "redo");
        Check(Main().BlobSha256 == changed, "combined redo");
        Change(new { kind = "contribution", key = 604, available = 0, level = 15, xp = 0 });
        Check(Region(604).GetProperty("highest").GetInt32() == 15 && Region(604).GetProperty("xp").GetInt32() == 0 &&
            !Main().Items.Any(i => i.Key == 1001755 && i.Bag == 1) && JsonElement.DeepEquals(Region(601), untouched),
            "zero currency, automatic best level and unaffected region");
        Change(new { kind = "wanted", faction = 1000131, active = true, crime = 0, price = 321 });
        Change(new { kind = "wanted", faction = 1000048, active = true, crime = 6, price = 987 });
        Check(Wanted(1000131).GetProperty("crime").GetInt32() == 0 && Wanted(1000048).GetProperty("price").GetInt32() == 987,
            "zero crime code and simultaneous bounties");
        var test = Main().Layout.Blocks.First(b => b.Name == SaveDocument.WantedBlock);
        var wrong = SaveDocument.ResizeBountyTable(Main().blob, test.Index, null);
        int other = Main().Layout.Blocks.First(b => b.Name == "QuestSaveData").Index;
        Reject(() => Main().Transact(wrong, [SaveDocument.WantedBlock], wantedIndex: other));
        Reject(() => Main().Transact(wrong, [SaveDocument.WantedBlock]));
        var keep = Wanted(1000048);
        Change(new { kind = "wanted", faction = 1000131, active = false });
        Check(!Wanted(1000131).GetProperty("active").GetBoolean() && JsonElement.DeepEquals(keep, Wanted(1000048)),
            "remove just one bounty");
        string final = Main().BlobSha256;
        Change(new { index = 1, enabled = false }, "historyToggle");
        Check(Region(604).GetProperty("available").GetInt32() == amount && JsonElement.DeepEquals(keep, Wanted(1000048)), "selective replay");
        Change(new { index = 1, enabled = true }, "historyToggle");
        Check(final == Main().BlobSha256, "deterministic replay");
        byte[] encoded = SaveContainer.Encode(File.ReadAllBytes(path), Main().blob);
        var reopened = new SaveDocument(path, encoded, SaveContainer.Decode(encoded).Blob);
        Check(final == reopened.BlobSha256 && JsonElement.DeepEquals(State(), Json(RegionStats.Read(reopened))), "container round trip");
        Console.WriteLine($"PASS contributions, currency, regional bounties and replay (native bounty: {hadBounty})");
    }
}
