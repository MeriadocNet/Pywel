using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class MercenaryTests
{
    sealed record Look(int slot, uint[] choices, JsonElement[] owned);
    sealed record Level(uint level, uint exp, uint[] skills);
    sealed record Member(uint key, string number, bool readOnly, bool removable, string? blocked, uint[] skills, Level[] levels, Look[] slots);
    sealed record ListData(Member[] members, uint[] recruits, int count, int limit);

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Mercenaries: " + detail);
    }

    public static void Run(string path, string home, string backupHome)
    {
        GameGuard.Running(path);
        var original = File.ReadAllBytes(path);
        var s = new Session(home, backupHome: backupHome);
        s.Open(path);
        SaveDocument Doc() => s.Active!.Main;
        ListData Read() => JsonSerializer.SerializeToElement(s.Read("mercenaries",
            JsonSerializer.SerializeToElement(new { }))).Deserialize<ListData>()!;
        SaveDocument RoundTrip()
        {
            var bytes = SaveContainer.Encode(original, Doc().blob);
            var copy = new SaveDocument(path, bytes, SaveContainer.Decode(bytes).Blob);
            Check(copy.BlobSha256 == Doc().BlobSha256, "container roundtrip");
            return copy;
        }
        void Change(object args, string op = "editMercenary")
        {
            var input = JsonSerializer.SerializeToNode(args)!.AsObject();
            input["revision"] = s.Revision;
            s.Change(op, JsonSerializer.SerializeToElement(input));
        }
        void Reject(object args)
        {
            var before = (s.Revision, Doc().BlobSha256);
            try { Change(args); }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or ArgumentException)
            {
                Check(before == (s.Revision, Doc().BlobSha256), "rejected edit changed the save or history");
                return;
            }
            throw new InvalidOperationException("Unexpected mercenary edit: " + args);
        }

        const uint grey = SaveDocument.RobotWorker;
        var data = Read();
        var roster = Doc().ReadCompanions();
        Check(data.recruits.SequenceEqual([grey]) && data.limit == 100, "base recruitment list");
        Check(data.members.Select(m => m.number).SequenceEqual(roster.Where(c => c.Group == "mercenary")
            .Select(c => c.Number.ToString())), "only mercenaries in roster");
        // Base-game tables can omit work skills granted only with the DLC.
        // Check the active level table here and the combined list in DLC mode.
        var baseLevels = JsonSerializer.Deserialize<Dictionary<uint, Level[]>>(
            File.ReadAllBytes(Path.Combine(home, "catalog", "mercenary-levels.json")))!;
        foreach (var m in data.members)
        {
            Check(m.removable == (m.blocked == null), "dismissal status");
            if (!m.readOnly)
                Check(m.levels.Length == 5 && m.skills.SequenceEqual(baseLevels[m.key].SelectMany(l => l.skills)), "base work skill order");
            if (CompanionTypes.Shared.ShopStaff(m.key))
            {
                Check(m.readOnly && !m.removable, "shop staff protected");
                Reject(new { action = "stats", m.key, m.number, name = "shop" });
            }
        }
        var other = roster.First(c => c.Group != "mercenary");
        Reject(new { action = "stats", key = other.Key, number = other.Number.ToString(), name = "bad" });
        Reject(new { action = "recruit", key = CompanionTypes.Shared.Characters.Keys.First(SaveDocument.IsGuestWorker) });
        Reject(new { action = "recruit", key = 50901 });
        var before = Doc().BlobSha256;
        var newId = Doc().GeneratedNumber()!.Value + 1;
        var number = newId.ToString();
        Change(new { action = "recruit", key = grey });
        var robot = Read().members.Single(m => m.number == number);
        Check(robot is { key: grey, removable: true, readOnly: false, slots.Length: 0 }, "recruit Grey-0");
        Check(robot.levels.Select(l => l.exp).SequenceEqual([90u, 145u, 300u, 500u, 0u]) &&
            robot.levels.Where(l => l.skills.Length > 0).Select(l => l.level).SequenceEqual([1u, 3u, 5u]) &&
            robot.skills.SequenceEqual([1004222u, 1004223u, 1004224u]), "Grey-0 skill progression");
        var recruited = RoundTrip().BlobSha256;
        Change(new { }, "undo");
        Check(Doc().BlobSha256 == before, "undo recruitment");
        Change(new { }, "redo");
        Check(Doc().BlobSha256 == recruited, "redo recruitment with stable serial");
        Reject(new { action = "remove", key = grey, number = "0" });
        Reject(new { action = "stats", key = grey, number, stats = new { level = "6" } });
        Reject(new { action = "level", key = grey, number, level = 0 });
        Reject(new { action = "outfit", key = grey, number, slot = 4, previous = 0, item = 9102, source = "" });
        Reject(new { action = "stats", key = grey, number, name = "bad", stats = new { hp = "-1" } });
        Change(new { action = "stats", key = grey, number, name = "灰狼 · Wolf", stats = new
            { level = "5", exp = "123", skillPoints = "7", hp = "204", mp = "32" } });
        var updated = RoundTrip();
        Check(updated.ReadCompanions().Single(c => c.Number == newId).Name == "灰狼 · Wolf" &&
            updated.ReadCompanionDetails()[newId] is { Level: 5, Experience: 123, SkillPoints: 7, Health: 204, Mana: 32 },
            "combined stats and name");
        Change(new { action = "level", key = grey, number, level = 3 });
        Check(RoundTrip().ReadCompanionDetails()[newId] is { Level: 3, Experience: null, SkillPoints: 7 },
            "skill level change clears previous experience only");
        Change(new { }, "undo");
        Check(Doc().BlobSha256 == updated.BlobSha256, "undo level change");
        Change(new { action = "remove", key = grey, number });
        Check(RoundTrip().ReadCompanions().SequenceEqual(roster), "dismiss unassigned worker");
        Change(new { }, "undo");
        Check(Doc().BlobSha256 == updated.BlobSha256, "undo restores worker and stats");
        s.Open(path);

        var fighter = data.members.FirstOrDefault(m => !m.readOnly && m.slots.Any(l => l.slot == 4 && l.choices.Contains(9102u)));
        if (fighter != null)
        {
            Check(!fighter.removable && fighter.slots.Select(l => l.slot).SequenceEqual([3, 4, 5, 6, 15]), "fighter appearance slots");
            Reject(new { action = "remove", fighter.key, fighter.number });
            const uint armor = 9102, gem = 1001424;
            ulong id = ulong.Parse(fighter.number);
            var c = roster.Single(c => c.Number == id);
            uint Current(int slot) => Doc().OutfitOf(c).Single(g => g.Number == slot).Item?.Key ?? 0;
            object LookEdit(int slot, uint item, string source = "") =>
                new { action = "outfit", fighter.key, fighter.number, slot, previous = Current(slot), item, source };
            ulong serial = Doc().GeneratedNumber()!.Value + 1;
            Change(new { key = armor, value = 1, bag = 8, attributes = new { enchant = 2, unlocked = 2, gems = new uint[] { gem, 0 } } }, "add");
            var body = Read().members.Single(m => m.number == fighter.number).slots.Single(l => l.slot == 4);
            Check(body.owned.Any(i => i.GetProperty("number").GetString() == serial.ToString()), "personal storage source");
            Reject(LookEdit(3, armor));
            Reject(LookEdit(4, armor, number + "0"));
            var copy = LookEdit(4, armor, serial.ToString());
            uint previous = Current(4);
            Change(copy);
            var dressed = RoundTrip();
            Check(dressed.OutfitOf(c).Single(g => g.Number == 4).Item is { Key: armor, Number: ulong.MaxValue, EnchantLevel: 2 } look &&
                look.Sockets.Slots[0].Key == gem && dressed.Items.Single(i => i.Number == serial) is { Source: ItemSource.Inventory, Bag: 8 },
                "storage appearance copied without consuming original");
            if (previous != armor) Reject(copy);
            Change(LookEdit(4, 0));
            Check(Current(4) == 0, "clear one appearance");
            Change(LookEdit(4, armor));
            var head = fighter.slots.Single(l => l.slot == 3).choices.First(k => k != Current(3));
            Change(LookEdit(3, head));
            var both = Doc().BlobSha256;
            Change(new { action = "reset", fighter.key, fighter.number });
            Check(RoundTrip().OutfitOf(c).All(g => g.Item == null), "clear all appearances");
            Change(new { }, "undo");
            Check(Doc().BlobSha256 == both, "undo reset as one action");
        }

        if (LocalAssets.Installed(home)?.HasDlc == true)
        {
            try
            {
                DlcContent.Hidden = false;
                s = new Session(LocalAssets.Root(home, true), backupHome: backupHome);
                s.Open(path);
                var dlc = Read();
                foreach (var m in dlc.members.Where(m => !m.readOnly && m.levels.Length == 5))
                    Check(m.skills.SequenceEqual(CompanionTypes.Shared.Skills[m.key]), "DLC work skill order");
                if (dlc.count < dlc.limit)
                {
                    uint key = dlc.recruits.First(SaveDocument.IsGuestWorker);
                    Change(new { action = "recruit", key });
                    var hired = Read();
                    Check(hired.count == dlc.count + 1 && !hired.recruits.Contains(key), "festival worker limit and uniqueness");
                    Reject(new { action = "recruit", key });
                    var worker = hired.members.Single(m => m.key == key);
                    Check(worker.levels is [{ level: 1, exp: 0 }] && worker.skills.Length >= 3, "all festival skill grants");
                    Reject(new { action = "level", key, worker.number, level = 2 });
                    DlcContent.Hidden = true;
                    Reject(new { action = "remove", key, worker.number });
                    DlcContent.Hidden = false;
                    Change(new { action = "remove", key, worker.number });
                    Check(RoundTrip().ReadCompanions().SequenceEqual(roster), "dismiss festival worker");
                }
            }
            finally { DlcContent.Hidden = true; }
        }
        Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "source copy on disk changed");
        Console.WriteLine("PASS mercenary roster, name, stats, work skills, appearance copies and dismissal protections");
    }
}
