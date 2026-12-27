using System.Text.Json;
using Pywel;

internal static class GameLocatorTests
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("Game directory detection · " + reason);
    }
    static void Write(string root, string part, string data = "file")
    {
        string path = Path.Combine(root, part);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, data);
    }
    static string Game(string path, bool dlc = false)
    {
        Write(path, "0008/0.pamt");
        Write(path, "bin64/CrimsonDesert.exe");
        if (dlc) Write(path, "dlc/dlc_01/0008/0.pamt");
        return Path.GetFullPath(path);
    }
    public static void Run(string temp)
    {
        string drive = Directory.CreateDirectory(Path.Combine(temp, "mock drive")).FullName;
        string client = Path.Combine(drive, "Apps", "Steam");
        string library = Path.Combine(drive, "用户数据", "库 2");
        string steam = Game(Path.Combine(library, "steamapps/common/赤血 沙漠"), true);
        string epic = Path.Combine(drive, "EGS", "Manifests");
        string stale = Path.Combine(drive, "Partial");
        Write(stale, "0008/0.pamt");
        Write(stale, "bin64/CrimsonDesert.exe", "");
        var empty = new GameLocator.Sources([client], [stale, "relative", "", "bad\0", @"\\offline\share"], [drive], epic);
        Check(GameLocator.Find(empty).Length == 0, "partial game and unregistered nested folder ignored");
        Check(GameLocator.Validate(stale) == null && GameLocator.Validate(Path.Combine(steam, "0008")) == steam &&
            GameLocator.Validate(Path.Combine(steam, "bin64")) == steam, "manual subfolders and empty files");
        Check(GameLocator.Same(steam, steam.ToUpperInvariant().Replace('\\','/')+"/"), "case and trailing slash");
        Check(!GameLocator.Same("invalid", "invalid"), "invalid paths are not a valid match");
        string escaped = library.Replace(@"\", @"\\");
        Write(client, "steamapps/libraryfolders.vdf",
            "\"libraryfolders\"\n{\n\"0\" {\n\"path\"\t\"" + escaped + "\"\n\"apps\" { \"3321460\" \"8888\" }\n}\n}");
        Write(library, "steamapps/appmanifest_3321460.acf",
            "\"AppState\" { \"appid\" \"3321460\" \"installdir\" \"赤血 沙漠\" }");
        var single = GameLocator.Find(empty);
        Check(single is [{ Source: GameLocator.Origin.Steam, Dlc: true }] && single[0].Path == steam,
            "modern Steam with custom library and localized install name");
        var duplicate = empty with { Registered = [steam.ToUpperInvariant() + "\\", steam, stale], Running = [Path.Combine(steam,"bin64")] };
        Check(GameLocator.Find(duplicate) is [{ Source: GameLocator.Origin.Running }], "deduplicated running game");
        Check(GameLocator.Find(duplicate, steam) is [{ Source: GameLocator.Origin.Current }], "current path priority");
        Write(client, "steamapps/libraryfolders.vdf", "// \"path\" \"" + escaped + "\"\n<broken>");
        Check(GameLocator.Find(empty).Length == 0, "comments and malformed VDF ignored");
        Write(client, "config/libraryfolders.vdf", "\"LibraryFolders\" { \"1\" \"" + escaped + "\" }");
        Check(GameLocator.Find(empty, stale) is [{ Source: GameLocator.Origin.Steam }], "old numbered Steam library format");
        Write(library, "steamapps/appmanifest_3321460.acf", "\"appid\" \"999\"\n\"installdir\" \"赤血 沙漠\"");
        Check(GameLocator.Find(empty).Length == 0, "wrong Steam app ID");
        Write(library, "steamapps/appmanifest_3321460.acf", "\"installdir\" \"..\\common\\赤血 沙漠\"");
        Check(GameLocator.Find(empty).Length == 0, "path traversal ignored");
        var standard = Game(Path.Combine(library, "steamapps/common/Crimson Desert"));
        Write(standard,"dlc/dlc_01/0008/0.pamt","");
        Check(LocalAssets.Profile.Inspect(standard) is { expansion:0, HasDlc:false } &&
            LocalAssets.Profile.Inspect(stale).client==0, "empty game and DLC markers do not count as an installation");
        Check(GameLocator.Find(empty) is [{ Dlc: false }], "standard folder without usable manifest");
        var extra = Game(Path.Combine(drive, "alternate version"));
        Write(epic, "0.item", "{broken");
        Write(epic, "1.item", JsonSerializer.Serialize(new { LaunchExecutable="bin64/CrimsonDesert.exe", InstallLocation=extra }));
        Write(epic, "2.item", JsonSerializer.Serialize(new { DisplayName="Other", InstallLocation=steam }));
        var multiple = GameLocator.Find(empty with {Registered=[extra,standard]});
        Check(multiple.Length == 2 && multiple[0].Path == standard && multiple[1].Path == extra &&
            multiple[1].Source == GameLocator.Origin.Registry, "separate versions and deduplicated hints");
        Check(GameLocator.Find(empty).Any(g => g.Source == GameLocator.Origin.Epic && g.Path == extra),
            "Epic manifest and malformed neighbor");
        var common = Game(Path.Combine(drive,"XboxGames/Crimson Desert/Content"));
        Check(GameLocator.Find(new GameLocator.Sources([],[],[drive])) is [{ Path: var xbox }] && xbox == common,
            "targeted installation directories only");
        Check(GameLocator.Find(new GameLocator.Sources([], [extra], [])).Length == 0, "absent drive");
        bool cancelled = false;
        try { GameLocator.Find(empty, cancel: new CancellationToken(true)); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled, "lookup cancellation");
        var home = Path.Combine(temp, "install cache");
        Write(home, "tools/Catalog.exe");
        Write(home, "pywel-assets.json", "bad-json");
        Check(!LocalAssets.Ready(home) && LocalAssets.RecordedGame(home) == null, "corrupt profile");
        Write(home, "pywel-assets.json", JsonSerializer.Serialize(new { game=stale }));
        Check(LocalAssets.Installed(home) == null, "portable stale cache with remaining table");
        Write(home, "pywel-assets.json", JsonSerializer.Serialize(LocalAssets.Profile.Inspect(steam)));
        Check(LocalAssets.Installed(home) is { HasDlc: true }, "existing valid installation and DLC");
        File.Delete(Path.Combine(steam,"bin64/CrimsonDesert.exe"));
        Check(LocalAssets.Installed(home) == null, "missing executable invalidates an old portable path");
        CheckPublish(home,standard,extra);
    }

    static void CheckPublish(string home, string original, string replacement)
    {
        var before = LocalAssets.Profile.Inspect(original);
        var next = LocalAssets.Profile.Inspect(replacement);
        var active = Path.Combine(home,"catalog/items.json");
        var index = Path.Combine(home,"pywel-assets.json");
        static void Assets(string root,string value)
        {
            foreach (var name in LocalAssets.AssetNames)
                Write(root,name,name.EndsWith("version.txt")?"4":value);
        }
        string Work(string tag) => Path.Combine(home,".pywel-setup-"+tag);
        string Prepare()
        {
            string tag = Guid.NewGuid().ToString("N");
            string dir = Path.Combine(Work(tag),"new");
            Assets(dir,"new");
            Write(dir,"catalog/icons/18.webp","icon");
            return tag;
        }
        bool Fails(string tag)
        {
            try { LocalAssets.Publish(home,tag,next);return false; }
            catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException){return true;}
        }
        void Unchanged(string message)=>Check(LocalAssets.Ready(home) && LocalAssets.Installed(home)==before &&
            File.ReadAllText(active)=="old" && !File.Exists(Path.Combine(home,"catalog/icons/18.webp")),message);

        Assets(home,"old");
        Write(home,"pywel-assets.json",JsonSerializer.Serialize(before));
        Write(home,"catalog/tools/source.cs","keep");
        Write(home,"world/tools/settings.txt","custom");
        Unchanged("complete baseline");
        Check(Fails("../other"),"staging ID is not a general file path");
        var incomplete = Prepare();
        Write(Work(incomplete),"new/world/height.bin","");
        Check(Fails(incomplete),"incomplete output rejected");
        var unrelated = Prepare();
        Write(Work(unrelated),"new/catalog/notes.txt","bad");
        Check(Fails(unrelated) && !File.Exists(Path.Combine(home,"catalog/notes.txt")),"unknown file rejected");
        Unchanged("generation errors preserve the old installation");
        using(var held=File.Open(index,FileMode.Open,FileAccess.Read,FileShare.Read))
            Check(Fails(Prepare()),"blocked old index stops publication");
        Unchanged("a busy index is kept intact");
        using(var held=File.Open(Path.Combine(home,"world/height.bin"),FileMode.Open,FileAccess.Read,FileShare.Read))
            Check(Fails(Prepare()),"blocked world file interrupts publication after catalog files");
        Unchanged("incomplete publication rolls back");
        LocalAssets.Publish(home,Prepare(),next);
        Check(LocalAssets.Ready(home) && LocalAssets.Installed(home)==next && File.ReadAllText(active)=="new" &&
            File.ReadAllText(Path.Combine(home,"catalog/tools/source.cs"))=="keep" &&
            File.ReadAllText(Path.Combine(home,"world/tools/settings.txt"))=="custom" &&
            File.ReadAllText(Path.Combine(home,"catalog/icons/18.webp"))=="icon","source trees and custom files survive publication");

        // An error on the first undo must not stop the remaining restores. The old
        // index stays next to the blocked recovery file so the mixed tree is unusable.
        var old = Path.Combine(Work(Guid.NewGuid().ToString("N")),"old");
        Write(old,"catalog/items.json","prev items");
        Write(old,"world/height.bin","prev world");
        File.Move(index,Path.Combine(old,"pywel-assets.json"));
        var heldPath = Path.Combine(home,"world/height.bin");
        var added = Path.Combine(home,"catalog/icons/18.webp");
        var moved = new Stack<(string Target,string? Backup)>();
        moved.Push((added,null));
        moved.Push((active,Path.Combine(old,"catalog/items.json")));
        moved.Push((heldPath,Path.Combine(old,"world/height.bin")));
        using(var held=File.Open(heldPath,FileMode.Open,FileAccess.Read,FileShare.Read))
            Check(!LocalAssets.Rollback(home,old,moved),"blocked rollback is reported");
        Check(!LocalAssets.Ready(home) && !File.Exists(index) && !File.Exists(added) && File.ReadAllText(active)=="prev items" &&
            File.Exists(Path.Combine(old,"pywel-assets.json")) && File.ReadAllText(Path.Combine(old,"world/height.bin"))=="prev world",
            "rollback continues, partial recovery keeps backup files and invalidates readiness");
    }
}
