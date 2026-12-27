using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class BackupListTests
{
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value, Web);
    static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Backup list · " + label);
    }
    static void Reject(Action attempt, string label)
    {
        try { attempt(); }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException
            or ArgumentException or UnauthorizedAccessException) { return; }
        throw new InvalidOperationException("Backup list accepted " + label);
    }

    public static void Run(string temp, string sourceMain)
    {
        // A copy made by the test harness is our only input. Even the simulated LocalAppData
        // and the profile with a vanished slot are private to this run.
        var prefix = Path.GetFullPath(temp).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        Check(prefix.StartsWith(Path.GetFullPath(GameGuard.TestDirectory).TrimEnd(Path.DirectorySeparatorChar) +
            Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            Path.GetFullPath(sourceMain).StartsWith(prefix, StringComparison.OrdinalIgnoreCase), "private fixture required");
        string root = Directory.CreateDirectory(Path.Combine(temp, "backup-list-" + Guid.NewGuid().ToString("N"))).FullName;
        string home = Directory.CreateDirectory(Path.Combine(root, "editor")).FullName;
        string local = Directory.CreateDirectory(Path.Combine(root, "local")).FullName;
        string profiles = Path.Combine(local, "Pearl Abyss", "CD", "save");
        const string first = "account-A", second = "account-B";
        string Live(int id, string profile = first) => Path.Combine(profiles, profile, "slot" + id);
        static string Main(string dir) => Path.Combine(dir, "save.save");
        static string Lobby(string dir) => Path.Combine(dir, "lobby.save");
        string RootFor(int id, string profile = first)
        {
            string path = Path.GetFullPath(Main(Live(id,profile))).ToLowerInvariant();
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..12];
            return Path.Combine(home, "backups", $"slot{id}-{hash}");
        }

        var raw = File.ReadAllBytes(sourceMain);
        var meta = File.ReadAllBytes(Lobby(Path.GetDirectoryName(sourceMain)!));
        // Both halves of the old target should differ from the incoming backup.
        var changed = new Slot(sourceMain, home);
        changed.Main.AdvanceFieldTime(changed.Main.ReadFieldTime().After(0, 1, 0));
        var lobby = changed.Lobby!;
        var slot = SaveRecords.Read(lobby.blob, lobby.Layout, "LobbySaveData").Fields.Named("_slotSaveData");
        Explorer.Set(lobby, $"b0/{slot.FieldIndex}/{slot.ChildFields.Named("_generatedTime").FieldIndex}", "1000000000");
        var alternate = SaveContainer.Encode(raw, changed.Main.blob);
        var alternateMeta = SaveContainer.Encode(meta, lobby.blob);
        Check(!alternate.AsSpan().SequenceEqual(raw) && !alternateMeta.AsSpan().SequenceEqual(meta), "two distinct valid pairs");

        void Pair(string folder, bool old = false)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Main(folder), old ? alternate : raw);
            File.WriteAllBytes(Lobby(folder), old ? alternateMeta : meta);
        }
        bool Same(string folder, bool old = false) =>
            File.Exists(Main(folder)) && File.Exists(Lobby(folder)) &&
            File.ReadAllBytes(Main(folder)).AsSpan().SequenceEqual(old ? alternate : raw) &&
            File.ReadAllBytes(Lobby(folder)).AsSpan().SequenceEqual(old ? alternateMeta : meta);

        Pair(Live(0));
        Pair(Live(100), true);
        Pair(Live(100, second), true);
        Directory.CreateDirectory(Live(103));
        File.WriteAllBytes(Main(Live(103)), alternate);
        Directory.CreateDirectory(Live(104));
        File.WriteAllText(Live(105), "reserved");

        const string stamp = "2026-12-18_20-00-00_123_abcde";
        string ordinary = Path.Combine(RootFor(102), stamp);
        Pair(ordinary); // slot102 no longer exists in this profile.
        Pair(Path.Combine(RootFor(102,second), stamp), true);
        string orphan = Path.Combine(RootFor(107,"absent-profile"),stamp);
        Pair(orphan);
        string partial = Directory.CreateDirectory(Path.Combine(RootFor(101), stamp)).FullName;
        File.WriteAllBytes(Main(partial), raw);
        string truncated = Directory.CreateDirectory(Path.Combine(RootFor(0), stamp)).FullName;
        File.WriteAllBytes(Main(truncated), raw[..32]);
        File.WriteAllBytes(Lobby(truncated), meta);

        string reward = Path.Combine(local, "PywelEditor", "RewardGuard", first, "slot100", "2026-12-17_21-30-30_124_345_reward");
        Pair(reward);
        byte[] marker = [..SHA256.HashData(raw), ..SHA256.HashData(meta)];
        string markerPath = Path.Combine(reward, "pair.rg");
        File.WriteAllBytes(markerPath, marker);
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(reward)!, "pending.rg"), marker);
        string legacy13 = Path.Combine(home, "backups", "Before-Pywel-1.3.0-20261217-142843","save",first,"slot1");
        string legacy14 = Path.Combine(home, "backups", "Before-Pywel-1.4.0-20261218",first,"slot2");
        Pair(legacy13, true);
        Pair(legacy14);
        Pair(Path.Combine(home,"backups","Before-Pywel-1.4.0-20261218","unavailable","slot2"));
        File.WriteAllText(Path.Combine(legacy13,"keep.txt"), "not a save");

        var session = new Session(home, backupLocal: local);
        JsonElement List() => Json(session.Read("backupList", default));
        JsonElement Targets(string token, string profile = first) =>
            Json(session.Read("backupTargets", Json(new { token, profile })));
        JsonElement Write(string ticket, int slot) => Json(session.Read("backupWrite", Json(new { ticket, slot })));
        static string Text(JsonElement row, string key) => row.GetProperty(key).GetString() ?? "";
        static bool HasIssue(JsonElement entry) => entry.TryGetProperty("issue", out var issue) &&
            issue.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(issue.GetString());
        static JsonElement Entry(JsonElement listing, string kind, int id, string profile = first) =>
            listing.GetProperty("entries").EnumerateArray().Single(row => Text(row, "kind") == kind &&
                row.GetProperty("originId").GetInt32() == id && Text(row, "profile") == profile);
        static JsonElement Target(JsonElement preview, int id) => preview.GetProperty("targets").EnumerateArray()
            .Single(row => row.GetProperty("id").GetInt32() == id);
        string Ticket(string kind, int id) => Text(Targets(Text(Entry(List(), kind, id), "token")), "ticket");

        var initial = List();
        var status=Json(session.Read("backupStatus",default));
        Check(!status.GetProperty("running").GetBoolean()&&!status.GetProperty("dirty").GetBoolean(),"safe entry without open save");
        Check(session.Active == null && !initial.GetProperty("running").GetBoolean(), "global list without an open save");
        Check(initial.GetProperty("profiles").EnumerateArray().Select(p=>p.GetString()).ToHashSet().SetEquals([first,second]),
            "separate profiles");
        var original = Entry(initial, "editor", 102);
        string token = Text(original,"token");
        Check(!HasIssue(original) && Text(original,"name") == "slot102" &&
            Text(original,"savedAt").StartsWith("2026-12-18 20:00:00",StringComparison.Ordinal) &&
            Text(original,"gameDate") == SlotMetadata.Beside(Main(ordinary)).GameDate &&
            !original.GetProperty("current").GetBoolean() && original.GetProperty("size").GetInt64() > 0,
            "deleted source slot, backup creation date and in-game date");
        Check(token.Length > 0 && token != Text(Entry(initial,"editor",102,second), "token"),
            "identical folder stamp in two profiles");
        Check(!HasIssue(Entry(initial,"reward",100)) && !HasIssue(Entry(initial,"legacy",1)) &&
            !HasIssue(Entry(initial,"legacy",2)), "both historical layouts and Reward Guard");
        Check(HasIssue(Entry(initial,"legacy",2,"unavailable")), "legacy backup tied to missing profile stays read-only");
        Check(!initial.GetProperty("entries").EnumerateArray().Any(e => e.GetProperty("originId").GetInt32()==101 && !HasIssue(e)),
            "incomplete source never offered for copying");
        Check(!initial.GetProperty("entries").EnumerateArray().Any(e => e.GetProperty("originId").GetInt32()==0 && !HasIssue(e)),
            "a truncated save cannot be mistaken for a healthy snapshot");
        Reject(()=>Targets(token,second),"a different destination profile");
        Reject(()=>Targets(ordinary),"a raw source directory in place of a token");
        Reject(()=>Targets(token,".."),"profile traversal");
        var fresh = List();
        string reference=Text(original,"reference");
        Check(reference.Length==64&&Text(Entry(fresh,"editor",102),"reference")==reference&&
            Text(Entry(fresh,"editor",102,second),"reference")!=reference,"stable row identity separate from preview token");
        Reject(()=>Targets(reference),"display reference submitted as an access token");
        Reject(()=>Targets(token),"source token after refreshing the list");
        var choices = Targets(Text(Entry(fresh,"editor",102),"token"));
        Check(Target(choices,100).GetProperty("occupied").GetBoolean() && !HasIssue(Target(choices,100)) &&
            !Target(choices,102).GetProperty("occupied").GetBoolean() && !HasIssue(Target(choices,102)), "occupied and vacant slots");
        foreach (int id in new[]{103,104,105})
        {
            Check(!choices.GetProperty("targets").EnumerateArray().Any(row => row.GetProperty("id").GetInt32()==id && !HasIssue(row)),
                "partial slots, empty directories and ordinary files are reserved");
            var blocked = Ticket("editor",102);
            Reject(()=>Write(blocked,id),"a reserved slot");
        }
        var badRange = Ticket("editor",102);
        Reject(()=>Write(badRange,109),"out-of-range slot");
        Reject(()=>Write("bad-ticket",102),"forged confirmation");
        Check(!Directory.Exists(Live(102)) && !File.Exists(Lobby(Live(103))) &&
            !Directory.EnumerateFileSystemEntries(Live(104)).Any() && File.ReadAllText(Live(105))=="reserved",
            "rejected operations are read-only");

        string touched=Ticket("editor",102);
        File.SetLastWriteTimeUtc(Main(ordinary),File.GetLastWriteTimeUtc(Main(ordinary)).AddMinutes(-1));
        Reject(()=>Write(touched,102),"only source timestamp changed after preview");
        touched=Ticket("editor",102);
        File.SetLastWriteTimeUtc(Lobby(Live(100)),File.GetLastWriteTimeUtc(Lobby(Live(100))).AddMinutes(-1));
        Reject(()=>Write(touched,100),"only destination timestamp changed after preview");
        Check(!Directory.Exists(Live(102))&&Same(Live(100),true),"timestamp-only edits preserved");
        string changedSource = Ticket("editor",102);
        Pair(ordinary,true);
        Reject(()=>Write(changedSource,102),"source changed after preview");
        Check(!Directory.Exists(Live(102)) && Same(ordinary,true), "do not publish changed source");
        Pair(ordinary);
        string changedTarget = Ticket("editor",102);
        File.WriteAllBytes(Lobby(Live(100)),meta);
        Reject(()=>Write(changedTarget,100),"lobby changed after preview");
        Check(File.ReadAllBytes(Main(Live(100))).AsSpan().SequenceEqual(alternate) &&
            File.ReadAllBytes(Lobby(Live(100))).AsSpan().SequenceEqual(meta),"external target change retained");
        Pair(Live(100),true);
        string race = Ticket("editor",102);
        Pair(Live(107),true);
        Reject(()=>Write(race,107),"new slot created after preview");
        Check(Same(Live(107),true),"other writer wins");
        string forged = Ticket("reward",100);
        File.WriteAllBytes(markerPath,new byte[64]);
        Reject(()=>Write(forged,102),"modified reward digest");
        Check(!Directory.Exists(Live(102)),"reject bad reward before publishing");
        File.WriteAllBytes(markerPath,marker);

        string stale = Ticket("editor",102);
        session.Open(Main(Live(0)));
        Reject(()=>Write(stale,102),"ticket from a different active session");
        Check(Same(Live(0)) && !Directory.Exists(Live(102)), "switching saves cancels a pending confirmation");

        string restore = Ticket("editor",102);
        var restored = Write(restore,102);
        Check(restored.GetProperty("created").GetBoolean() && Same(Live(102)) &&
            Same(ordinary) && Same(Live(100),true), "restore a disappeared slot byte-for-byte");
        Reject(()=>Write(restore,108),"reused ticket");
        Check(!Directory.Exists(Live(108)), "reused ticket has no effect");
        session.Open(Main(Live(100)));
        var active = Entry(List(),"reward",100);
        Check(active.GetProperty("current").GetBoolean() && Target(Targets(Text(active,"token")),100)
            .GetProperty("current").GetBoolean(), "current slot marked in list and destination picker");
        var replaced = Write(Ticket("reward",100),100);
        Check(!replaced.GetProperty("created").GetBoolean() && Same(Live(100)) && Same(reward),
            "reward pair restores both files");
        Check(Directory.EnumerateDirectories(RootFor(100)).Any(path=>Same(path,true)),
            "backup of both original files before overwrite");
        Check(Same(Live(100,second),true), "other profile unchanged");
        // A backup created by the restore itself must be usable, including its lobby counter and clock.
        Write(Ticket("editor",100),100);
        Check(Same(Live(100),true) && Directory.EnumerateDirectories(RootFor(100)).Any(path=>Same(path)),
            "restore the safety copy and back up the replaced pair");

        var legacy = Write(Ticket("legacy",1),106);
        Check(legacy.GetProperty("created").GetBoolean() && Same(Live(106),true) &&
            SlotMetadata.Beside(Main(Live(106))).GameDate == SlotMetadata.Beside(Main(legacy13)).GameDate &&
            !File.Exists(Path.Combine(Live(106),"keep.txt")), "legacy copy preserves game time and excludes unrelated files");
        Write(Ticket("legacy",2),108);
        Check(Same(Live(108)) && Same(legacy13,true) && Same(legacy14) && Same(Live(0)) &&
            Same(Path.GetDirectoryName(sourceMain)!), "all source pairs retained");

        // A path digest from a moved profile cannot establish ownership. Never let such a
        // backup replace a known save, even when the user explicitly picks that profile.
        JsonElement OrphanTargets() => Targets(Text(Entry(List(),"editor",107,""),"token"),first);
        var limited = OrphanTargets();
        Check(HasIssue(Target(limited,100)) && HasIssue(Target(limited,1)) && !HasIssue(Target(limited,101)),
            "unknown source profile limited to empty manual slots");
        Reject(()=>Write(Text(limited,"ticket"),100),"unknown owner replacing an occupied slot");
        var auto = OrphanTargets();
        Reject(()=>Write(Text(auto,"ticket"),1),"unknown owner targeting an autosave");
        Write(Text(OrphanTargets(),"ticket"),101);
        Check(Same(orphan) && Same(Live(101)) && Same(Live(100),true) && !Directory.Exists(Live(1)),
            "orphan backup imports into the selected vacant manual slot only");
        // Simulate termination after replacing only the companion. Detect the precise
        // old/new combination, leave it untouched on read, then restore by explicit ticket.
        string before=Path.Combine(RootFor(2,second),stamp), interrupted=Live(2,second);
        Pair(before);
        Pair(interrupted);
        File.WriteAllBytes(Path.Combine(before,Slot.JournalFile),
            [..SHA256.HashData(raw),..SHA256.HashData(meta),..SHA256.HashData(alternate),..SHA256.HashData(alternateMeta)]);
        JsonElement InterruptedSource()=>Entry(List(),"editor",2,second);
        Check(!InterruptedSource().GetProperty("interrupted").GetBoolean(),"journal without replacement");
        Pair(interrupted,true);
        Check(!InterruptedSource().GetProperty("interrupted").GetBoolean(),"complete commit with leftover journal");
        File.WriteAllBytes(Main(interrupted),raw);
        var saved=InterruptedSource();
        Check(saved.GetProperty("interrupted").GetBoolean()&&!HasIssue(saved),"interrupted write recognized");
        var prior=session.Active;
        Reject(()=>session.Open(Main(interrupted)),"opening a mismatched pair");
        Check(session.Active==prior&&File.ReadAllBytes(Lobby(interrupted)).AsSpan().SequenceEqual(alternateMeta),
            "interrupted pair is not automatically overwritten");
        var resumed=Write(Text(Targets(Text(saved,"token"),second),"ticket"),2);
        string mixed=Text(resumed,"backup");
        Check(Same(interrupted)&&File.Exists(Path.Combine(mixed,Slot.MixedFile))&&
            !session.Active!.Backups().Contains(mixed)&&Same(before),"interrupted pair quarantined");
        var afterwards=List().GetProperty("entries").EnumerateArray().Where(row=>Text(row,"kind")=="editor"&&
            row.GetProperty("originId").GetInt32()==2&&Text(row,"profile")==second).ToArray();
        Check(afterwards.Length==2&&afterwards.Count(HasIssue)==1&&afterwards.All(row=>!row.GetProperty("interrupted").GetBoolean()),
            "quarantine excluded from selectable backups after recovery");
        string dirty = Ticket("legacy",1);
        var pending = session.Active!.Main;
        pending.AdvanceFieldTime(pending.ReadFieldTime().After(0,1,0));
        Check(Json(session.Read("backupStatus",default)).GetProperty("dirty").GetBoolean(),"detect current-file changes");
        Reject(()=>session.Commit(ordinary),"current-file restore with unsaved work");
        Reject(()=>Write(dirty,1),"overwriting a session with unsaved work");
        Check(session.Active.Dirty && !Directory.Exists(Live(1)), "pending edits retained");
        Check(!Directory.EnumerateDirectories(Path.Combine(profiles,first),".pywel*").Any(), "no staging directory left behind");
    }
}
