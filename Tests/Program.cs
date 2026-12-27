using System.IO.Compression;
using System.Text.Json;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using Pywel;

// The only inputs from the game are two ordinary file reads per slot.
// Even the read/roundtrip checks run against private copies.
DlcContent.Hidden = true;
var temp = Directory.CreateTempSubdirectory("Pywel-tests-");
GameGuard.TestDirectory = temp.FullName;
try
{
    if(args is ["--nexus-vault-fixture"])
    {
        NexusCredentialStoreTests.WindowsRoundTrip();
        Console.WriteLine("PASS isolated Windows credential round trip and fixture removal");
        return;
    }
    GameLocatorTests.Run(temp.FullName);
    Console.WriteLine("PASS game directory discovery, installation validation, profile and rollback");
    if(args is ["--game-locator-only"])return;
    ModLogTests.Run(temp.FullName);
    Console.WriteLine("PASS DMM and ASI loader diagnostics");
    if(args is ["--mod-logs-only"])return;
    NexusLoginTests.Run().GetAwaiter().GetResult();
    NexusSsoTests.Run().GetAwaiter().GetResult();
    NexusCredentialStoreTests.Run();
    NexusRememberTests.Run().GetAwaiter().GetResult();
    BrowserProxyTests.Run(temp.FullName);
    Console.WriteLine("PASS Nexus sign-in, Windows key storage, automatic reconnection, session isolation and offline SSO");
    Console.WriteLine("PASS private browser proxy selection, normalization and configuration round trips");
    if(args is ["--nexus-login-only"])return;
    NexusAdultConsentTests.Run(temp.FullName);
    NexusContentTests.Run(temp.FullName).GetAwaiter().GetResult();
    NexusCatalogTests.Run().GetAwaiter().GetResult();
    NexusTranslationTests.Run();
    Console.WriteLine("PASS Nexus catalog, sorting, categories, age warnings and English description translation");
    ModManagerTests.Run(temp.FullName).GetAwaiter().GetResult();
    DmmMatchingTests.Run(temp.FullName).GetAwaiter().GetResult();
    NexusPageTests.Run().GetAwaiter().GetResult();
    NexusTransferTests.Run(temp.FullName).GetAwaiter().GetResult();
    Console.WriteLine("PASS mod installation, updates, restore, disabling and Nexus API isolation");
    if(args is ["--mods-only"])return;
    BenchmarkDataTests.Run(temp.FullName);
    QualityAdvisorTests.Run();
    GraphicsStoreTests.Run(temp.FullName);
    Console.WriteLine("PASS offline benchmark matching, multi-device profiles, graphics settings and DLSS checks");
    if(args is ["--graphics-only"])return;
    var sources = Slot.Find();
    if (sources.Length == 0) throw new FileNotFoundException("No installed Crimson Desert slots found.");
    string? chosen = null;
    foreach (var (source, i) in sources.Select((p, i) => (p, i)))
    {
        string copy = Directory.CreateDirectory(Path.Combine(temp.FullName, $"slot{i}")).FullName;
        foreach (string file in new[] { source, Path.Combine(Path.GetDirectoryName(source)!, "lobby.save") })
        {
            string target = Path.Combine(copy, Path.GetFileName(file));
            File.Copy(file, target);
            var input = File.ReadAllBytes(target);
            var raw = SaveContainer.Decode(input).Blob;
            var roundtrip = SaveContainer.Decode(SaveContainer.Encode(input, raw)).Blob;
            Check(roundtrip.AsSpan().SequenceEqual(raw), $"container {i}/{Path.GetFileName(file)}");
        }
        if(i==0)
        {
            BackupListTests.Run(temp.FullName,Path.Combine(copy,"save.save"));
            Console.WriteLine("PASS automatic backups, deleted slots, historical layouts, paired recovery and write guards");
            if(args is ["--backups-only"])return;
        }
        var s = new Session(temp.FullName);
        var summary = Json(s.Open(Path.Combine(copy, "save.save")));
        var doc = s.Active!.Main;
        var counts = (doc.Items.Count, Journal.Read(doc).quests.Count, doc.ReadMap().Discoveries.Count);
        Check(s.Active.Lobby != null && !s.Active.Dirty && counts.Item1 > 0, "load pair");
        var space = doc.BagSpace();
        int highest = doc.Items.Where(i => i.Source == ItemSource.Inventory && i.Bag == 2)
            .Select(i => (int)i.Slot).DefaultIfEmpty(-1).Max();
        Check(summary.GetProperty("capacity").GetInt32() == space.Total &&
            summary.GetProperty("capacityBase").GetInt32() == 50 && summary.GetProperty("capacityMax").GetInt32() == 240 &&
            summary.GetProperty("capacityMin").GetDecimal() == Math.Max(space.Used, Math.Max(50, highest + 1)),
            "backpack capacity and occupied slots");
        var storage = doc.HasPersonalStorage ? doc.BagSpace(8) : (Used: 0m, Total: 0);
        Check(summary.GetProperty("storageAvailable").GetBoolean() == doc.HasPersonalStorage &&
            summary.GetProperty("storageUsed").GetDecimal() == storage.Used &&
            summary.GetProperty("storageCapacity").GetInt32() == storage.Total, "storage summary");
        if (chosen == null && space.Used < space.Total && storage.Total - storage.Used >= 2 &&
            Json(s.Read("map", Json(new { }))).GetProperty("canMovePlayer").GetBoolean()) chosen = copy;
        if (i == 0) SerialNumberTests.Run(Path.Combine(copy, "save.save"), temp.FullName);
        RegionTests.Run(s);
        Console.WriteLine($"PASS {Path.GetFileName(Path.GetDirectoryName(source))} v{summary.GetProperty("version")} {counts} items/quests/discoveries, backpack {space.Used}/{space.Total}, highest slot {highest}");
    }
    if (chosen == null) throw new InvalidOperationException("Need a main-world save with a spare backpack slot and two free storage slots.");
    RecoveryLogTests.Run(temp.FullName);
    ExerciseRealm(chosen, temp.FullName);
    var home = Path.GetFullPath(Path.Combine(WorldFolder(), ".."));
    var dlcHome = LocalAssets.Root(home, true);
    GraphicsStoreTests.Run(temp.FullName,home);
    Console.WriteLine("PASS installed Windows graphics schema against the private XML fixture");
    WaypointTests.Run(chosen,home);
    QuestFlowTests.Run(chosen, home, dlcHome);
    HouseFurnishingsTests.Run(chosen,home);
    KukuPotTests.Run(chosen,home);
    LifeProgressTests.Run(chosen,home);
    RelationshipTests.Run(chosen,home,false);
    RecipeMaterialTests.Run(chosen,home,dlcHome);
    ItemRecoveryTests.Run(Path.Combine(chosen, "save.save"), home, temp.FullName);
    AnimalTests.Run(Path.Combine(chosen, "save.save"), home, temp.FullName);
    HeroGearTests.Run(Path.Combine(chosen, "save.save"), home, temp.FullName);
    AnimalRosterTests.Run(Path.Combine(chosen, "save.save"), home, temp.FullName);
    AnimalSkillTests.Run(Path.Combine(chosen, "save.save"), home, temp.FullName);
    MercenaryTests.Run(Path.Combine(chosen, "save.save"), home, temp.FullName);
    VehicleRosterTests.Run(Path.Combine(chosen, "save.save"), home, temp.FullName);
    VehicleCargoTests.Run(Path.Combine(chosen, "save.save"), home, temp.FullName);
    WarehouseTests.Run(Path.Combine(chosen, "save.save"), home, temp.FullName);
    RewardGuardTests.Run(Path.Combine(chosen, "save.save"), home, temp.FullName);
    if (LocalAssets.Installed(home)?.HasDlc == true)
    {
        Check(LocalAssets.Ready(home), "complete base and expansion resources");
        try
        {
            DlcContent.Hidden = false;
            var path = Path.Combine(chosen, "save.save");
            HomeEditorTests.Run(chosen,dlcHome);
            HomeFinishesTests.Run(chosen,dlcHome);
            LifeProgressTests.Run(chosen,dlcHome);
            RelationshipTests.Run(chosen,dlcHome,true);
            KukuPotTests.Run(chosen,dlcHome);
            HeroGearTests.Run(path, dlcHome, temp.FullName);
            AnimalRosterTests.Run(path, dlcHome, temp.FullName);
            AnimalSkillTests.Run(path, dlcHome, temp.FullName);
            VehicleRosterTests.Run(path, dlcHome, temp.FullName);
            VehicleCargoTests.Run(path, dlcHome, temp.FullName);
            WarehouseTests.Run(path, dlcHome, temp.FullName);
            var progress = new Session(dlcHome, backupHome: temp.FullName);
            progress.Open(path);
            DlcProgressTests.Run(progress);
            TechDlcTests.Run(chosen, temp.FullName, dlcHome);
            WaypointTests.Run(chosen,dlcHome);
            MapDlcTests.Run(path, dlcHome);
            ContentModeTests.Run(path, home, dlcHome, temp.FullName);
        }
        finally { DlcContent.Hidden = true; }
    }
    ExerciseSkills(chosen, temp.FullName);
    ExerciseSlotStamp(chosen, temp.FullName);
    ExerciseNewSlot(chosen, temp.FullName);
    ExerciseBatches(chosen, temp.FullName);
    ExerciseCustomization(chosen, temp.FullName);
    InventoryCatalogTests.Run(chosen, home, dlcHome);
    ExerciseLanguages(chosen, temp.FullName);
    foreach(string file in new[]{"points.json","nexus.json"})
        File.Copy(Path.Combine(home,"catalog",file),Path.Combine(Directory.CreateDirectory(Path.Combine(temp.FullName,"catalog")).FullName,file), true);
    Exercise(chosen, temp.FullName);
    ExerciseHistory(chosen, temp.FullName);
    Console.WriteLine($"PASS {sources.Length} pairs checked. All writes were made to private temporary copies.");
}
finally
{
    if (temp.Parent?.FullName == Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) &&
        temp.Name.StartsWith("Pywel-tests-", StringComparison.Ordinal)) temp.Delete(recursive: true);
}

static JsonElement Json(object data) => JsonSerializer.SerializeToElement(data);

