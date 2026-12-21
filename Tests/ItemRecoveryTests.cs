using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using Pywel;

internal static class ItemRecoveryTests
{
    sealed record Row(string kind, uint key, string id, uint max);

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("Item recovery: " + message);
    }

    static string Backup(string home, string path, string source)
    {
        var full = Path.GetFullPath(path);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full.ToLowerInvariant())))[..12];
        var dir = Path.Combine(home, "backups", new FileInfo(full).Directory!.Name + "-" + hash, "2026-01-01_12-00-00_001_abcd");
        GameGuard.Running(dir);
        GameGuard.Running(source);
        Directory.CreateDirectory(dir);
        foreach (var file in new[] { "save.save", "lobby.save" })
            File.Copy(Path.Combine(source, file), Path.Combine(dir, file));
        return Path.Combine(dir, "save.save");
    }

    public static void Run(string path, string home, string backupHome)
    {
        GameGuard.Running(path);
        var root = Path.Combine(backupHome, "recovery-" + Guid.NewGuid().ToString("N"));
        GameGuard.Running(root);
        Directory.CreateDirectory(root);
        var s = new Session(home, backupHome: root);
        SaveDocument Doc() => s.Active!.Main;
        JsonElement Read(string op) => JsonSerializer.SerializeToElement(s.Read(op, JsonSerializer.SerializeToElement(new { })), JsonSerializerOptions.Web);
        Row[] Rows() => Read("recovery").GetProperty("rows").Deserialize<Row[]>()!;
        void Change(string op, object? data = null)
        {
            var args = JsonSerializer.SerializeToNode(data ?? new { })!.AsObject();
            args["revision"] = s.Revision;
            s.Change(op, JsonSerializer.SerializeToElement(args));
        }
        void Recover(Row row, uint value, int bag) => Change("recoverItem", new { row.key, candidate=row.id, value, bag, id=23 });
        void Reject(Row row, uint value, int bag)
        {
            var before = (Doc().BlobSha256, s.Revision);
            try { Recover(row, value, bag); }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or ArgumentOutOfRangeException)
            {
                Check(before == (Doc().BlobSha256, s.Revision), "refusal changed the document or revision");
                return;
            }
            throw new InvalidOperationException("Unexpected recovery of " + row.kind + " " + row.key);
        }

        // The comparison is temporary. Neither undo nor selective replay may rely on it.
        void Exercise(string current, string backup, string kind, uint key, uint amount, int bag, Action<SaveDocument> verify)
        {
            var disk = File.ReadAllBytes(current);
            s.Open(current);
            var initial = Doc().BlobSha256;
            var row = Rows().Single(r => r.kind == kind && r.key == key && r.max > 0);
            Check(row.max == amount, kind + " recovery count");
            GameGuard.Running(backup);
            File.SetLastWriteTimeUtc(backup, File.GetLastWriteTimeUtc(backup).AddMinutes(-1));
            Reject(row, amount, bag);
            row = Rows().Single(r => r.kind == kind && r.key == key && r.max > 0);
            Reject(row, 0, bag);
            Reject(row, amount + 1, bag);
            Reject(row, amount, bag == 0 ? 2 : 0);
            if (kind == "sockets") Reject(row, amount - 1, bag);
            Reject(row with { id = "unknown" }, amount, bag);
            Reject(row with { key = 0 }, amount, bag);
            Recover(row, amount, bag);
            var restored = Doc().BlobSha256;
            Check(restored != initial && JsonSerializer.SerializeToElement(s.Summary()).GetProperty("history").GetArrayLength() == 1,
                kind + " is one operation");
            var encoded = SaveContainer.Encode(disk, Doc().blob);
            var copy = new SaveDocument(current, encoded, SaveContainer.Decode(encoded).Blob);
            Check(copy.BlobSha256 == restored, kind + " compressed readback");
            verify(copy);
            Reject(row, amount, bag);
            Check(!Rows().Any(r => r.kind == kind && r.key == key && r.max > 0), kind + " repeated offer");
            File.Delete(backup);
            Change("undo");
            Check(Doc().BlobSha256 == initial, kind + " undo");
            Change("redo");
            Check(Doc().BlobSha256 == restored, kind + " redo");
            Change("historyToggle", new { index = 0, enabled = false });
            Check(Doc().BlobSha256 == initial, kind + " disable");
            Change("historyToggle", new { index = 0, enabled = true });
            Check(Doc().BlobSha256 == restored, kind + " replay without source");
            Check(File.ReadAllBytes(current).AsSpan().SequenceEqual(disk), "current slot changed on disk");
        }

        // Simulate a local game log inside the test directory. It must not
        // affect live files, and stale evidence cannot authorize replacement.
        s.Open(path);
        var keys = Doc().Items.Select(i=>i.Key).Concat(Rows().Select(h=>h.key)).ToHashSet();
        uint missing = Read("config").GetProperty("addable").Deserialize<uint[]>()!
            .First(k=>!keys.Contains(k) && ItemRules.Stack(k)>=3 && ItemRules.Reward(k)==null);
        var bin = Directory.CreateDirectory(Path.Combine(root,"bin64")).FullName;
        Directory.CreateDirectory(Path.Combine(root,"0008"));
        File.WriteAllText(Path.Combine(root,"0008","0.pamt"),"test");
        File.WriteAllText(Path.Combine(root,"pywel-assets.json"),JsonSerializer.Serialize(new { game=root }));
        string log = Path.Combine(bin,"Inventory.log");
        File.WriteAllText(log,$"event=lost itemKey={missing} quantity=2");
        var eventRow = Rows().Single(r=>r.kind=="external" && r.key==missing);
        Check(eventRow.max==2, "log count without a second save");
        File.WriteAllText(log,$"event=lost itemKey={missing} quantity=3");
        Reject(eventRow, 2, 8);
        eventRow = Rows().Single(r=>r.kind=="external" && r.key==missing);
        Check(eventRow.max==3, "rescan log after rotation");
        Recover(eventRow,2,8);
        Check(Doc().Items.Single(i=>i.Key==missing) is { Bag:8, Quantity:2 } &&
            Rows().All(r=>r.key!=missing || r.max==0), "no regrant from the same log");
        File.Delete(log);
        Change("historyToggle",new { index=0, enabled=false });
        Check(Doc().Items.All(i=>i.Key!=missing), "remove recovery after log rotation");
        Change("historyToggle",new { index=0, enabled=true });
        Check(Doc().Items.Single(i=>i.Key==missing) is { Bag:8, Quantity:2 }, "replay after log rotation");
        Console.WriteLine("PASS external log recovery, rescan, partial return to storage and replay");

        // Create a known three-unit deficit using a normal, previously absent stack.
        s.Open(path);
        var held = Doc().Items.Select(i => i.Key).Concat(Rows().Select(h => h.key)).ToHashSet();
        uint key = Read("config").GetProperty("addable").Deserialize<uint[]>()!
            .First(k => !held.Contains(k) && ItemRules.Stack(k) >= 3 && ItemRules.Reward(k) == null);
        Change("add", new { key, bag = 2, value = 3 });
        var backup = Backup(root, path, s.Active!.Export(root));
        Change("undo");
        Exercise(path, backup, "difference", key, 3, 2, d =>
            Check(d.Items.Single(i => i.Key == key) is { Source: ItemSource.Inventory, Bag: 2, Quantity: 3 }, "restored stack"));
        Console.WriteLine("PASS item recovery, missing stack, stale selection, duplicate protection, replay and readback");

        // Optional real fixture. Two copies of the same weapon bracket five socket alerts.
        const uint weapon = 15901;
        var previous = new List<(string Folder, ulong Number, uint[] Gems)>();
        var candidates = new List<(string File, ulong Number, uint[] Gems)>();
        foreach (var dir in Directory.GetDirectories(backupHome, "slot*"))
        {
            var file = Path.Combine(dir, "save.save");
            GameGuard.Running(file);
            if (!File.Exists(file) || !File.Exists(Path.Combine(dir, "lobby.save"))) continue;
            var doc = SaveDocument.Open(file);
            var alerts = RecoveryHistory.Read(doc).Where(h => h.Kind == "alert35" && h.HostKey == weapon).ToArray();
            foreach (var item in doc.Items.Where(i => i.Source == ItemSource.Equipment && i.Key == weapon && i.Sockets.Unlocked == 5))
            {
                var gems = item.Sockets.Slots.Where(g => g.HasGem).Select(g => g.Key).ToArray();
                if (gems.Length == 5) previous.Add((dir, item.Number, gems));
                if (gems.Length == 0 && alerts.Length == 5 && alerts.All(a => a.UnixTime == alerts[0].UnixTime))
                    candidates.Add((file, item.Number, alerts.Select(a => a.Key).ToArray()));
            }
        }
        foreach (var candidate in candidates)
        {
            var match = previous.Find(p => p.Number == candidate.Number && p.Gems.SequenceEqual(candidate.Gems));
            if (match.Folder == null) continue;
            var secondRoot = Directory.CreateDirectory(Path.Combine(root, "gems")).FullName;
            s = new Session(home, backupHome: secondRoot);
            var old = Backup(secondRoot, candidate.File, match.Folder);
            Exercise(candidate.File, old, "sockets", weapon, 5, 0, d =>
            {
                var target = d.Items.Single(i => i.Key == weapon && i.Number == match.Number);
                Check(target.Sockets.Slots.Take(5).Select(g => g.Key).SequenceEqual(match.Gems), "socket order and duplicate gems");
            });
            Console.WriteLine("PASS five game socket alerts, matching weapon, restored sockets, undo and replay");
            return;
        }
        Console.WriteLine("SKIP socket recovery fixture (no matching five-socket save pair)");
    }
}
