using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class StrongholdTests
{
    static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException("FAILED: strongholds " + name);
    }

    public static void Run(Session s)
    {
        // The caller supplies a temporary slot pair. Reopen it with clean history.
        s.Open(s.Active!.FileName);
        SaveDocument Main() => s.Active!.Main;
        Strongholds.Row[] Rows() => ((Strongholds.View)s.Read("strongholds", JsonSerializer.SerializeToElement(new { }))).rows;
        void Change(string op, object args)
        {
            var input = JsonSerializer.SerializeToNode(args)!.AsObject();
            input["revision"] = s.Revision;
            s.Change(op, JsonSerializer.SerializeToElement(input));
        }
        int History() => JsonSerializer.SerializeToElement(s.Summary()).GetProperty("history").GetArrayLength();
        void Reject(object args)
        {
            var before = (Main().BlobSha256, s.Revision, History());
            try { Change("editStronghold", args); }
            catch (InvalidDataException)
            {
                Check(before == (Main().BlobSha256, s.Revision, History()), "reject invalid event atomically");
                return;
            }
            throw new InvalidOperationException("Invalid stronghold request accepted.");
        }
        string original = Main().BlobSha256;
        string? lobby = s.Active!.Lobby?.BlobSha256;
        string quests = JsonSerializer.Serialize(Journal.Read(Main()));
        var rows = Rows();
        Check(rows.Length > 0 && rows.Select(r => r.key).Distinct().Count() == rows.Length, "unique IDs");
        var ruin = rows.Where(r => r.ruin).OrderBy(r => r.discovered).First();
        var site = rows.Where(r => r.events.Length > 0 && r.key != ruin.key)
            .OrderByDescending(r => r.key == 1000187) // Pailune includes an allied faction.
            .ThenByDescending(r => r.occupied).First();
        var neutral = rows.First(r => r.events.Length == 0);
        Reject(new { kind = "occupation", key = site.key, value = uint.MaxValue });
        Reject(new { kind = "occupation", key = neutral.key, value = site.events[0].value });
        Reject(new { kind = "discover", key = ruin.key, value = 2 });
        Reject(new { kind = "discover", key = uint.MaxValue, value = 1 });
        uint first = site.occupied ? 0 : site.events[0].value;
        Change("editStronghold", new { kind = "occupation", key = site.key, value = first });
        var changed = Rows().Single(r => r.key == site.key);
        Check(History() == 1 && changed.occupied != site.occupied && changed.eventKey == first &&
            changed.discovered == site.discovered, "occupation independent of discovery");
        Change("editStronghold", new { kind = "occupation", key = site.key, value = site.eventKey });
        Check(History() == 2 && Main().BlobSha256 == original, "opposite occupation restores all original bytes");
        Change("editStronghold", new { kind = "discover", key = ruin.key, value = ruin.discovered ? 0 : 1 });
        string discovered = Main().BlobSha256;
        Check(History() == 3 && Rows().Single(r => r.key == ruin.key).discovered != ruin.discovered &&
            Main().ReadKnowledge().GetValueOrDefault(ruin.knowledge) == (ruin.discovered ? 0u : 1u), "ruin discovery");
        Change("historyToggle", new { index = 1, enabled = false });
        var replayed = Rows();
        Check(replayed.Single(r => r.key == site.key).eventKey == first &&
            replayed.Single(r => r.key == ruin.key).discovered != ruin.discovered, "selective occupation undo");
        Check(JsonSerializer.Serialize(Journal.Read(Main())) == quests && s.Active.Lobby?.BlobSha256 == lobby,
            "preserve quests and lobby");
        var encoded = SaveContainer.Encode(File.ReadAllBytes(Main().SourcePath), Main().blob);
        var reopened = new SaveDocument(Main().SourcePath, encoded, SaveContainer.Decode(encoded).Blob);
        Check(reopened.BlobSha256 == Main().BlobSha256, "container round trip");
        Change("historyToggle", new { index = 1, enabled = true });
        Check(Main().BlobSha256 == discovered, "selective occupation redo");
        for (int i = 0; i < 3; i++) Change("undo", new { });
        Check(Main().BlobSha256 == original, "undo all edits");
        Console.WriteLine($"PASS {rows.Length} sites, ruin discovery, occupancy, selective replay and persistence");
    }
}