// Placed decorations can advance the serial past the stored lobby counter on save.
static byte[] ExpectedLobby(Slot slot)
{
    var lobby = slot.Lobby!;
    var expected = lobby.blob.ToArray();
    var serial = SaveRecords.Read(lobby.blob, lobby.Layout, "LobbySaveData").Fields.Named("_generateNo");
    BitConverter.GetBytes(slot.Main.GeneratedNumber()!.Value).CopyTo(expected, serial.StartOffset);
    return expected;
}
static void ExerciseRealm(string folder, string home)
{
    var catalog = Directory.CreateDirectory(Path.Combine(home, "catalog")).FullName;
    foreach (var file in new[] { "research", "kuku", "strongholds", "royal", "knowledge", "knowledge-en" })
        File.Copy(Path.Combine(WorldFolder(), "..", "catalog", file + ".json"), Path.Combine(catalog, file + ".json"));
    var path = Path.Combine(folder, "save.save");
    var s = new Session(home);
    s.Open(path);
    HoldingTests.Run(s);
    StrongholdTests.Run(s);
    s.Open(path);
    SaveDocument Doc() => s.Active!.Main;
    JsonElement[] Read() => Json(s.Read("research", Json(new { }))).EnumerateArray().ToArray();
    void Change(string op, object? args = null)
    {
        var input = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
        input["revision"] = s.Revision;
        s.Change(op, Json(input));
    }
    var catalogTrees = Read();
    var trees = catalogTrees.Where(t => !t.GetProperty("kuku").GetBoolean()).ToArray();
    var kuku = catalogTrees.Single(t => t.GetProperty("kuku").GetBoolean());
    var recipes = kuku.GetProperty("projects").EnumerateArray().ToDictionary(p => p.Key());
    Check(kuku.Key("node") == 145 && recipes.Count == 31 &&
        recipes.Keys.ToHashSet().SetEquals(KnowledgeCatalog.Shared.Groups.Single(g => g.Key == 145).Members) &&
        recipes.Values.Select(p => p.Key("group")).Distinct().Count() == 6, "complete Kuku journal group");
    const uint pot = 1000083, pack = 1003034, rocket = 1003098;
    void KukuEdit(string action,uint key=0) => Change("editResearch", new { node = 145, key, action });
    var originalKuku = Doc().BlobSha256;
    Reject<InvalidDataException>(() => KukuEdit("learnOne",1002895), "non-Kuku ID");
    Reject<InvalidDataException>(() => KukuEdit("pause",pot), "no Kuku timer");
    Check(Doc().BlobSha256 == originalKuku, "invalid Kuku changes are atomic");
    KukuEdit("reset");
    var emptyKuku = Doc().BlobSha256;
    HashSet<uint> Learned() => Doc().ReadKnowledge().Where(p => recipes.ContainsKey(p.Key) && p.Value > 0)
        .Select(p => p.Key).ToHashSet();
    Check(Learned().Count == 0, "Kuku tree reset");
    KukuEdit("learnOne",rocket);
    Check(Learned().SetEquals([rocket]), "learn just the selected blueprint");
    KukuEdit("forgetOne",rocket);
    Check(Learned().Count == 0, "forget individual blueprint");
    KukuEdit("learn",rocket);
    Check(Learned().SetEquals([pot,pack,rocket]), "learn the material path");
    KukuEdit("learnBranch",pack);
    Check(Learned().SetEquals(recipes.Keys.Where(k => recipes[k].Key("group") == 1452).Append(pot)), "pack branch");
    KukuEdit("reset",pack);
    Check(Learned().SetEquals([pot]), "reset branch preserves pot");
    KukuEdit("learn");
    Check(Learned().Count == 31, "learn all Kuku entries");
    var fullKuku = Doc().BlobSha256;
    Change("undo");
    Check(Learned().SetEquals([pot]), "whole Kuku tree is one undo step");
    Change("redo");
    Check(Doc().BlobSha256 == fullKuku, "Kuku redo");
    var packed = SaveContainer.Encode(File.ReadAllBytes(path),Doc().blob);
    var reloaded = new SaveDocument(path,packed,SaveContainer.Decode(packed).Blob).ReadKnowledge();
    Check(recipes.Keys.All(k => reloaded.GetValueOrDefault(k) > 0), "Kuku save roundtrip");
    for (int i=0;i<6;i++) Change("undo");
    Check(Doc().BlobSha256 == emptyKuku, "undo six Kuku actions");
    Console.WriteLine("PASS 31 Kuku entries, six categories, single, path, branch and tree edits, undo and save roundtrip");
    Check(trees.Length >= 6 && trees.Sum(t => t.GetProperty("projects").GetArrayLength()) >= 44, "research catalog");
    foreach (var tree in trees.Where(t => t.Key("active") == 0))
    {
        s.Open(path);
        var original = Doc().BlobSha256;
        uint site = tree.Key("node");
        var rows = tree.GetProperty("projects").EnumerateArray().ToDictionary(r => r.Key());
        Reject<InvalidDataException>(() => Change("editResearch", new { node = site, key = 1, action = "learn" }), "unknown project");
        Check(Doc().BlobSha256 == original, "reject bad research atomically");
        Change("editResearch", new { node = site, key = 0, action = "reset" });
        var baseline = Doc().BlobSha256;
        uint leaf = rows.Keys.Last();
        Change("editResearch", new { node = site, key = leaf, action = "learn", clues = true });
        var learned = Doc().ReadKnowledge();
        HashSet<uint> expected = [];
        for (uint k = leaf; k != 0; k = rows[k].Key("parent"))
        {
            expected.Add(k);
            Check(rows[k].GetProperty("clues").EnumerateArray().All(c => learned.GetValueOrDefault(c.GetUInt32()) > 0), "research clues");
        }
        Check(rows.Keys.All(k => (learned.GetValueOrDefault(k) > 0) == expected.Contains(k)), "only intended research branch");
        Change("undo");
        Check(Doc().BlobSha256 == baseline, "whole branch undo");
        Change("redo");
        Change("editResearch", new { node = site, key = 0, action = "learn", clues = true });
        var encoded = SaveContainer.Encode(File.ReadAllBytes(path), Doc().blob);
        var levels = new SaveDocument(path, encoded, SaveContainer.Decode(encoded).Blob).ReadKnowledge();
        Check(rows.Keys.All(k => levels.GetValueOrDefault(k) > 0), "whole tree persisted");
        var parent = rows[leaf].Key("parent");
        Change("editResearch", new { node = site, key = parent, action = "reset" });
        var reset = Doc().ReadKnowledge();
        Check(reset.GetValueOrDefault(leaf) == 0 && reset.GetValueOrDefault(parent) == 0 &&
            reset.GetValueOrDefault(tree.Key("location")) > 0, "reset descendants but keep location");
    }
    s.Open(path);
    var before = Doc().BlobSha256;
    for (int group = 4; group <= 8; group++)
    {
        var keys = MapAction.All[group].Keys.Where(k => !DlcContent.Shared.Knowledge.Contains(k)).ToArray();
        Change("editLandmarks", new { group, keys });
        var levels = Doc().ReadKnowledge();
        Check(keys.All(k => levels.GetValueOrDefault(k) > 0), "landmark knowledge");
        if (Doc().BlobSha256 != before) Change("undo");
        Check(Doc().BlobSha256 == before, "landmark batch undo");
    }
    Console.WriteLine("PASS research paths, batch changes, clues, reset, persistence, landmarks and undo");

    // Seed an in-progress node only in this test copy. The input saves can
    // contain no active research, so protect that UI path against regressions.
    var idle = trees.FirstOrDefault(t => t.Key("active") == 0);
    if (idle.ValueKind == JsonValueKind.Object)
    {
        uint node = idle.Key("node");
        var project = idle.GetProperty("projects")[0];
        uint key = project.Key();
        var block = Doc().Layout.Blocks.Single(b => b.Name == "FactionSaveData");
        var list = SaveRecords.Read(Doc().blob, Doc().Layout, block.Name).Fields.Named("_factionNodeElementSaveDataList");
        int index = Array.FindIndex(list.ListElements, r => r.ChildFields.Named("_ownerFactionKey").Scalar(Doc().blob,"FactionNodeKey",4) == node);
        int field = list.ListElements[index].ChildFields.Named("_researchDataKey").FieldIndex;
        Change("setField", new { path = $"b{block.Index}/{list.FieldIndex}/{index}/{field}", value = project.Key("id").ToString() });
        Change("editResearch", new { node, key, action = "progress", value = 12 });
        Change("editResearch", new { node, key, action = "pause", value = true });
        var row = Read().Single(t => t.Key("node") == node);
        Check(row.Key("progress") == 12 && row.GetProperty("stopped").GetBoolean(), "active research progress and pause");
        Reject<InvalidOperationException>(() => Change("editResearch", new { node, key, action = "reset" }), "active project protected");
        Change("undo"); Change("undo"); Change("undo");
        Check(Doc().BlobSha256 == before, "active research undo");
        Console.WriteLine("PASS simulated active research, progress, pause and protection");
    }
}
static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException("FAILED: " + message);
}
static void Reject<T>(Action work, string message) where T : Exception
{
    try { work(); }
    catch (T) { return; }
    throw new InvalidOperationException("Expected rejection: " + message);
}

static string WorldFolder()
{
    for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
    {
        string path = Path.Combine(dir.FullName, "world");
        if (File.Exists(Path.Combine(path, "ground.bin"))) return path;
    }
    throw new FileNotFoundException("Tests require the project's world/ground.bin.");
}

// Decode the complete grid independently of the editor's cropped overlay.
static byte[] FogGrid(SaveDocument doc)
{
    var codes = doc.ReadMap().Fog.Codes;
    var lengths = SaveRecords.Read(doc.blob, doc.Layout, "FogSaveData").Fields.Named("_fogRLESaveData")
        .ChildFields.Named("_lengthList");
    var bits = new byte[3488 * 3488 / 8];
    int offset = 0;
    for (int i = 0; i < codes.Length; i++)
    {
        int run = doc.blob[lengths.StartOffset + 5 + i];
        bits.AsSpan(offset, run).Fill(codes[i]);
        offset += run;
    }
    Check(offset == bits.Length, "complete 3488-square fog grid");
    return bits;
}

