using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class RelationshipTests
{
    static void Check(bool value, string what)
    {
        if (!value) throw new Exception("Relationship/knowledge regression – " + what);
    }

    // Read the optional fields directly so that an omitted mark and an explicit zero remain distinct.
    static (uint Key, ulong Level, ulong? Learned, ulong? Mark)[] JournalRows(SaveDocument doc) =>
        SaveRecords.Read(doc.blob, doc.Layout, "KnowledgeSaveData").Fields.Named("_list")
            .Elements("KnowledgeElementSaveData").Select(row =>
            {
                var fields = row.ChildFields;
                var time = fields.Named("_learnedFieldTime");
                var flag = fields.Named("_isNewMark");
                return ((uint)fields.Named("_key").Scalar(doc.blob, "KnowledgeKey", 4),
                    fields.Named("_level").Scalar(doc.blob, "TLevel", 4),
                    time.Present ? time.Scalar(doc.blob, "uint64", 8) : (ulong?)null,
                    flag.Present ? flag.Scalar(doc.blob, "bool", 1) : (ulong?)null);
            }).ToArray();

    public static void Run(string folder, string home, bool dlc)
    {
        bool prior = DlcContent.Hidden;
        try
        {
            DlcContent.Hidden = !dlc;
            Exercise(folder, home, dlc);
        }
        finally { DlcContent.Hidden = prior; }
    }

    static void Exercise(string folder, string home, bool dlc)
    {
        var path = Path.Combine(folder, "save.save");
        GameGuard.Running(path);
        var source = File.ReadAllBytes(path);
        var s = new Session(home, backupHome: GameGuard.TestDirectory);
        s.Open(path);
        SaveDocument Doc() => s.Active!.Main;
        var baseline = Doc().BlobSha256;
        var lobby = s.Active!.Lobby?.BlobSha256;
        SaveDocument Decode()
        {
            byte[] file = SaveContainer.Encode(source, Doc().blob);
            var decoded = new SaveDocument(path, file, SaveContainer.Decode(file).Blob);
            Check(decoded.BlobSha256 == Doc().BlobSha256, "compressed save round-trip");
            Check(s.Active!.Lobby?.BlobSha256 == lobby, "lobby unchanged");
            return decoded;
        }
        JsonElement Catalog(string name) => JsonSerializer.Deserialize<JsonElement>(
            File.ReadAllBytes(Path.Combine(home, "catalog", name + ".json")));
        JsonElement Read(string command, object? args = null) => JsonSerializer.SerializeToElement(
            s.Read(command, JsonSerializer.SerializeToElement(args ?? new {})));
        void Change(string name, object? args = null)
        {
            var arg = JsonSerializer.SerializeToNode(args ?? new {})!.AsObject();
            arg["revision"] = s.Revision;
            s.Change(name, JsonSerializer.SerializeToElement(arg));
        }
        void Reject(string name, object args)
        {
            var state = (s.Revision, Doc().BlobSha256, History());
            try { Change(name, args); }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException)
            {
                Check(state == (s.Revision, Doc().BlobSha256, History()), "invalid action must be atomic");
                return;
            }
            throw new Exception("Unexpectedly accepted " + name + " " + JsonSerializer.Serialize(args));
        }
        int History() => JsonSerializer.SerializeToElement(s.Summary()).GetProperty("history").GetArrayLength();
        var profiles = Catalog("npc-relations");
        var personal = profiles.EnumerateObject().Where(p => p.Value.GetProperty("shared").GetBoolean())
            .Select(p => uint.Parse(p.Name)).ToHashSet();
        var local = profiles.EnumerateObject().Where(p => !p.Value.GetProperty("shared").GetBoolean())
            .Select(p => uint.Parse(p.Name)).ToHashSet();
        var data = Doc().ReadRelationships(personal);
        var screen = Read("relationships");
        Check(screen.GetProperty("canCreate").GetBoolean() == data.CanCreate, "creation state");
        bool Eligible(RelationshipGauge g) => g.Id.Playable == 0 &&
            (dlc || !DlcContent.Shared.Characters.Contains(g.Id.Key)) && g.State(Doc().blob).Editable;
        var field = data.Gauges.Values.Where(g => g.Id.Instance > 0 && Eligible(g))
            .GroupBy(g => g.Id.Key).OrderByDescending(g => g.Count()).FirstOrDefault()?.First();
        var mirror = data.Gauges.Values.FirstOrDefault(g => g.Global != null && g.Copies.Length > 0 && Eligible(g));
        int tested = 0;
        foreach (var gauge in new[] { field, mirror }.OfType<RelationshipGauge>())
        {
            var id = gauge.Id;
            int value = gauge.State(Doc().blob).Value == 91 ? 17 : 91;
            var siblings = data.Gauges.Values.Where(x => x.Id != id && x.Id.Key == id.Key)
                .ToDictionary(x => x.Id, x => x.State(Doc().blob).Value);
            var edit = new { key = id.Key, instance = id.Instance, playable = id.Playable, value, create = false };
            Reject("relationship", edit with { value = 101 });
            Reject("relationship", edit with { value = -1 });
            Reject("relationship", edit with { instance = uint.MaxValue });
            Change("relationship", edit);
            Check(History() == 1, "one gauge, one action");
            var decoded = Decode();
            var gauges = decoded.ReadRelationships(personal).Gauges;
            var changed = gauges[id];
            Check(changed.Parts.All(p => RelationshipGauge.Experience(decoded.blob, p) == (ulong)value),
                "all matching copies updated");
            Check(siblings.All(p => gauges[p.Key].State(decoded.blob).Value == p.Value), "other instances unchanged");
            var edited = Doc().BlobSha256;
            Change("undo");
            Check(Doc().BlobSha256 == baseline, "relationship undo");
            Change("redo");
            Check(Doc().BlobSha256 == edited, "relationship redo");
            Change("undo");
            tested++;
        }

        var interacted = data.Gauges.Values.FirstOrDefault(g => Eligible(g) && g.State(Doc().blob).Daily.Length > 0);
        if (interacted != null)
        {
            var id = interacted.Id;
            var before = interacted.State(Doc().blob);
            var clear = new { key = id.Key, instance = id.Instance, playable = id.Playable, reset = new[] { before.Daily[0] } };
            Reject("relationship", clear with { reset = [0, 0] });
            Reject("relationship", clear with { reset = [5] });
            Change("relationship", clear);
            var saved = Decode();
            var after = saved.ReadRelationships(personal).Gauges[id].State(saved.blob);
            Check(before.Value == after.Value && before.Daily.Skip(1).SequenceEqual(after.Daily), "selected daily counter");
            Change("undo");
            Check(Doc().BlobSha256 == baseline, "daily undo");
        }

        bool Free(uint key) => !data.RewardOnly.Contains(key) && !data.Gauges.Keys.Any(k => k.Key == key);
        var fresh = personal.Where(Free).OrderByDescending(k => profiles.GetProperty(k.ToString()).GetProperty("groups")
            .EnumerateArray().Any(n => n.GetString() == "witch")).FirstOrDefault();
        var add = new { key = fresh, instance = 0u, playable = 0u, value = 73, create = true };
        Reject("relationship", add with { key = local.First(Free) });
        Reject("relationship", add with { key = 1 });
        Reject("relationship", add with { key = uint.MaxValue });
        if (!dlc && DlcContent.Shared.Characters.Count != 0)
            Reject("relationship", add with { key = DlcContent.Shared.Characters.First() });
        Reject("relationship", add with { create = false });
        Reject("relationship", add with { value = 0 });
        Reject("relationship", add with { playable = 1 });
        var made = data.CanCreate && fresh != 0;
        if (made)
        {
            Change("relationship", add);
            var copy = Decode();
            var saved = copy.ReadRelationships(personal);
            var row = saved.Gauges[new(fresh, 0, 0)];
            Check(saved.Gauges.Count == data.Gauges.Count + 1 && row.State(copy.blob).Value == 73, "new personal row");
            Check(saved.RewardOnly.SetEquals(data.RewardOnly), "preserve threat flags");
            Change("relationship", add with { create = false, value = 0 });
            Check(Doc().ReadRelationships(personal).Gauges[row.Id].State(Doc().blob).Value == 0, "existing zero");
            Change("undo");
            Change("undo");
            Check(Doc().BlobSha256 == baseline, "two relationship actions reverted");
        }
        Console.WriteLine($"PASS {(dlc ? "DLC" : "base")} relationship catalogue {personal.Count + local.Count}, {tested} saved gauge cases, first record {made}, daily {interacted != null}");

        var archive = Catalog("knowledge-hidden").GetProperty("paths").EnumerateObject()
            .ToDictionary(p => uint.Parse(p.Name), p => p.Value.EnumerateArray().Select(i => i.GetUInt32()).ToArray());
        var visible = Catalog("knowledge-groups").GetProperty("paths").EnumerateObject()
            .ToDictionary(p => uint.Parse(p.Name), p => p.Value.EnumerateArray().Select(i => i.GetUInt32()).ToArray());
        var meta = Read("hiddenKnowledge");
        HashSet<uint> Protected(string name) => meta.GetProperty(name).EnumerateArray().Select(k => k.GetUInt32()).ToHashSet();
        var locked = Protected("skills");
        locked.UnionWith(Protected("map"));
        var hiddenKeys = meta.GetProperty("levels").EnumerateObject().Select(p => uint.Parse(p.Name)).ToHashSet();
        Check(!visible.Keys.Intersect(archive.Keys).Any() && hiddenKeys.SetEquals(archive.Keys), "complete independent catalogues");
        var book = Doc().ReadKnowledge();
        var h = hiddenKeys.Except(locked).OrderByDescending(k => k == 1000030).First();
        var expansion = DlcContent.Shared.Knowledge;

        void WithDlcHidden(Action check)
        {
            bool prior = DlcContent.Hidden;
            try { DlcContent.Hidden = true; check(); }
            finally { DlcContent.Hidden = prior; }
        }

        bool TestTopics()
        {
            var rows = Doc().ReadTopics().Where(t => t.Key is not (1 or 4 or 6) &&
                (dlc || !DlcContent.Shared.Characters.Contains(t.Key))).ToArray();
            var shown = screen.GetProperty("topics").EnumerateArray().ToDictionary(t => t.Key());
            Check(shown.Count == rows.Length, "only visible NPC topic rows");
            foreach (var t in rows)
            {
                var entry = shown[t.Key];
                var keys = entry.GetProperty("keys").Deserialize<uint?[]>()!;
                Check(entry.GetProperty("supported").GetBoolean() == t.Supported &&
                    keys.SequenceEqual(t.Keys.Select(k => k == 0 || visible.ContainsKey(k) ? (uint?)k : null)),
                    "topic slots retain zeros and mask unavailable entries");
            }
            Reject("relationshipTopic", new { key = uint.MaxValue, slot = 0, previous = visible.Keys.First(), replacement = visible.Keys.Last() });
            var target = rows.Where(t => t.Supported && t.Key != 0 && t.Keys.Any(visible.ContainsKey))
                .OrderByDescending(t => t.Keys.Count(visible.ContainsKey)).FirstOrDefault();
            if (target == null) return false;

            int slot = Array.FindLastIndex(target.Keys, visible.ContainsKey);
            uint previous = target.Keys[slot];
            var choices = visible.Keys.Except(target.Keys).OrderByDescending(expansion.Contains).Take(2).ToArray();
            var edit = new { key = target.Key, slot, previous, replacement = choices[0] };
            Reject("relationshipTopic", edit with { previous = choices[1] });
            Reject("relationshipTopic", edit with { slot = (slot + 1) % target.Keys.Length });
            Reject("relationshipTopic", edit with { slot = -1 });
            Reject("relationshipTopic", edit with { slot = target.Keys.Length });
            Reject("relationshipTopic", edit with { replacement = previous });
            var sibling = target.Keys.FirstOrDefault(k => k != previous && visible.ContainsKey(k));
            if (sibling != 0) Reject("relationshipTopic", edit with { replacement = sibling });
            int unavailable = Array.FindIndex(target.Keys, k => !visible.ContainsKey(k));
            if (unavailable >= 0)
                Reject("relationshipTopic", edit with { slot = unavailable, previous = target.Keys[unavailable] });
            Reject("relationshipTopic", edit with { replacement = 0 });
            Reject("relationshipTopic", edit with { replacement = h });
            Reject("relationshipTopic", edit with { replacement = uint.MaxValue });
            if (!dlc)
                Reject("relationshipTopic", edit with { replacement = expansion.First(k =>
                    KnowledgeCatalog.Shared.ItemPaths.ContainsKey(k) && !target.Keys.Contains(k)) });

            var expected = Doc().blob.ToArray();
            BitConverter.GetBytes(edit.replacement).CopyTo(expected, target.Start + 4 * slot);
            Change("relationshipTopic", edit);
            var reopened = Decode();
            Check(History() == 1 && reopened.ReadTopics().Single(t => t.Key == target.Key).Keys[slot] == edit.replacement,
                "one shared topic replaced");
            Check(expected.AsSpan().SequenceEqual(reopened.blob), "topic edit preserves counters, refresh time and all other bytes");
            Reject("relationshipTopic", edit with { replacement = choices[1] });
            if (dlc) WithDlcHidden(() =>
            {
                var topic = Read("relationships").GetProperty("topics").EnumerateArray().SingleOrDefault(t => t.Key() == target.Key);
                Check(DlcContent.Shared.Characters.Contains(target.Key) ? topic.ValueKind == JsonValueKind.Undefined :
                    topic.GetProperty("keys")[slot].ValueKind == JsonValueKind.Null, "expansion topic masked in base mode");
                Reject("relationshipTopic", edit with { previous = edit.replacement, replacement = previous });
            });
            Change("undo");
            Check(Doc().BlobSha256 == baseline, "topic undo");
            return true;
        }

        void TestIndicators()
        {
            var undo = new Stack<string>();
            void Apply(string op, object args)
            {
                var before = Doc().BlobSha256;
                Change(op, args);
                if (Doc().BlobSha256 != before) undo.Push(before);
                Check(History() == undo.Count, "one history action per effective indicator edit");
            }
            // Seed a learned DLC row in expansion mode even when the private save is from the base game.
            var keys = visible.Keys.Where(k => !expansion.Contains(k))
                .OrderByDescending(k => book.GetValueOrDefault(k) > 0).Take(3).ToArray();
            if (dlc) keys[0] = visible.Keys.Where(expansion.Contains).OrderByDescending(k => book.GetValueOrDefault(k) > 0).First();
            foreach (uint k in keys.Where(k => book.GetValueOrDefault(k) == 0))
                Apply("learn", new { key = k, action = "learn", value = 1 });
            var journal = JournalRows(Doc());
            var sources = Doc().ReadLearnRecords();
            var counter = Doc().GeneratedNumber();
            void CheckMarks(SaveDocument doc)
            {
                var raw = journal.Where(r => r.Mark == 1).Select(r => r.Key);
                var known = journal.Where(r => r.Mark == 1 && r.Level > 0 && visible.ContainsKey(r.Key)).Select(r => r.Key);
                Check(doc.ReadKnowledgeIndicators().SetEquals(raw), "all saved indicators including hidden and unknown");
                Check(Read("knowledgeIndicators").EnumerateArray().Select(k => k.GetUInt32()).Order().SequenceEqual(known.Order()),
                    "only learned visible indicators returned");
            }
            CheckMarks(Doc());
            uint first = keys[0];
            bool unread = journal.Single(r => r.Key == first).Mark != 1;
            var single = new { keys = new[] { first }, unread };
            Reject("knowledgeIndicators", single with { keys = [] });
            Reject("knowledgeIndicators", single with { keys = [first, first] });
            Reject("knowledgeIndicators", single with { keys = [first, uint.MaxValue] });
            Reject("knowledgeIndicators", single with { keys = [first, hiddenKeys.FirstOrDefault(k => book.GetValueOrDefault(k) > 0, h)] });
            if (!dlc) Reject("knowledgeIndicators", single with { keys = [first, expansion.First(KnowledgeCatalog.Shared.ItemPaths.ContainsKey)] });
            var missing = visible.Keys.FirstOrDefault(k => !book.ContainsKey(k) && !keys.Contains(k));
            if (missing != 0) Reject("knowledgeIndicators", single with { keys = [first, missing] });

            void Mark(uint[] selection, bool value)
            {
                var args = new { keys = selection, unread = value };
                foreach (ref var row in journal.AsSpan())
                    if (selection.Contains(row.Key) && (row.Mark == 1) != value) row.Mark = value ? 1UL : null;
                Apply("knowledgeIndicators", args);
                var reopened = Decode();
                Check(journal.SequenceEqual(JournalRows(reopened)) && sources.SequenceEqual(reopened.ReadLearnRecords()) &&
                    counter == reopened.GeneratedNumber(), "marker-only changes preserve levels, times, sources and serial counter");
                CheckMarks(reopened);
                var hash = reopened.BlobSha256;
                Change("knowledgeIndicators", args);
                Check(History() == undo.Count && Doc().BlobSha256 == hash, "repeating indicator edit is a no-op");
            }
            Mark([first], unread);
            Mark(keys, false);
            Mark(keys, true);
            if (dlc) WithDlcHidden(() =>
            {
                Check(!Read("knowledgeIndicators").EnumerateArray().Any(k => expansion.Contains(k.GetUInt32())),
                    "expansion marks hidden in base mode");
                Reject("knowledgeIndicators", new { keys = new[] { keys[1], first }, unread = false });
            });
            Apply("learn", new { key = first, action = "forget", value = 1 });
            journal = JournalRows(Doc());
            Check(journal.Any(r => r.Key == first && r.Level == 0 && r.Mark == 1), "forgotten row retains its saved mark");
            CheckMarks(Doc());
            Reject("knowledgeIndicators", new { keys = new[] { keys[1], first }, unread = false });
            while (undo.TryPop(out var before))
            {
                Change("undo");
                Check(Doc().BlobSha256 == before, "indicator undo restores exact previous bytes");
            }
            Check(Doc().BlobSha256 == baseline, "indicator fixture restored");
        }

        bool topic = TestTopics();
        TestIndicators();
        Console.WriteLine($"PASS {(dlc ? "DLC" : "base")} shared topic edit {topic}, individual and bulk journal indicators");

        var extra = new { group = archive[h].Last(), keys = new[] { h }, hidden = true, confirmed = true,
            dlcOnly = false, action = book.GetValueOrDefault(h) > 0 ? "forget" : "learn" };
        Reject("knowledgeSelection", extra with { confirmed = false });
        Reject("knowledgeSelection", extra with { group = 0 });
        Reject("knowledgeSelection", extra with { group = uint.MaxValue });
        Reject("knowledgeSelection", extra with { hidden = false });
        Reject("knowledgeSelection", extra with { keys = [h, h] });
        foreach (var k in new[] { Protected("skills").First(), Protected("map").First() })
            Reject("knowledgeSelection", extra with { group = archive[k].Last(), keys = [k] });
        Change("knowledgeSelection", extra);
        Check((Decode().ReadKnowledge().GetValueOrDefault(h) > 0) != (book.GetValueOrDefault(h) > 0), "hidden flag changes");
        Check(History() == 1, "one hidden selection");
        var afterHidden = Doc().BlobSha256;
        var group = visible.Where(x => x.Value[0] == 2).GroupBy(x => x.Value.Last()).First(g => g.Count() >= 3);
        var people = group.Take(3).Select(k => k.Key).ToArray();
        var selection = new { group = group.Key, keys = new[] { people[0], people[2] }, hidden = false,
            dlcOnly = false, action = book.GetValueOrDefault(people[0]) > 0 ? "forget" : "max" };
        Reject("knowledgeSelection", selection with { keys = [people[0], h] });
        Reject("knowledgeSelection", selection with { group = 8 });
        Reject("knowledgeSelection", selection with { dlcOnly = true });
        Change("knowledgeSelection", selection);
        var joint = Doc().BlobSha256;
        var savedKnowledge = Decode().ReadKnowledge();
        Check(History() == 2 && savedKnowledge.GetValueOrDefault(people[1]) == book.GetValueOrDefault(people[1]), "filtered sibling preserved");
        Check(selection.keys.All(k => savedKnowledge.GetValueOrDefault(k) == (selection.action == "forget"
            ? 0 : KnowledgeCatalog.Shared.LevelCounts[k])), "range edited");
        Change("historyToggle", new { index = 0, enabled = false });
        var replay = Doc().ReadKnowledge();
        Check(replay.GetValueOrDefault(h) == book.GetValueOrDefault(h) &&
            selection.keys.All(k => replay.GetValueOrDefault(k) == savedKnowledge.GetValueOrDefault(k)), "independent replay");
        Change("historyToggle", new { index = 0, enabled = true });
        Check(Doc().BlobSha256 == joint, "restore hidden and normal knowledge");
        Change("undo");
        Check(Doc().BlobSha256 == afterHidden, "range undo");
        Change("undo");
        Check(Doc().BlobSha256 == baseline, "both restored");
        var task = visible.First(p => p.Value[0] == 7).Key;
        Change("editProgress", new { kind = "journal", root = 7, keys = new[] { task }, action = book.GetValueOrDefault(task) > 0 ? "forget" : "learn" });
        Check((Decode().ReadKnowledge().GetValueOrDefault(task) > 0) != (book.GetValueOrDefault(task) > 0), "quest journal entry");
        Change("undo");

        var guides = Doc().ReadPlayGuides();
        var tips = Doc().ReadTipHistory();
        var guideRows = Catalog("play-guides").EnumerateObject().ToDictionary(p => uint.Parse(p.Name),
            p => p.Value.GetProperty("journal").GetBoolean());
        var transient = guideRows.Where(p => !p.Value).Select(p => p.Key)
            .OrderBy(k => tips.Contains(k)).First();
        var popup = new { kind = "tips", keys = new[] { transient }, register = !tips.Contains(transient) };
        Reject("editProgress", popup with { kind = "guides" });
        Reject("editProgress", popup with { keys = [transient, transient] });
        Change("editProgress", popup);
        var tipDoc = Decode();
        Check(tipDoc.ReadTipHistory().Contains(transient) == popup.register && guides.SequenceEqual(tipDoc.ReadPlayGuides()), "independent popup");
        Change("undo");
        var known = tips.Where(guideRows.ContainsKey).Distinct().ToArray();
        if (known.Length != 0)
        {
            Change("editProgress", new { kind = "tips", keys = known, register = false });
            Check(Decode().ReadTipHistory().SequenceEqual(tips.Where(k => !guideRows.ContainsKey(k))), "preserve unlisted or DLC tips");
            Change("undo");
        }
        if (tips.Length > 0 && tips.Distinct().Count() == tips.Length)
        {
            var scratch = Decode();
            scratch.SetTipHistory(tips, false);
            Check(scratch.ReadTipHistory().Length == 0 && scratch.ReadPlayGuides().SequenceEqual(guides), "empty tips");
            scratch.SetTipHistory(tips, true);
            Check(scratch.BlobSha256 == baseline, "recreated tips match original bytes");
        }
        Check(Doc().BlobSha256 == baseline && File.ReadAllBytes(path).SequenceEqual(source), "private save intact");
        Console.WriteLine($"PASS {(dlc ? "DLC" : "base")} knowledge groups {visible.Count}, internal {hiddenKeys.Count}, protected {locked.Count}, tutorial flags {guideRows.Count}, selective history");
    }
}