static void ExerciseSlotStamp(string folder, string home)
{
    string dir = Directory.CreateDirectory(Path.Combine(home, "stamp")).FullName;
    string main = Path.Combine(dir, "save.save"), lobby = Path.Combine(dir, "lobby.save");
    File.Copy(Path.Combine(folder, "save.save"), main);
    var s = new Session(home, WorldFolder());
    JsonElement Description() => Json(Slot.Describe(main));
    string? GameDate() => Json(s.Summary()).GetProperty("gameDate").GetString();
    Check(Description().GetProperty("gameDate").GetString() == null &&
        !Json(s.Open(main)).GetProperty("canStamp").GetBoolean(), "standalone save has no lobby date");

    File.Copy(Path.Combine(folder, "lobby.save"), lobby);
    File.SetLastWriteTime(main, new DateTime(2001, 2, 3, 4, 5, 6));
    var before = Json(s.Open(main));
    var slot = s.Active!;
    var data = slot.Lobby!;
    var row = SaveRecords.Read(data.blob, data.Layout, "LobbySaveData").Fields.Named("_slotSaveData");
    var time = row.ChildFields.Named("_generatedTime");
    string Format(long seconds) => DateTime.UnixEpoch.AddSeconds(seconds)
        .ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
    string old = Format((long)time.Scalar(data.blob, "Ctc64", 8));
    var info = Description();
    Check(before.GetProperty("canStamp").GetBoolean() && GameDate() == old &&
        info.GetProperty("gameDate").GetString() == old && info.GetProperty("date").GetString() == "2001-02-03 04:05:06" &&
        new[] { "title", "quest", "mission" }.All(k => info.GetProperty(k).ToString() == before.GetProperty(k).ToString()),
        "slot description separates file time from the lobby wall clock");

    var stamp = Json(s.Read("slotStamp", Json(new { })));
    var path = stamp.GetProperty("path").GetString();
    var value = stamp.GetProperty("value").ToString();
    var seconds = long.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
    string updated = Format(seconds);
    Check(path == $"b0/{row.FieldIndex}/{time.FieldIndex}" && stamp.GetProperty("gameDate").GetString() == updated &&
        !slot.Dirty, "preview resolves the lobby clock without changing it");
    // A freshly created slot can already have the previewed second.
    if (updated == old)
    {
        value = (++seconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        updated = Format(seconds);
    }
    var expected = data.blob.ToArray();
    BitConverter.GetBytes(seconds).CopyTo(expected, time.StartOffset);
    var mainBytes = File.ReadAllBytes(main);
    var lobbyBytes = File.ReadAllBytes(lobby);
    void Change(string command) => s.Change(command, Json(new { revision = s.Revision, label = command, lobby = true, path, value }));
    Change("setField");
    Check(GameDate() == updated && data.blob.AsSpan().SequenceEqual(expected) && !slot.Main.IsDirty &&
        Description().GetProperty("gameDate").GetString() == old, "only the staged lobby timestamp changes");
    Change("undo");
    Check(GameDate() == old && !slot.Dirty, "undo slot timestamp");
    Change("redo");
    Check(GameDate() == updated && data.blob.AsSpan().SequenceEqual(expected), "redo slot timestamp");
    expected = ExpectedLobby(slot);
    s.Commit(null);
    Check(Description().GetProperty("gameDate").GetString() == updated && File.ReadAllBytes(main).AsSpan().SequenceEqual(mainBytes) &&
        SaveContainer.Check(lobby).Blob.AsSpan().SequenceEqual(expected), "commit timestamp preserves the main container");
    s.Commit(s.LastFolder!);
    Check(GameDate() == old && File.ReadAllBytes(lobby).AsSpan().SequenceEqual(lobbyBytes) &&
        File.ReadAllBytes(main).AsSpan().SequenceEqual(mainBytes), "restore original timestamp and both files");
    Console.WriteLine("PASS slot list metadata, standalone fallback, lobby clock, undo/redo, commit and restore");
}

static void ExerciseNewSlot(string folder, string home)
{
    string profile = Path.Combine(home, "profile");
    string Dir(int id) => Path.Combine(profile, $"slot{id}");
    string Main(int id) => Path.Combine(Dir(id), "save.save");
    string Lobby(int id) => Path.Combine(Dir(id), "lobby.save");
    (string, string) Hash(int id) => (Convert.ToHexString(SaveBackups.Hash(Main(id))), Convert.ToHexString(SaveBackups.Hash(Lobby(id))));
    Directory.CreateDirectory(Dir(100));
    Directory.CreateDirectory(Dir(101)); // Even an empty directory belongs to someone else.
    File.Copy(Path.Combine(folder, "save.save"), Main(100));
    var standalone = new Slot(Main(100), home);
    Check(standalone.FreeManualSlots().Length == 0, "standalone file cannot create a game slot");
    Reject<InvalidOperationException>(() => standalone.SaveAsNewSlot(102), "new slot without a companion");
    File.Copy(Path.Combine(folder, "lobby.save"), Lobby(100));
    var source = new Slot(Main(100), home);
    var original = Hash(100);
    Check(source.FreeManualSlots().SequenceEqual(Enumerable.Range(102, 7)), "only unused manual slots are offered");
    Reject<ArgumentOutOfRangeException>(() => source.SaveAsNewSlot(0), "automatic slot");
    Reject<ArgumentOutOfRangeException>(() => source.SaveAsNewSlot(109), "past last manual slot");
    Reject<IOException>(() => source.SaveAsNewSlot(100), "occupied source slot");
    Reject<IOException>(() => source.SaveAsNewSlot(101), "occupied empty slot");
    File.WriteAllText(Dir(102), "reserved");
    Reject<IOException>(() => source.SaveAsNewSlot(102), "target occupied after listing");

    uint key = Enumerable.Range(1, 100_000).Select(k => (uint)k).First(k => ItemRules.CanAdd(k) &&
        ItemRules.Stack(k) >= 5 && source.Main.Items.All(i => i.Key != k));
    source.Main.AddItems([key], 1);
    ulong number = source.Main.Items.Single(i => i.Key == key).Number;
    var lobby = source.Lobby!;
    var slot = SaveRecords.Read(lobby.blob, lobby.Layout, "LobbySaveData").Fields.Named("_slotSaveData");
    string Field(string name) => $"b0/{slot.FieldIndex}/{slot.ChildFields.Named(name).FieldIndex}";
    Explorer.Set(lobby, Field("_customDisplayName"), "新槽测试");
    Explorer.Set(lobby, Field("_generatedTime"), "1000000000");
    var staged = (source.Main.BlobSha256, lobby.BlobSha256);
    long LocalSeconds() => (DateTime.Now.Ticks - DateTime.UnixEpoch.Ticks) / TimeSpan.TicksPerSecond;
    long start = LocalSeconds();
    string created = source.SaveAsNewSlot(108);
    long end = LocalSeconds();
    Check(created == Main(108) && source.FreeManualSlots().SequenceEqual(Enumerable.Range(103, 5)),
        "selected manual slot is published beside its source");
    var copy = new Slot(created, home);
    var saved = copy.Lobby!;
    var fields = SaveRecords.Read(saved.blob, saved.Layout, "LobbySaveData").Fields;
    var row = fields.Named("_slotSaveData").ChildFields;
    long stamp = (long)row.Named("_generatedTime").Scalar(saved.blob, "Ctc64", 8);
    Check(stamp >= start && stamp <= end && row.Named("_customDisplayName").Text(saved.blob) == "新槽测试" &&
        copy.Main.BlobSha256 == staged.Item1 && fields.Named("_generateNo").Scalar(saved.blob, "int64", 8) == number,
        "new slot receives both pending edits, a fresh lobby date and the allocated serial");
    var published = Hash(108);
    Reject<IOException>(() => source.SaveAsNewSlot(108), "cannot overwrite a published pair");
    Check(Hash(108) == published && Hash(100) == original && source.Dirty &&
        (source.Main.BlobSha256, lobby.BlobSha256) == staged && !Directory.EnumerateFileSystemEntries(Dir(101)).Any() &&
        File.ReadAllText(Dir(102)) == "reserved" && Directory.EnumerateFileSystemEntries(profile).Count() == 4,
        "save as leaves source, pending edits and all occupied paths intact, without staging debris");
    Console.WriteLine("PASS new manual slot selection, serial, lobby metadata and no-overwrite checks");
}

static void Exercise(string folder, string home)
{
    string Main(string dir) => Path.Combine(dir, "save.save");
    string Lobby(string dir) => Path.Combine(dir, "lobby.save");
    string Hash(string dir) => Convert.ToHexString(SaveBackups.Hash(Main(dir))) + Convert.ToHexString(SaveBackups.Hash(Lobby(dir)));
    string original = Hash(folder);
    string world = WorldFolder();
    var s = new Session(home, world);
    s.Open(Main(folder));
    var doc = s.Active!.Main;
    JsonElement Read(string op, object? args = null) => Json(s.Read(op, Json(args ?? new { })));
    void Change(string op, object? args = null)
    {
        var a = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
        a["revision"] = s.Revision;
        a["label"] = op;
        s.Change(op, Json(a));
    }
    JsonElement Field(string path, string name, bool lobby = false) =>
        Read("browse", new { path, lobby, page = 0, query = name }).GetProperty("rows").EnumerateArray()
            .Single(row => row.GetProperty("name").GetString() == name);
    int Index(Func<InventoryItem, bool> test) => Enumerable.Range(0, doc.Items.Count).First(i => test(doc.Items[i]));
    int stack = Index(i => i.Source == ItemSource.Inventory && i.Bag == 2 && ItemRules.Stack(i.Key) > 1 && i.Quantity > 1);
    ulong qty = doc.Items[stack].Quantity - 1;
    string path = Read("itemPath", new { index = stack }).GetString()!;
    string before = doc.BlobSha256;
    int old = s.Revision;
    Change("quantity", new { index = stack, value = qty });
    Check(doc.Items[stack].Quantity == qty && s.Active.Dirty, "quantity");
    Reject<InvalidOperationException>(() => s.Change("undo", Json(new { revision = old })), "stale revision");
    Change("undo");
    Check(!s.Active.Dirty && doc.BlobSha256 == before, "undo restores raw bytes");
    Change("redo");
    var count = Field(path, "_stackCount");
    Check(count.GetProperty("value").GetString() == qty.ToString(), "redo and nested field path");
    Change("setField", new { path = count.GetProperty("path"), value = (qty + 2).ToString() });
    Check(doc.Items[stack].Quantity == qty + 2, "generic scalar write");
    int gear = Index(i => i.Source == ItemSource.Equipment && i.MaxEnchant > 0 && i.EnchantLevel != null);
    int enchant = doc.Items[gear].EnchantLevel == 1 ? 2 : 1;
    Change("enchant", new { index = gear, value = enchant });
    Check(doc.Items[gear].EnchantLevel == enchant, "equipment level");

    // Model an unexpanded bag in memory. The expansion field may be absent entirely.
    string bagPath = string.Join('/', path.Split('/').Take(3));
    var bag = System.Text.Json.Nodes.JsonNode.Parse(Read("tree", new { path = bagPath }).GetString()!)!.AsObject();
    Check(bag["_inventoryKey"]!.GetValue<string>() == "2", "backpack record");
    string beforeCapacity = doc.BlobSha256;
    bag.Remove("_varyExpandSlotCount");
    bag["_itemList"]!.AsArray().Clear();
    Change("setTree", new { path = bagPath, value = bag.ToJsonString() });
    Check(doc.BagSpace() == (0m, 50) && Json(s.Summary()).GetProperty("capacityMin").GetInt32() == 50,
        "unexpanded empty backpack");
    Change("capacity", new { value = 51 });
    Check(doc.BagSpace().Total == 51, "insert missing expansion field");
    Change("capacity", new { value = 50 });
    Check(doc.BagSpace().Total == 50, "shrink to base capacity");
    Change("undo");
    Change("undo");
    Change("undo");
    Check(doc.BlobSha256 == beforeCapacity, "undo temporary unexpanded backpack");

    var originalBag = doc.BagSpace();
    var originalStorage = doc.BagSpace(8);
    string originalItems = Read("inventory").GetRawText();
    int minimum = Json(s.Summary()).GetProperty("capacityMin").GetInt32();
    int capacityRevision = s.Revision;
    Reject<ArgumentOutOfRangeException>(() => Change("capacity", new { value = 49 }), "below base");
    Reject<ArgumentOutOfRangeException>(() => Change("capacity", new { value = 241 }), "above maximum");
    Reject<ArgumentOutOfRangeException>(() => Change("capacity", new { value = 150.5 }), "fractional capacity");
    if (originalBag.Used > 50)
        Reject<InvalidOperationException>(() => Change("capacity", new { value = originalBag.Used - 1 }), "below usage");
    if (minimum > 50)
        Reject<InvalidOperationException>(() => Change("capacity", new { value = Math.Min(240, minimum - 1) }), "occupied slot lost");
    Check(s.Revision == capacityRevision && doc.BlobSha256 == beforeCapacity, "capacity rejections are atomic");
    // Sparse legacy inventories may contain occupied slot numbers beyond the
    // capacity limit. In that case even 240 must be rejected without moving items.
    if (minimum <= 240)
    {
        Change("capacity", new { value = minimum });
        Check(doc.BagSpace() == (originalBag.Used, minimum) && Read("inventory").GetRawText() == originalItems,
            "exact safe minimum preserves all items and slots");
        string atMinimum = doc.BlobSha256;
        Change("capacity", new { value = 240 });
        Check(Json(s.Summary()).GetProperty("capacity").GetInt32() == 240 && doc.BagSpace() == (originalBag.Used, 240) &&
            Field(bagPath, "_varyExpandSlotCount").GetProperty("value").GetString() == "190", "expansion stored above base");
        string afterResize = doc.BlobSha256;
        if (minimum < 240)
        {
            Change("undo");
            Check(doc.BlobSha256 == atMinimum && doc.BagSpace().Total == minimum, "undo backpack expansion");
            Change("redo");
        }
        Check(doc.BlobSha256 == afterResize && doc.BagSpace().Total == 240 && doc.BagSpace(8) == originalStorage &&
            Read("inventory").GetRawText() == originalItems, "redo expansion preserves storage and items");
    }
    else
    {
        Check(doc.BagSpace() == originalBag && Read("inventory").GetRawText() == originalItems,
            "oversized slot numbers survive rejected capacity changes");
    }
    string expanded = doc.BlobSha256;
    int total = minimum <= 240 ? 240 : originalBag.Total;
    Console.WriteLine($"PASS backpack capacity, missing field, limits, safe minimum {minimum} and undo/redo");

    var counter = doc.GeneratedNumber()!.Value;
    uint key = Enumerable.Range(1, 100_000).Select(k => (uint)k).First(k => ItemRules.CanAdd(k) &&
        ItemRules.Stack(k) is >= 5 and <= 100 && doc.Items.All(i => i.Key != k));
    // One item record can occupy many visible slots, beyond the last physical row.
    Change("add", new { key, value = (ulong)(total - originalBag.Used) * ItemRules.Stack(key) });
    Check(doc.BagSpace() == (total, total) && Json(s.Summary()).GetProperty("capacityMin").GetInt32() == Math.Max(minimum, total),
        "new capacity is usable and counts every stack");
    Reject<InvalidOperationException>(() => Change("capacity", new { value = total - 1 }), "shrink below stacked usage");
    int filledStack = Index(i => i.Bag == 2 && i.Key == key);
    Reject<InvalidOperationException>(() => Change("quantity", new { index = filledStack, value = doc.Items[filledStack].Quantity + 1 }),
        "stack edit above adjusted capacity");
    Change("undo");
    Check(doc.BlobSha256 == expanded, "undo fill expanded backpack");
    Change("add", new { key, value = 1 });
    var added = doc.Items.Single(i => i.Key == key);
    Check(added.Bag == 2 && added.Quantity == 1 && added.Number > counter, "new item and serial");
    Console.WriteLine("PASS inventory, undo/redo, revision check and main explorer");

    // Use the same item in both bags. Every other row should survive storage edits,
    // even though record offsets and indices can shift when a row is inserted.
    bool Stored(InventoryItem i) => i.Source == ItemSource.Inventory && i.Bag == 8 && i.Key == key;
    string OtherItems(SaveDocument d) => Json(d.Items.Where(i => !Stored(i)).Select(i => new
    {
        i.Source, i.Bag, i.Slot, i.Number, i.Key, i.Quantity, i.EnchantLevel, i.Endurance, i.Sharpness,
        i.StoreKey, i.OwnerNumber, i.Sockets.Unlocked, gems = i.Sockets.Slots.Select(g => g.Key)
    })).GetRawText();
    string otherItems = OtherItems(doc);
    var storage = doc.BagSpace(8);
    var backpack = doc.BagSpace();
    ulong limit = ItemRules.Stack(key);
    ulong full = (ulong)(storage.Total - storage.Used) * limit;
    string beforeStorage = doc.BlobSha256;
    uint gearKey = Enumerable.Range(1, 100_000).Select(k => (uint)k).First(k => ItemRules.CanAdd(k) &&
        ItemRules.Stack(k) == 1 && ItemRules.Enchant(k) > 0 && doc.Items.All(i => i.Key != k));
    Change("add", new { bag = 8, key = gearKey, value = 1 });
    Change("enchant", new { index = Index(i => i.Key == gearKey), value = 1 });
    Change("quantity", new { index = Index(i => i.Key == gearKey), value = 2 });
    var copies = doc.Items.Where(i => i.Key == gearKey).ToArray();
    Check(copies.Length == 2 && copies.All(i => i.Bag == 8 && i.Quantity == 1 && i.EnchantLevel == 1) &&
        copies[0].Slot != copies[1].Slot && copies[0].Number != copies[1].Number, "storage equipment copies");
    Change("undo");
    Change("undo");
    Change("undo");
    Check(doc.BlobSha256 == beforeStorage, "undo storage equipment edits");
    Change("add", new { bag = 8, key, value = 2 });
    var stored = doc.Items.Single(Stored);
    Check(stored.Quantity == 2 && stored.Number > added.Number &&
        doc.Items.Count(i => i.Bag == 8 && i.Slot == stored.Slot) == 1, "storage row, slot and serial");
    string afterStorage = doc.BlobSha256;
    Change("undo");
    Check(doc.BlobSha256 == beforeStorage && !doc.Items.Any(Stored), "undo storage insert");
    Change("redo");
    Check(doc.BlobSha256 == afterStorage, "redo storage insert");
    Change("add", new { bag = 8, key, value = 1 });
    Check(doc.Items.Single(Stored).Quantity == 3 && OtherItems(doc) == otherItems, "stack only in storage");
    Change("add", new { bag = 2, key, value = 1 });
    Check(doc.Items.Single(Stored).Quantity == 3 && doc.Items.Single(i => i.Bag == 2 && i.Key == key).Quantity == 2,
        "stack only in backpack");
    Change("undo");
    int storageIndex = Index(Stored);
    Change("quantity", new { index = storageIndex, value = full });
    Check(Json(s.Summary()).GetProperty("storageUsed").GetDecimal() == storage.Total &&
        doc.BagSpace() == backpack, "exact storage capacity");
    int fullRevision = s.Revision;
    string fullHash = doc.BlobSha256;
    Reject<InvalidOperationException>(() => Change("add", new { bag = 8, key, value = 1 }), "storage add overflow");
    Reject<InvalidOperationException>(() => Change("quantity", new { index = storageIndex, value = full + 1 }), "storage quantity overflow");
    Reject<ArgumentOutOfRangeException>(() => Change("add", new { bag = 5, key, value = 1 }), "unsupported bag");
    Check(s.Revision == fullRevision && doc.BlobSha256 == fullHash, "rejected storage edits leave save intact");
    Change("quantity", new { index = storageIndex, value = limit + 1 });
    Check(doc.Items.Single(Stored).Quantity == limit + 1 && doc.BagSpace(8).Used == storage.Used + 2,
        "storage quantity spans two slots");
    Change("delete", new { index = storageIndex });
    Check(!doc.Items.Any(Stored) && doc.BagSpace(8) == storage && OtherItems(doc) == otherItems, "delete only from storage");
    Change("undo");
    Check(doc.Items.Single(Stored).Number == stored.Number, "undo storage deletion");
    Console.WriteLine("PASS personal storage, bag isolation, slot limits and undo/redo");

    var journal = Journal.Read(doc);
    // Validate a complete record through the same JSON / bridge path as the editor.
    string blockPath = "b" + doc.Layout.Blocks.Single(b=>b.Name=="CharacterStatusSaveData").Index;
    var stats = System.Text.Json.Nodes.JsonNode.Parse(Read("tree",new{path=blockPath}).GetString()!)!.AsObject();
    var hp = stats["_currentHp"]!.GetValue<string>();
    stats["_currentHp"] = hp=="500" ? "501" : "500";
    Change("setTree",new{path=blockPath,value=stats.ToJsonString()});
    Check(Field(blockPath,"_currentHp").GetProperty("value").GetString()!=hp,"structured edit");
    Change("undo");
    Check(Field(blockPath,"_currentHp").GetProperty("value").GetString()==hp,"structured undo");
    foreach (var (kind, table) in new[] { ("quest", journal.quests), ("mission", journal.missions), ("stage", journal.stages) })
    {
        uint id = table.First(p => p.Value is 2 or 5).Key;
        int state = table[id] == 2 ? 5 : 2;
        string row = Read("questPath", new { kind, key = id }).GetString()!;
        Change("quest", new { kind, key = id, value = state });
        Check(Field(row, "_state").GetProperty("value").GetString() == state.ToString(), kind);
    }
    var map = doc.ReadMap();
    var (group, scene) = MapAction.All.SelectMany((a, n) => a.Scenes.Where(id => a.Mode == "icons" &&
        a.SceneRoots == null && !map.Discoveries.ContainsKey(id)).Select(id => (n, id))).First();
    Change("marker", new { group, scene });
    Check(doc.ReadMap().Discoveries.ContainsKey(scene), "discover scene");
    Change("unmark", new { scene });
    Check(!doc.ReadMap().Discoveries.ContainsKey(scene), "remove scene");
    Change("reveal");
    Check(doc.ReadMap().Fog.Full, "fog");
    if(Fog.Overlay(doc) is { } clear)
    {
        Change("paint", new {x=-10550, z=-4370, radius=250, reveal=false});
        Check(Fog.Overlay(doc)!=clear && !doc.ReadMap().Fog.Full, "restore fog locally");
        Change("paint", new {x=-10550, z=-4370, radius=250, reveal=true});
        Check(Fog.Overlay(doc)==clear && doc.ReadMap().Fog.Full,"clear same area");
    }
    uint nexus = MapAction.All[21].Keys.First(k=>!map.Knowledge.ContainsKey(k));
    Change("marker",new {group=21, key=nexus,scene=""});
    Check(doc.ReadKnowledge()[nexus]==1,"learn travel");
    Change("forgetMap",new {key=nexus});
    Check(doc.ReadKnowledge()[nexus]==0,"forget travel");

    // One brush stroke is an XOR mask plus optional mapped travel points. Include
    // all four corners, neighboring bytes and an asymmetric interior run.
    var mask = new byte[1200 * 1200 / 8];
    var expectedGrid = FogGrid(doc);
    string clearOverlay = Fog.Overlay(doc) ?? throw new InvalidDataException("Need local fog support.");
    var expectedCrop = Convert.FromBase64String(clearOverlay);
    void Toggle(byte[] bytes, int width, int x, int y) => bytes[(y * width + x) / 8] ^= (byte)(1 << (x % 8));
    foreach (var (x, y) in new[] { (0,0), (1199,0), (0,1199), (1199,1199), (7,1), (8,1), (303,987), (304,987), (305,987) })
    {
        Toggle(mask, 1200, x, y);
        Toggle(expectedGrid, 3488, 1003 + x, 1212 + y);
        Toggle(expectedCrop, 1224, 11 + x, 12 + y);
    }
    string toggle = Convert.ToBase64String(mask);
    string painted = Convert.ToBase64String(expectedCrop);
    var mapped = JsonSerializer.Deserialize<Dictionary<string, uint>>(
        File.ReadAllBytes(Path.Combine(world, "..", "catalog", "nexus.json")))!.Values.ToHashSet();
    var known = doc.ReadKnowledge();
    var travel = MapAction.All[21].Keys.Where(mapped.Contains).Distinct()
        .OrderBy(k => known.GetValueOrDefault(k)).Take(2).ToArray();
    // Late-game copies may already have every mapped point unlocked.
    foreach (var keyToReset in travel.Where(k => known.GetValueOrDefault(k) > 0))
        Change("forgetMap", new { key = keyToReset });
    var beforeTravel = doc.ReadKnowledge();
    var levels = beforeTravel.ToDictionary();
    Check(travel.Length == 2 && travel.All(k => levels.GetValueOrDefault(k) == 0), "need two undiscovered mapped travel points");
    foreach (uint k in travel) levels[k] = 1;
    bool ExpectedTravel(SaveDocument d) => d.ReadKnowledge().OrderBy(p => p.Key).SequenceEqual(levels.OrderBy(p => p.Key));
    void CheckBrush(SaveDocument d) => Check(Fog.Overlay(d) == painted && FogGrid(d).AsSpan().SequenceEqual(expectedGrid) &&
        ExpectedTravel(d), "mask matches full grid and overlay, only selected travel points activated");
    string beforeBrush = doc.BlobSha256;
    int brushRevision = s.Revision;
    foreach (string bad in new[] { "AA==", new string('!', toggle.Length), Convert.ToBase64String(new byte[mask.Length - 1]),
        Convert.ToBase64String(new byte[mask.Length + 1]) })
        Reject<InvalidDataException>(() => Change("fogEdit", new { toggle = bad, travel }), "invalid mask with valid travel");
    Reject<InvalidDataException>(() => Change("fogEdit", new { toggle, travel = new[] { travel[0], uint.MaxValue } }),
        "unknown travel key with valid mask");
    Reject<InvalidDataException>(() => Change("fogEdit", new { toggle, travel = new[] { travel[0], travel[0] } }),
        "duplicate travel key");
    Check(doc.BlobSha256 == beforeBrush && s.Revision == brushRevision, "rejected brush edits are atomic");
    Change("fogEdit", new { toggle, travel = Array.Empty<uint>() });
    Check(Fog.Overlay(doc) == painted && doc.ReadKnowledge().OrderBy(p => p.Key).SequenceEqual(beforeTravel.OrderBy(p => p.Key)),
        "brush without travel preserves all knowledge");
    Change("undo");
    Change("fogEdit", new { toggle = Convert.ToBase64String(new byte[mask.Length]), travel });
    Check(ExpectedTravel(doc) && doc.ReadMap().Fog.Full && Fog.Overlay(doc) == clearOverlay, "travel on already visible path");
    Change("undo");
    Check(doc.BlobSha256 == beforeBrush, "undo travel-only brush");
    Change("fogEdit", new { toggle, travel });
    CheckBrush(doc);
    string afterBrush = doc.BlobSha256;
    Change("undo");
    Check(doc.BlobSha256 == beforeBrush, "one undo restores both fog and travel");
    Change("redo");
    Check(doc.BlobSha256 == afterBrush, "one redo restores both fog and travel");
    Change("fogEdit", new { toggle, travel = Array.Empty<uint>() });
    Check(doc.ReadMap().Fog.Full && Fog.Overlay(doc) == clearOverlay && ExpectedTravel(doc), "repeat mask restores visibility");
    Change("undo");
    Check(doc.BlobSha256 == afterBrush, "undo mask without travel");
    var inverse = expectedGrid.ToArray();
    for (int y = 0; y < 1200; y++)
        for (int x = 0; x < 1200; x++) Toggle(inverse, 3488, 1003 + x, 1212 + y);
    var entireMask = Convert.ToBase64String(Enumerable.Repeat(byte.MaxValue, mask.Length).ToArray());
    Change("fogEdit", new { toggle = entireMask, travel = Array.Empty<uint>() });
    Check(FogGrid(doc).AsSpan().SequenceEqual(inverse) && ExpectedTravel(doc), "invert visible and hidden cells inside map only");
    Change("undo");
    Check(doc.BlobSha256 == afterBrush, "undo full mask inversion");
    Console.WriteLine("PASS fog mask, corners, travel on/off, atomic rejection and combined undo/redo");

    float[] xyz = [-4532.25f, 405.5f, 782.75f];
    Change("destination", new { xyz });
    Check(Read("map").GetProperty("destination").Deserialize<float[]>()!.SequenceEqual(xyz), "destination");
    Console.WriteLine("PASS quests, missions, stages, discovery, removal, fog and destination");

    // Independent samples from the shipped surface tiles: edge, seam, cell midpoint and fractional position.
    float GroundY(float x, float z) => Read("ground", new { x, z }).GetProperty("y").GetSingle();
    string beforeMove = doc.BlobSha256;
    string untouchedLobby = s.Active.Lobby!.BlobSha256;
    int moveRevision = s.Revision;
    Check(GroundY(-13550, 4300) == 975.75f && GroundY(-13040, 3790) == 1116.925f, "ground at edge and four-tile seam");
    var target = new { x = -8500f, z = -3620f };
    var waypoint = new { x = -10556.794f, z = -3815.74f };
    float[] position = [target.x, GroundY(target.x, target.z), target.z];
    float[] destination = [waypoint.x, GroundY(waypoint.x, waypoint.z), waypoint.z];
    Check(position[1] == 517.275f && Math.Abs(destination[1] - 634.71246f) < 0.001f, "bilinear terrain height");
    Check(Read("map").GetProperty("canMovePlayer").GetBoolean(), "editable player position");
    Reject<InvalidDataException>(() => Read("ground", new { x = "bad", z = 0 }), "invalid coordinate type");
    Reject<InvalidDataException>(() => Change("player", new { xyz }), "player requires surface coordinates");
    foreach (var (x, z) in new[] { (-3000,-5000), (-13551,0), (-1550,0), (-8000,4301), (-8000,-7700) })
    {
        Reject<InvalidDataException>(() => Read("ground", new { x, z }), "water or outside surface");
        Reject<InvalidDataException>(() => Change("player", new { x, z }), "invalid player position");
        Reject<InvalidDataException>(() => Change("destination", new { x, z }), "invalid auto destination");
    }
    Check(doc.BlobSha256 == beforeMove && s.Revision == moveRevision, "ground previews and rejections are read-only");

    // A valid float3 in another scene cannot use this world's surface data.
    string transformPath = "b" + doc.Layout.Blocks.Single(b => b.Name == "TransformSaveData").Index;
    var otherScene = System.Text.Json.Nodes.JsonNode.Parse(Read("tree", new { path = transformPath }).GetString()!)!.AsObject();
    var scenes = otherScene["_fieldSaveDataList"]!.AsArray();
    string foreignKey = Enumerable.Range(2, 100).Select(n => n.ToString()).First(k => scenes.All(a => a!["_fieldInfoKey"]?.GetValue<string>() != k));
    scenes.Single(a => a!["_fieldInfoKey"]?.GetValue<string>() == "1")!["_fieldInfoKey"] = foreignKey;
    otherScene["_lastfieldInfoKey"] = foreignKey;
    Change("setTree", new { path = transformPath, value = otherScene.ToJsonString() });
    var disabled = Read("map");
    Check(!disabled.GetProperty("canMovePlayer").GetBoolean() && disabled.GetProperty("player").GetArrayLength() == 3,
        "non-main scene position is read-only");
    Reject<InvalidOperationException>(() => Change("player", target), "player outside main world");
    Change("undo");
    Check(doc.BlobSha256 == beforeMove, "restore main scene");

    // Only the active field's float3 may change. Check the whole save including other positions, rotation and items.
    var transform = SaveRecords.Read(doc.blob, doc.Layout, "TransformSaveData").Fields;
    ulong FieldKey(SaveField f) => f.Present ? f.Scalar(doc.blob, f.TypeName, f.MetaSize) : 0;
    ulong active = FieldKey(transform.Named("_lastfieldInfoKey"));
    var location = transform.Named("_fieldSaveDataList").ListElements
        .Single(row => FieldKey(row.ChildFields.Named("_fieldInfoKey")) == active).ChildFields.Named("_position");
    var trace = SaveRecords.Read(doc.blob, doc.Layout, "ContentsMiscSaveData").Fields.Named("_savedTraceSelfDestinationData");
    var expected = doc.blob.ToArray();
    void ExpectVector(SaveField field, float[] vector)
    {
        Check(field.Present && field.EndOffset - field.StartOffset == 12, "stored float3");
        Buffer.BlockCopy(vector, 0, expected, field.StartOffset, 12);
        Check(doc.blob.AsSpan().SequenceEqual(expected) && s.Active.Lobby!.BlobSha256 == untouchedLobby,
            "only selected coordinates changed");
    }
    bool Matches(JsonElement view, float[] point, float[] marker) =>
        view.GetProperty("player").Deserialize<float[]>()!.SequenceEqual(point) &&
        view.GetProperty("destination").Deserialize<float[]>()!.SequenceEqual(marker);
    Change("player", new { target.x, target.z, y = -9999f }); // Caller-supplied altitude must not win.
    ExpectVector(location, position);
    Check(Matches(Read("map"), position, xyz), "move keeps manual destination");
    Change("undo");
    Check(doc.BlobSha256 == beforeMove, "undo player position");
    Change("redo");
    Check(doc.blob.AsSpan().SequenceEqual(expected), "redo player position");
    Change("destination", waypoint);
    ExpectVector(trace, destination);
    Check(Matches(Read("map"), position, destination), "auto destination keeps player position");
    Change("undo");
    Check(Matches(Read("map"), position, xyz), "undo auto destination");
    Change("redo");
    Check(doc.blob.AsSpan().SequenceEqual(expected), "redo auto destination");
    Console.WriteLine("PASS terrain interpolation, water and bounds, player position and automatic destination");

    string slot = Field("b0", "_slotSaveData", true).GetProperty("path").GetString()!;
    var title = Field(slot, "_customDisplayName", true).GetProperty("path");
    string lobbyBefore = s.Active.Lobby!.BlobSha256;
    Change("setField", new { lobby = true, path = title, value = "测试用存档" });
    Change("undo");
    Check(s.Active.Lobby.BlobSha256 == lobbyBefore, "undo lobby");
    Change("redo");
    Check(Json(s.Summary()).GetProperty("title").GetString() == "测试用存档", "lobby title");
    var exportedSession = new Session(home, world);
    exportedSession.Open(Main((string)s.Export(home)));
    var export = exportedSession.Active!;
    Check(Matches(Json(exportedSession.Read("map", Json(new { }))), position, destination), "reopen both positions");
    CheckBrush(export.Main);
    ulong savedSerial = SaveRecords.Read(export.Lobby!.blob, export.Lobby.Layout, "LobbySaveData")
        .Fields.Named("_generateNo").Scalar(export.Lobby.blob, "int64", 8);
    Check(export.Main.BlobSha256 == doc.BlobSha256 && savedSerial == stored.Number && Hash(folder) == original, "export pair");
    Check(export.Main.BagSpace() == backpack && backpack.Total == total, "reopen expanded backpack");
    var reopened = export.Main.Items.Single(Stored);
    Check(reopened.Quantity == limit + 1 && reopened.Number == stored.Number && reopened.Slot == stored.Slot &&
        OtherItems(export.Main) == otherItems, "reopen storage and preserve all other items");
    s.Commit(null);
    string backup = s.LastFolder!;
    string changed = Hash(folder);
    Check(changed != original && Hash(backup) == original && !s.Active!.Dirty &&
        s.Active.Main.BlobSha256 == export.Main.BlobSha256 && s.Active.Lobby!.BlobSha256 == export.Lobby.BlobSha256, "commit pair");
    var savedHistory = Json(s.Summary()).GetProperty("history");
    int last = savedHistory.GetArrayLength() - 1;
    Check(last >= 0 && savedHistory[last].GetProperty("enabled").GetBoolean(), "commit retains history");
    Change("historyToggle", new { index = last, enabled = false });
    Check(s.Active!.Dirty && s.Active.Main.BlobSha256 == export.Main.BlobSha256 &&
        s.Active.Lobby!.BlobSha256 != export.Lobby.BlobSha256 && Hash(folder) == changed, "toggle committed title in memory");
    Change("historyToggle", new { index = last, enabled = true });
    Check(!s.Active!.Dirty && s.Active.Main.BlobSha256 == export.Main.BlobSha256 &&
        s.Active.Lobby!.BlobSha256 == export.Lobby.BlobSha256, "restore committed pair including generated serial");
    s.Commit(backup);
    Check(Json(s.Summary()).GetProperty("history").GetArrayLength() == 0, "restoring a backup clears old commands");
    Check(Hash(folder) == original && Hash(s.LastFolder!) == changed, "restore and backup both files");
    foreach (var file in new[] { Main(folder), Lobby(folder) })
    {
        var bytes = File.ReadAllBytes(file);
        File.WriteAllBytes(file, [.. bytes, 0]);
        string stale = Hash(folder);
        Reject<IOException>(() => s.Commit(null), "changed file");
        Check(Hash(folder) == stale, "rejected stale commit must not write");
        File.WriteAllBytes(file, bytes);
    }
    Console.WriteLine("PASS lobby edits and serial, export, backup, restore and stale pair protection");
}

static void ExerciseLanguages(string folder, string home)
{
    var session = new Session(home, WorldFolder());
    session.Open(Path.Combine(folder, "save.save"));
    var doc = session.Active!.Main;
    string hash = doc.BlobSha256;
    int revision = session.Revision;
    JsonElement InventoryBlock() => Json(Explorer.Browse(doc, "", "", 0)).GetProperty("rows")
        .EnumerateArray().Single(r => r.GetProperty("type").GetString() == "InventorySaveData");
    bool previous = Lang.English;
    try
    {
        Lang.English = false;
        var zh = InventoryBlock();
        Lang.English = true;
        var en = InventoryBlock();
        Check(en.GetProperty("name").GetString() == "Inventory" && zh.GetProperty("name").GetString() == "背包" &&
            en.GetProperty("path").GetString() == zh.GetProperty("path").GetString(), "language-neutral field paths");
        Check(Language.Title.Contains("Save Editor"), "English window title");
        try { session.Read("unknown", Json(new { })); throw new Exception("Expected error"); }
        catch (InvalidOperationException e) { Check(e.Message == "Unknown command.", "localized validation"); }
        Lang.English = false;
        Check(InventoryBlock().GetRawText() == zh.GetRawText() && doc.BlobSha256 == hash && session.Revision == revision &&
            !session.Active.Dirty, "language switch preserves the document");
        Console.WriteLine("PASS Chinese/English field names, stable paths, errors and unchanged save");
    }
    finally { Lang.English = previous; }
}

static void ExerciseCustomization(string folder, string home)
{
    string world = WorldFolder();
    string catalog = Directory.CreateDirectory(Path.Combine(home, "catalog")).FullName;
    foreach (var file in new[] { "items.json", "item-layouts.json" })
        File.Copy(Path.Combine(world, "..", "catalog", file), Path.Combine(catalog, file));
    var festival = new Session(home, world);
    festival.Open(Path.Combine(folder, "save.save"));
    var addable = Json(festival.Read("config", Json(new { }))).GetProperty("addable").EnumerateArray().Select(x => x.GetUInt32()).ToHashSet();
    foreach (uint id in addable.Where(ItemRules.WinterFurniture))
    {
        var hash = festival.Active!.Main.BlobSha256;
        festival.Change("add", Json(new { revision = festival.Revision, key = id, value = 1, bag = 8 }));
        var doc = festival.Active.Main;
        var bytes = SaveContainer.Encode(File.ReadAllBytes(doc.SourcePath),doc.blob);
        var loaded = new SaveDocument(doc.SourcePath,bytes,SaveContainer.Decode(bytes).Blob);
        Check(loaded.Items.Any(i => i.Key == id && i.Bag == 8) && ItemRules.Stack(id) == 50, "winter furniture");
        festival.Change("undo", Json(new { revision = festival.Revision }));
        Check(festival.Active.Main.BlobSha256 == hash, "winter furniture undo");
    }
    Console.WriteLine($"PASS {addable.Count(ItemRules.WinterFurniture)} winter furniture items and storage roundtrip");
    var session = new Session(home, world);
    session.Open(Path.Combine(folder, "save.save"));
    SaveDocument Main() => session.Active!.Main;
    JsonElement History() => Json(session.Summary()).GetProperty("history");
    int Index(ulong number, ItemSource source = ItemSource.Inventory) =>
        Enumerable.Range(0, Main().Items.Count).Single(i => Main().Items[i].Source == source && Main().Items[i].Number == number);
    InventoryItem Item(ulong number, ItemSource source = ItemSource.Inventory) => Main().Items[Index(number, source)];
    void Change(string op, object? args = null)
    {
        var input = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
        input["revision"] = session.Revision;
        input["label"] = op;
        session.Change(op, Json(input));
    }
    void Commit(string op, object args)
    {
        string before = Main().BlobSha256;
        int count = History().GetArrayLength();
        Change(op, args);
        string after = Main().BlobSha256;
        Check(after != before && History().GetArrayLength() == count + 1, "custom equipment is a single edit");
        Change("undo");
        Check(Main().BlobSha256 == before, "undo all equipment fields together");
        Change("redo");
        Check(Main().BlobSha256 == after, "restore all equipment fields and item numbers together");
    }
    void Bad(string op, object args, bool malformed = false)
    {
        var before = (session.Revision, Main().BlobSha256, History().GetRawText());
        if (malformed) Reject<InvalidDataException>(() => Change(op, args), "malformed equipment " + Json(args));
        else Reject<InvalidOperationException>(() => Change(op, args), "invalid equipment " + Json(args));
        Check(before == (session.Revision, Main().BlobSha256, History().GetRawText()), "invalid attributes remain atomic");
    }

    // 2.07.01 equipment and its matching Abyss Gear.
    const uint armour = 9102, axe = 12600, fire = 1001424, combo = 1001067;
    var offer = (uint[])session.Read("gemKeys", Json(new { key = armour }));
    Check(offer.Contains(fire) && !offer.Contains(combo) && !offer.Contains(axe), "offer only compatible Abyss Gear");
    ulong first = Main().GeneratedNumber()!.Value + 1;
    Bad("add", new { bag = 2, key = armour, value = 1, attributes = new { unlocked = 1, gems = new[] { combo } } });
    var attributes = new { enchant = 2, endurance = 56, sharpness = 40, locked = true, unlocked = 2, gems = new uint[] { fire, 0 } };
    Commit("add", new { bag = 8, key = armour, value = 2, attributes });
    foreach (var i in new[] { Item(first), Item(first + 1) })
        Check(i.Bag == 8 && i.Key == armour && i.Quantity == 1 && i.EnchantLevel == 2 && i.Endurance == 56 && i.Sharpness == 40 && i.Locked &&
            i.Sockets.Unlocked == 2 && i.Sockets.Slots[0] is { Key: fire, HasGem: true, Endurance: ushort.MaxValue } &&
            i.Sockets.Slots.Skip(1).All(g => !g.HasGem), "two fully configured storage items");

    var worn = Main().Items.First(i => i.Source == ItemSource.Equipment && i.MaxEnchant > 0);
    int level = worn.EnchantLevel == 1 ? 0 : 1;
    Commit("customize", new { index = Index(worn.Number, worn.Source), attributes = new { enchant = level } });
    string both = Main().BlobSha256;
    // Removing the earlier storage insertion shifts the index of the equipped item.
    Change("historyToggle", new { index = 0, enabled = false });
    var replayed = Item(worn.Number, worn.Source);
    Check((replayed.EnchantLevel ?? 0) == level && replayed.Endurance == worn.Endurance && replayed.Sharpness == worn.Sharpness &&
        Main().Items.All(i => i.Number != first), "replay finds equipped item by identity and preserves untouched fields");
    Change("historyToggle", new { index = 0, enabled = true });
    Check(Main().BlobSha256 == both, "replay restores custom storage additions");

    Commit("customize", new { index = Index(first), attributes = new { endurance = 32, locked = false } });
    Check(Item(first).Endurance == 32 && !Item(first).Locked && Item(first).Sockets.Slots[0].Key == fire &&
        Item(first + 1).Endurance == 56 && Item(first + 1).Locked,
        "partial edits affect only the selected copy and retain gems");
    Commit("add", new { bag = 2, key = axe, value = 1, attributes = new { enchant = 1, unlocked = 1, gems = new[] { combo } } });
    ulong weapon = Main().GeneratedNumber()!.Value;
    int index = Index(weapon);
    Check(Item(weapon).Bag == 2 && Item(weapon).Key == axe && Item(weapon).Sockets.Slots[0].Key == combo, "custom backpack weapon");
    Commit("customize", new { index, attributes = new { enchant = 2, endurance = 50, sharpness = 100, unlocked = 1, gems = new[] { 0 } } });
    var edited = Item(weapon);
    Check(edited.EnchantLevel == 2 && edited.Endurance == 50 && edited.Sharpness == 100 && edited.Sockets.Unlocked == 1 &&
        edited.Sockets.Slots[0] is { Key: 0, HasGem: false, Endurance: 0 }, "edit backpack fields and remove gem together");
    Bad("customize", new { index, attributes = new { enchant = edited.MaxEnchant + 1 } });
    Bad("customize", new { index, attributes = new { unlocked = ItemRules.Sockets(axe) + 1 } });
    Bad("customize", new { index, attributes = new { endurance = 17, unlocked = 1, gems = new[] { armour } } });
    Bad("customize", new { index, attributes = new { unlocked = 1, gems = new[] { fire } } });
    Bad("customize", new { index, attributes = new { unlocked = 1, gems = Array.Empty<uint>() } });
    Bad("customize", new { index, attributes = new { sharpness = -1 } }, true);
    Bad("customize", new { index, attributes = new { endurance = 65536 } }, true);
    Bad("customize", new { index, attributes = new { attack = 999 } }, true);
    Bad("add", new { bag = 8, key = armour, value = 1001, attributes = new { locked = true } });
    Bad("customize", new { index = Index(first), attributes = new { unlocked = 0 } });
    Commit("customize", new { index = Index(first + 1), attributes = new {
        unlocked = 0, gems = Array.Empty<uint>(), enchant = 0, endurance = 0, sharpness = 0, locked = false } });
    var reset = Item(first + 1);
    Check(reset.Sockets.Unlocked == 0 && reset.Sockets.Slots.All(s => !s.HasGem && s.Endurance == 0) &&
        (reset.EnchantLevel ?? 0) == 0 && reset.Endurance == 0 && reset.Sharpness == 0 && !reset.Locked,
        "clear filled slot and reset values together");
    foreach (var invalid in new object[] { new { endurance = -1 }, new { sharpness = 65536 }, new { attack = 1000 } })
        Reject<InvalidDataException>(() => Change("customize", new { index, attributes = invalid }), "invalid attribute JSON");
    var stack = Main().Items.First(i => i.Source == ItemSource.Inventory && i.Bag == 2 && ItemRules.Stack(i.Key) > 1);
    Bad("customize", new { index = Index(stack.Number), attributes = new { endurance = 1 } });
    var fresh = new Slot(Path.Combine((string)session.Export(home), "save.save"), home);
    Check(fresh.Main.BlobSha256 == Main().BlobSha256 && fresh.Main.GeneratedNumber() == weapon &&
        fresh.Main.Items.Single(i => i.Number == weapon).Sharpness == 100 &&
        fresh.Main.Items.Single(i => i.Number == first).Sockets.Slots[0].Key == fire, "reopen customized items and serial counter");
    Console.WriteLine("PASS equipment customization, compatible gems, atomic additions, selective replay and export");
}

static void ExerciseHistory(string folder, string home)
{
    string world = WorldFolder();
    string catalog = Directory.CreateDirectory(Path.Combine(home, "catalog")).FullName;
    foreach (string file in new[] { "points.json", "nexus.json" })
        File.Copy(Path.Combine(world, "..", "catalog", file), Path.Combine(catalog, file), true);
    string path = Path.Combine(folder, "save.save");
    var s = new Session(home, world);
    s.Open(path);
    // Selective replay and batches can replace the active document.
    SaveDocument Main() => s.Active!.Main;
    SaveDocument Lobby() => s.Active!.Lobby!;
    (string Main, string Lobby) Hash() => (Main().BlobSha256, Lobby().BlobSha256);
    JsonElement History() => Json(s.Summary()).GetProperty("history");
    void Apply(string op, object? args = null, string? label = null)
    {
        var input = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
        input["revision"] = s.Revision;
        input["label"] = label ?? op;
        s.Change(op, Json(input));
    }
    void Toggle(int index, bool enabled) => Apply("historyToggle", new { index, enabled });
    void ExpectHistory(params (string Label, bool Enabled)[] rows)
    {
        var actual = History().EnumerateArray().Select(e => (e.GetProperty("index").GetInt32(),
            e.GetProperty("label").GetString(), e.GetProperty("enabled").GetBoolean()));
        Check(actual.SequenceEqual(rows.Select((e, i) => (i, (string?)e.Label, e.Enabled))), "global change labels, indices and states");
    }
    void RejectUnchanged<T>(Action edit, string message) where T : Exception
    {
        var previous = (s.Revision, Hash(), History().GetRawText());
        Reject<T>(edit, message);
        Check((s.Revision, Hash(), History().GetRawText()) == previous, message + " preserves files, revision and history");
    }

    // One mapped point in 50 m, six in 500 m, including one almost at the outer edge.
    const float x = -11412.56f, z = -725.4596f;
    uint[] nearby = [1002801, 1002811, 1002800, 1002797, 1002795, 1000263];
    var fog = FogGrid(Main());
    var nexus = JsonSerializer.Deserialize<Dictionary<string,uint>>(File.ReadAllBytes(Path.Combine(catalog,"nexus.json")))!;
    var coveredScenes = nexus.Where(p=>nearby.Contains(p.Value)).Select(p=>p.Key).ToHashSet();
    string Unrelated() => Json(new
    {
        lobby = Lobby().BlobSha256, journal = Journal.Read(Main()), scenes = Main().ReadMap().Discoveries.Where(p=>!coveredScenes.Contains(p.Key)).OrderBy(p=>p.Key),
        items = s.Read("inventory", Json(new { })),
        learn = Main().ReadLearnRecords().Where(p => !nearby.Contains(p.Key)).OrderBy(p => p.Key)
    }).GetRawText();
    string unrelated = Unrelated();
    var levels = Main().ReadKnowledge().ToDictionary();
    void Range(int radius, string action)
    {
        Apply("rangeTravel", new { x, z, radius, action });
        foreach (var key in radius == 50 ? nearby[..1] : nearby)
        {
            bool known = levels.GetValueOrDefault(key) > 0;
            if (!known && action is "enable" or "invert") levels[key] = 1;
            if (known && action is "disable" or "invert") levels[key] = 0;
        }
        Check(Main().ReadKnowledge().OrderBy(p => p.Key).SequenceEqual(levels.OrderBy(p => p.Key)),
            "only in-range travel points change");
        Check(FogGrid(Main()).AsSpan().SequenceEqual(fog) && Unrelated() == unrelated,
            "range travel preserves fog, quests, discoveries, items, unrelated learn records and lobby");
    }
    var original = Hash();
    Apply("rangeTravel", new { x = -13500f, z = 4250f, radius = 50, action = "enable" });
    Check(Hash() == original, "ignore an empty sea area");
    ExpectHistory();
    RejectUnchanged<InvalidDataException>(() => Apply("rangeTravel", new { x, z, radius = 49, action = "enable" }), "invalid range radius");
    RejectUnchanged<InvalidDataException>(() => Apply("rangeTravel", new { x, z, radius = 50, action = "invalid" }), "invalid range action");
    Range(500, "enable");
    int count = History().GetArrayLength();
    Range(500, "enable");
    Check(History().GetArrayLength() == count, "already unlocked range does not create a change");
    Range(50, "disable");
    var mixed = Hash();
    Range(500, "invert");
    var inverted = Hash();
    Check(mixed != inverted, "invert both discovered and undiscovered points");
    Apply("undo");
    Check(Hash() == mixed, "undo the full range once");
    Apply("redo");
    Check(Hash() == inverted, "redo the full range once");
    Console.WriteLine("PASS independent range travel, enable, disable, mixed inversion and no-op handling");

    // Both categories require discovery. A Nexus also needs its knowledge, a Cresset its own challenge.
    s.Open(path);
    const string stone = "1000004:6650c9d0491174563cc0fcce00000000";
    const uint trace = 1000517;
    void Both(bool traces, bool stones, string action) => Apply("rangeTravel",
        new { x = -5253.918f, z = -764.44196f, radius = 250, traces, stones, action });
    var initial = Main().ReadMap();
    var traceScene=nexus.Single(p=>p.Value==trace).Key;
    uint stoneMission=MapAction.All[22].SceneRoots![stone];
    var stoneObjectives=ChallengeCatalog.Shared.Descendants(stoneMission).ToHashSet();
    uint stoneQuest=ChallengeCatalog.Shared.Missions[stoneMission].Quest;
    void TravelState(bool hasStone, bool hasTrace)
    {
        var data = Main().ReadMap();
        Check(data.Discoveries.ContainsKey(stone) == hasStone && (data.Knowledge.GetValueOrDefault(trace) > 0) == hasTrace,
            "selected trace and stone states");
        if (hasStone) Check(data.Discoveries[stone].Pivot is {Length:24} &&
            stoneObjectives.All(k => data.Progress.Mission[k].State==5), "stone pivot, linked challenge and child objectives");
        Check(data.Discoveries.ContainsKey(traceScene)==hasTrace && RangeTravel.ActiveTraces(data,home).Contains(trace)==hasTrace &&
            RangeTravel.ActiveStones(data).Contains(stone)==hasStone, "active waypoint records");
        Check(data.Discoveries.Where(p => p.Key != stone && p.Key != traceScene).OrderBy(p => p.Key).SequenceEqual(
                initial.Discoveries.Where(p => p.Key != stone && p.Key != traceScene).OrderBy(p => p.Key)) &&
            data.Knowledge.Where(p => p.Key != trace).OrderBy(p => p.Key).SequenceEqual(
                initial.Knowledge.Where(p => p.Key != trace).OrderBy(p => p.Key)) &&
            initial.Progress.Mission.Where(p=>!stoneObjectives.Contains(p.Key)).OrderBy(p=>p.Key).SequenceEqual(
                data.Progress.Mission.Where(p=>!stoneObjectives.Contains(p.Key)).OrderBy(p=>p.Key)) &&
            initial.Progress.Quest.Where(p=>p.Key!=stoneQuest).OrderBy(p=>p.Key).SequenceEqual(
                data.Progress.Quest.Where(p=>p.Key!=stoneQuest).OrderBy(p=>p.Key)) &&
            FogGrid(Main()).AsSpan().SequenceEqual(fog),
            "travel type filtering preserves other markers, knowledge, challenges and fog");
    }
    RejectUnchanged<InvalidDataException>(() => Both(false, false, "enable"), "empty travel filter");
    Both(true, true, "disable");
    TravelState(false, false);
    Both(false, true, "enable");
    TravelState(true, false);
    var stoneOnly = Hash();
    Both(true, true, "invert");
    TravelState(false, true);
    Apply("undo");
    Check(Hash() == stoneOnly, "one undo restores both types of travel");
    Apply("redo");
    Both(false, true, "enable");
    TravelState(true, true);
    Both(true, false, "disable");
    TravelState(true, false);
    var earned = Main().ReadChallenges();
    Apply("rangeTravel", new { x = -10394.044f, z = -4507.143f, radius = 50, action = "disable", traces = false, stones = true });
    Check(!Main().ReadMap().Discoveries.ContainsKey("1000004:1c0d35f1fd1074563cc0fcce00000000") &&
        earned.Matches(Main().ReadChallenges()), "hide a stone without resetting challenge progress");
    s.Open(path);
    Both(true, true, "disable");
    var noTravel = Hash();
    string emptyMask = Convert.ToBase64String(new byte[180000]);
    RejectUnchanged<InvalidDataException>(() => Apply("fogEdit", new { toggle = emptyMask, travel = new[] { trace },
        stones = new[] { stone, "unknown" } }), "invalid stone in brush");
    Apply("fogEdit", new { toggle = emptyMask, travel = new[] { trace }, stones = new[] { stone } });
    TravelState(true, true);
    Apply("undo");
    Check(Hash() == noTravel, "one undo removes both travel types from brush");
    Console.WriteLine("PASS separate and combined traces and stones, range and brush");

    s.Open(path);
    ExpectHistory();
    Apply("destination", new { xyz = new[] { -6000f, 400f, -3500f } }, "地图目的地");
    var first = Hash();
    Apply("rangeTravel", new { x, z, radius = 50, action = "invert" }, "传送点");
    var slot = SaveRecords.Read(Lobby().blob, Lobby().Layout, "LobbySaveData").Fields.Named("_slotSaveData");
    string title = $"b0/{slot.FieldIndex}/{slot.ChildFields.Named("_customDisplayName").FieldIndex}";
    Apply("setField", new { lobby = true, path = title, value = "历史测试" }, "存档名称");
    var all = Hash();
    ExpectHistory(("地图目的地", true), ("传送点", true), ("存档名称", true));
    Toggle(1, false);
    ExpectHistory(("地图目的地", true), ("传送点", false), ("存档名称", true));
    Check(Hash() == (first.Main, all.Lobby) && first.Main != all.Main,
        "disabling a middle change preserves earlier main and later lobby edits");
    var exported = new Session(home, world);
    var reopened = Json(exported.Open(Path.Combine((string)s.Export(home), "save.save")));
    Check(exported.Active!.Main.BlobSha256 == first.Main && reopened.GetProperty("title").GetString() == "历史测试",
        "export and reopen include only enabled changes across both files");
    Apply("undo");
    Check(Hash() == first, "linear undo skips disabled edit");
    Apply("redo");
    ExpectHistory(("地图目的地", true), ("传送点", false), ("存档名称", true));
    Toggle(1, true);
    Check(Hash() == all, "re-enable middle edit in original order");
    ExpectHistory(("地图目的地", true), ("传送点", true), ("存档名称", true));

    s.Open(path);
    uint key = Enumerable.Range(1, 100_000).Select(i => (uint)i).First(k => ItemRules.CanAdd(k) &&
        ItemRules.Stack(k) >= 5 && Main().Items.All(i => i.Key != k));
    Apply("add", new { bag = 8, key, value = 1 });
    int index = Enumerable.Range(0, Main().Items.Count).Single(i => Main().Items[i].Key == key);
    Apply("quantity", new { index, value = 3 });
    RejectUnchanged<InvalidOperationException>(() => Toggle(0, false), "cannot edit a missing item during replay");
    Check(Main().Items[index].Key == key && Main().Items[index].Quantity == 3, "failed replay retains the correct item");
    Toggle(1, false);
    Toggle(0, false);
    Check(Hash() == original && !s.Active!.Dirty, "disabling all changes restores the original pair");
    Toggle(0, true);
    Toggle(1, true);
    Check(Main().Items.Single(i => i.Key == key).Quantity == 3, "restore dependent edits in order");
    Console.WriteLine("PASS selective history across both files, linear undo/redo and conflict rollback");

    s.Open(path);
    object Step(string label, int col, int row)
    {
        var bits = new byte[180000];
        bits[row * 150 + col / 8] = (byte)(1 << (col & 7));
        return new { label, toggle = Convert.ToBase64String(bits), travel = Array.Empty<uint>() };
    }
    var a = Step("笔刷一", 0, 0);
    var b = Step("笔刷二", 31, 762);
    var c = Step("遮罩", 1199, 1199);
    var bad = new { label = "无效", toggle = "AA==", travel = Array.Empty<uint>() };
    RejectUnchanged<InvalidDataException>(() => Apply("fogBatch", new { steps = new[] { a, bad } }), "invalid second mask");
    Apply("fogBatch", new { steps = new[] { a, b, c } });
    ExpectHistory(("笔刷一", true), ("笔刷二", true), ("遮罩", true));
    var batch = Hash();
    Toggle(1, false);
    ExpectHistory(("笔刷一", true), ("笔刷二", false), ("遮罩", true));
    var two = fog.ToArray();
    two[1212 * 436 + 1003 / 8] ^= 1 << (1003 & 7);
    two[2411 * 436 + 2202 / 8] ^= 1 << (2202 & 7);
    Check(FogGrid(Main()).AsSpan().SequenceEqual(two), "disabling one brush stroke keeps both outer steps");
    Toggle(1, true);
    Check(Hash() == batch, "restore one brush stroke independently");
    s.Open(path);
    Apply("reveal");
    int start = History().GetArrayLength();
    object Packed(string mode, byte mask)
    {
        var data = new byte[180000];
        data[0] = mask;
        using var output = new MemoryStream();
        using (var zip = new ZLibStream(output, CompressionLevel.Optimal, true)) zip.Write(data);
        return new { label = mode, mode, mask = Convert.ToBase64String(output.ToArray()), travel = Array.Empty<uint>(), stones = Array.Empty<string>() };
    }
    var steps = new[] { Packed("add", 3), Packed("remove", 1), Packed("invert", 6) };
    Apply("fogBatch", new { steps });
    var modes = History().EnumerateArray().Skip(start).Select(e => e.GetProperty("label").GetString());
    Check(modes.SequenceEqual(new[] { "add", "remove", "invert" }), "compressed masks have individual history entries");
    byte FirstBits() => (byte)((FogGrid(Main())[1212 * 436 + 1003 / 8] >> (1003 & 7)) & 7);
    Check(FirstBits() == 3, "apply compressed add, remove and invert modes");
    Toggle(start + 1, false);
    Check(FirstBits() == 2, "replay overlapping masks after disabling removal");
    Toggle(start + 1, true);
    Check(FirstBits() == 3, "restore compressed removal");
    Toggle(start, false);
    Check(FirstBits() == 1, "remove remains a remove when the previous add is disabled");
    Toggle(start, true);
    Check(FirstBits() == 3, "restore previously redundant overlapping edit");
      s.Open(path);
      Apply("reveal");
      start = History().GetArrayLength();
      Apply("fogBatch",new { steps = new[] { Packed("add",3), Packed("add",1) } });
      Check(History().GetArrayLength() == start + 2, "retain overlapping identical brush intent");
      Toggle(start,false);
      Check(FirstBits() == 6, "independent nested stroke survives disabling enclosing stroke");
      Toggle(start,true);
      Check(FirstBits() == 4, "replay enclosing stroke");
    Console.WriteLine("PASS individual brush history and atomic batch rejection");
}

static void ExerciseSkills(string folder, string home)
{
    var s = new Session(home, WorldFolder());
    s.Open(Path.Combine(folder, "save.save"));
    SaveDocument Main() => s.Active!.Main;
    void Skill(int owner, uint key, int value) =>
        s.Change("skill", Json(new { owner, key, value, revision = s.Revision, label = $"技能 {key}" }));
    void Observe(int owner, uint key) =>
        s.Change("skill", Json(new { owner, key, action = "observe", revision = s.Revision, label = $"观察 {key}" }));
    void Move(string op) => s.Change(op, Json(new { revision = s.Revision }));
    void Toggle(int index, bool enabled) => s.Change("historyToggle", Json(new { index, enabled, revision = s.Revision }));
    Dictionary<uint, JsonElement> Rows() => Json(s.Read("skills", Json(new { }))).EnumerateArray()
        .ToDictionary(row => row.GetProperty("key").GetUInt32());
    string Inventory() => Json(s.Read("inventory", Json(new { }))).GetRawText();
    var all = SkillCatalog.Shared.Skills;
    var rows = Rows();
    Check(rows.Keys.Order().SequenceEqual(all.Keys.Except(DlcContent.Shared.Knowledge).Order()), "base skill tree coverage");
    var raw = Main().ReadKnowledge();
    var before = Main().ReadSkills();
    foreach (var (key, row) in rows)
        Check(row.GetProperty("owner").GetInt32() == all[key].Owner && row.GetProperty("max").GetInt32() == all[key].Grants.Length &&
            row.GetProperty("stored").GetUInt32() == raw.GetValueOrDefault(key) && row.GetProperty("level").GetUInt32() == before.Level(key) &&
            row.GetProperty("observed").GetBoolean() == before.Observed(key), "skill ownership and effective levels");
    string original = Main().BlobSha256, inventory = Inventory(), lobby = s.Active!.Lobby!.BlobSha256;
    int revision = s.Revision;
    Reject<InvalidDataException>(() => Skill(2, 40001, 1), "wrong skill owner");
    Reject<InvalidDataException>(() => Skill(0, uint.MaxValue, 1), "unknown skill");
    Reject<ArgumentOutOfRangeException>(() => Skill(0, 40001, 5), "skill above maximum");
    Reject<ArgumentOutOfRangeException>(() => Skill(0, 40001, -1), "negative skill level");
    Reject<InvalidOperationException>(() => Skill(0, 40036, 0), "cannot remove innate skill");
    Reject<InvalidOperationException>(() => Observe(0, 40002), "skill without observation source");
    Check(Main().BlobSha256 == original && s.Revision == revision, "skill rejection leaves save and history intact");

    // Same skill name, three independent knowledge keys and sets of linked abilities.
    uint[] keys = [1003281, 1001526, 1001543];
    int[] ranks = keys.Select(k => before.Level(k) == 4 ? 3 : 4).ToArray();
    for (int owner = 0; owner < keys.Length; owner++)
    {
        var previous = Main().ReadSkills();
        uint key = keys[owner];
        Skill(owner, key, ranks[owner]);
        var state = Main().ReadSkills();
        Check(state.Level(key) == ranks[owner] && all[key].Grants.Take(ranks[owner]).SelectMany(g => g)
            .All(grant => state.Level(grant[0]) >= grant[1]), "learn rank and grant linked skills");
        Check(all.Values.Where(v => v.Owner != owner).All(v => previous.Level(v.Key) == state.Level(v.Key) &&
            previous.Observed(v.Key) == state.Observed(v.Key)), "per-character skill isolation");
    }
    string upgraded = Main().BlobSha256;
    Toggle(1, false);
    var selected = Main().ReadSkills();
    Check(selected.Level(keys[0]) == ranks[0] && selected.Level(keys[1]) == before.Level(keys[1]) &&
        selected.Level(keys[2]) == ranks[2], "undo only one character's skill");
    Toggle(1, true);
    Check(Main().BlobSha256 == upgraded, "selectively restore character skill");

    Skill(0, 40064, 0);
    Skill(0, 40064, 3);
    Check(Rows()[1000908].GetProperty("min").GetInt32() == 1, "granted skill floor");
    Reject<InvalidOperationException>(() => Skill(0, 1000908, 0), "cannot remove active grant");
    Observe(0, 1000908);
    Check(Main().ReadSkills().Observed(1000908), "observe a granted skill");
    string observed = Main().BlobSha256;
    Skill(0, 40064, 0);
    Check(Main().ReadSkills().Level(40064) == 0 && Main().ReadSkills().Observed(1000908),
        "reset preserves independently observed grants");
    if (!before.Follow.ContainsKey(1000230))
        Check(Main().ReadSkills().Level(1000230) == 0, "reset releases ordinary child grants");
    string reset = Main().BlobSha256;
    Move("undo");
    Check(Main().BlobSha256 == observed, "undo linked reset in one step");
    Move("redo");
    Check(Main().BlobSha256 == reset && inventory == Inventory() && s.Active!.Lobby!.BlobSha256 == lobby,
        "redo skill reset preserves inventory and lobby");
    var exported = new Slot(Path.Combine((string)s.Export(home), "save.save"), home);
    Check(exported.Main.BlobSha256 == reset && exported.Main.ReadSkills().Observed(1000908), "reopen edited skill trees");
    Skill(0, 40036, 3);
    Skill(0, 40036, 1);
    Check(Main().ReadSkills().Level(40036) == 1, "upgrade and reset to the innate minimum");
    Skill(0, 40086, 0);
    string unlearned = Main().BlobSha256;
    Observe(0, 40086);
    var learned = Main().ReadSkills();
    Check(learned.Observed(40086) && learned.Level(40086) == 1 &&
        all[40086].Grants[0].All(g => learned.Level(g[0]) >= g[1]), "observe a new skill and its linked abilities");
    Move("undo");
    Check(Main().BlobSha256 == unlearned, "undo observed skill and all grants together");
    Console.WriteLine("PASS three skill trees, linked ranks, observation, reset, selective history and export");
}

static void ExerciseBatches(string folder, string home)
{
    var session = new Session(home, WorldFolder());
    string file = Path.Combine(folder, "save.save");
    session.Open(file);
    SaveDocument Main() => session.Active!.Main;
    JsonElement History() => Json(session.Summary()).GetProperty("history");
    var expectedLobby = ExpectedLobby(session.Active!);
    string inventory = Json(session.Read("inventory", Json(new { }))).GetRawText();
    void Change(string op, object? args = null)
    {
        var input = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
        input["revision"] = session.Revision;
        input["label"] = op;
        session.Change(op, Json(input));
    }
    void Bad(string op, object args)
    {
        var old = (session.Revision, Main().BlobSha256, History().GetRawText());
        Reject<InvalidDataException>(() => Change(op, args), "invalid " + op);
        Check(old == (session.Revision, Main().BlobSha256, History().GetRawText()), "rejected batch remains atomic");
    }
    int Apply(string op, object args, bool effective)
    {
        int index = History().GetArrayLength();
        string before = Main().BlobSha256;
        Change(op, args);
        string after = Main().BlobSha256;
        var log = History();
        Check((before != after) == effective && log.GetArrayLength() == index + (effective ? 1 : 0),
            "one history entry per effective " + op);
        if (effective)
        {
            Check(log[index].GetProperty("label").GetString() == op && log[index].GetProperty("enabled").GetBoolean(),
                "batch label and initial state");
            Change("undo");
            Check(Main().BlobSha256 == before && History()[index].GetProperty("undone").GetBoolean(), "undo entire " + op);
            Change("redo");
            Check(Main().BlobSha256 == after, "redo entire " + op);
        }
        Change(op, args);
        Check(Main().BlobSha256 == after && History().GetRawText() == log.GetRawText(), "repeat is a no-op for " + op);
        return index;
    }
    void Exported()
    {
        var fresh = new Slot(Path.Combine((string)session.Export(home), "save.save"), home);
        Check(fresh.Main.BlobSha256 == Main().BlobSha256 && fresh.Lobby!.blob.AsSpan().SequenceEqual(expectedLobby) &&
            Json(session.Read("inventory", Json(new { }))).GetRawText() == inventory, "reopen batch, unchanged inventory and synchronized lobby");
    }
    bool Outside(IReadOnlyDictionary<uint, uint> before, IReadOnlyDictionary<uint, uint> after, HashSet<uint> selected) =>
        before.Where(p => !selected.Contains(p.Key)).OrderBy(p => p.Key)
            .SequenceEqual(after.Where(p => !selected.Contains(p.Key)).OrderBy(p => p.Key));

    var dlc = DlcContent.Shared.Knowledge;
    var journal = KnowledgeCatalog.Shared;
    HashSet<uint> Members(uint? group) => journal.ItemPaths.Where(p => !dlc.Contains(p.Key) &&
        (!group.HasValue || p.Value.Contains(group.Value))).Select(p => p.Key).ToHashSet();
    int Knowledge(uint? group, string action)
    {
        var selected = Members(group);
        var old = Main().ReadKnowledge();
        var sources = Main().ReadLearnRecords();
        var expected = selected.ToDictionary(k => k, k => action switch
        {
            "forget" => 0u, "learn" => Math.Max(1u, old.GetValueOrDefault(k)),
            _ => Math.Max(old.GetValueOrDefault(k), journal.LevelCounts[k])
        });
        int index = Apply("knowledgeBatch", new { group = (object?)group ?? "all", action, total = selected.Count },
            expected.Any(p => old.GetValueOrDefault(p.Key) != p.Value));
        var now = Main().ReadKnowledge();
        var learned = Main().ReadLearnRecords();
        Check(expected.All(p => now.GetValueOrDefault(p.Key) == p.Value) && Outside(old, now, selected) &&
            Outside(sources, learned, selected), $"category {group} {action} respects membership, levels and unrelated records");
        if (action == "forget") Check(selected.All(k => !learned.ContainsKey(k)), "forgotten records lose their learn source");
        return index;
    }
    Bad("knowledgeBatch", new { group = 0, action = "learn" });
    Bad("knowledgeBatch", new { group = 99999999, action = "max" });
    Bad("knowledgeBatch", new { group = 6, action = "delete" });
    Bad("knowledgeBatch", new { group = 6, action = "learn", total = 1 });
    Knowledge(6, "forget");
    int leaf = Knowledge(6102, "max");
    Knowledge(61, "learn");
    string branch = Main().BlobSha256;
    Change("historyToggle", new { index = leaf, enabled = false });
    var replayed = Main().ReadKnowledge();
    Check(Members(61).All(k => replayed[k] == 1) &&
        Members(6).Except(Members(61)).All(k => replayed.GetValueOrDefault(k) == 0), "learn branch without earlier leaf maximum");
    Change("historyToggle", new { index = leaf, enabled = true });
    Check(Main().BlobSha256 == branch, "re-enable maximum preserving learned levels");
    Knowledge(6, "learn");
    Knowledge(61, "forget");
    Knowledge(702, "forget");
    Knowledge(702, "max"); // Both direct entries and children.
    Knowledge(null, "max");
    Exported();
    Console.WriteLine("PASS root, branch, leaf, mixed and full knowledge batches, levels, selective replay and export");

    session.Open(file);
    Bad("skillBatch", new { owner = -1, action = "max" });
    Bad("skillBatch", new { owner = 3, action = "reset" });
    Bad("skillBatch", new { owner = 0, action = "learn" });
    // One shared skill present, one absent, and an actual independent observation.
    Change("skill", new { owner = 0, key = 40906, value = 1 });
    Change("skill", new { owner = 0, key = 1001051, value = 0 });
    Change("skill", new { owner = 0, key = 40086, action = "observe" });
    var skills = SkillCatalog.Shared.Skills;
    HashSet<uint> Tree(int owner) => skills.Values.Where(x => x.Owner == owner && x.Key is not (40906 or 1001051)
        && !dlc.Contains(x.Key)).Select(x => x.Key).ToHashSet();
    int SkillBatch(int owner, string action)
    {
        var selected = Tree(owner);
        var state = Main().ReadSkills();
        var old = Main().ReadKnowledge();
        bool Retained(uint key) => skills[key].Default != 0 || state.Level(key) > 0 &&
            state.Follow.TryGetValue(key, out uint origin) && (LearnFrom)origin is not
                (LearnFrom.LearnedPriorKnowledge or LearnFrom.SkillPoint or LearnFrom.RemoveKnowledge);
        var required = selected.Where(Retained).ToHashSet();
        var pending = new Queue<uint>(required);
        while (pending.TryDequeue(out var parent))
            foreach (var grant in skills[parent].Grants[0])
                if (required.Add(grant[0])) pending.Enqueue(grant[0]);
        uint Target(uint key) => action == "max" ? (uint)skills[key].Grants.Length : required.Contains(key) ? 1u : 0u;
        int changed = selected.Count(k => Target(k) != state.Level(k));
        var args = new { owner, action };
        var beforePreview = (session.Revision, Main().BlobSha256, History().GetRawText());
        var preview = Json(session.Read("skillBatchPreview", Json(args)));
        Check(beforePreview == (session.Revision, Main().BlobSha256, History().GetRawText()) &&
            preview.GetProperty("total").GetInt32() == selected.Count &&
            preview.GetProperty("changed").GetInt32() == changed &&
            preview.GetProperty("retained").GetInt32() == (action == "max" ? 0 : required.Count), "skill batch preview");
        int index = Apply("skillBatch", args, changed > 0);
        var after = Main().ReadSkills();
        Check(selected.All(k => after.Level(k) == Target(k)) &&
            Outside(old, Main().ReadKnowledge(), selected) && Outside(state.Follow, after.Follow, selected) &&
            skills.Keys.Except(selected).All(k => state.Level(k) == after.Level(k)) && after.Observed(40086),
            $"skill {owner} {action} preserves observations, other owners and shared skills");
        return index;
    }
    // Ensure the operation being toggled has an effect even on an already maximized save.
    Change("skill", new { owner = 1, key = 1001526, value = 1 });
    var baseline = Main().ReadSkills();
    SkillBatch(0, "max");
    int second = SkillBatch(1, "max");
    SkillBatch(2, "max");
    string maximum = Main().BlobSha256;
    var full = Main().ReadSkills();
    Change("historyToggle", new { index = second, enabled = false });
    var isolated = Main().ReadSkills();
    var secondTree = Tree(1);
    Check(skills.Keys.All(k => isolated.Level(k) == (secondTree.Contains(k) ? baseline : full).Level(k)),
        "selective disable affects only the second skill tree");
    Change("historyToggle", new { index = second, enabled = true });
    Check(Main().BlobSha256 == maximum, "re-enable the complete second skill tree");
    Exported();
    for (int owner = 0; owner < 3; owner++) SkillBatch(owner, "reset");
    Exported();
    Console.WriteLine("PASS three isolated skill batch previews, maximum, reset, shared exclusions, undo and export");
}
