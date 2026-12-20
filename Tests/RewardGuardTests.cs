using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Pywel;

internal static class RewardGuardTests
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void Initialize();

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("Reward Guard: " + reason);
    }

    static void Reject<T>(Action action, string reason) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException("Reward Guard accepted " + reason);
    }

    static bool Equal(string path, byte[] expected) => File.ReadAllBytes(path).AsSpan().SequenceEqual(expected);

    // Test only the DMM branch of installation. No network, launch, or third-party loader is needed.
    static string? Install(string local, string home)
    {
        var bin = Directory.CreateDirectory(Path.Combine(local, "MockGame", "bin64")).FullName;
        File.WriteAllBytes(Path.Combine(bin, "CrimsonDesert.exe"), []);
        var empty = RewardGuard.InspectBin(bin);
        Check(empty.needsLoader && !empty.dmm && !empty.present && empty.loader == null, "empty game folder");
        Reject<InvalidDataException>(() => RewardGuard.ExtractLoader([1, 2, 3]), "invalid loader archive");
        var conflict = Path.Combine(bin, "winmm.dll");
        byte[] other = [0x42, 0x43, 0x44];
        File.WriteAllBytes(conflict, other);
        Check(RewardGuard.InspectBin(bin).blocked != null && Equal(conflict, other), "unknown winmm.dll conflict");
        File.Delete(conflict);

        var plugins = Directory.CreateDirectory(Path.Combine(bin, "plugins")).FullName;
        var runtime = Path.Combine(plugins, "DmmRuntime.asi");
        File.WriteAllBytes(runtime, other);
        var dmm = RewardGuard.InspectBin(bin);
        Check(dmm.dmm && !dmm.needsLoader && !dmm.installed, "DMM detection");
        var existing = Path.Combine(plugins, RewardGuard.Name);
        File.WriteAllBytes(existing, other);
        var installed = RewardGuard.InspectBin(bin);
        Check(!installed.installed && installed.present && installed.blocked != null, "damaged ASI accepted");
        Reject<IOException>(() => RewardGuard.Install(installed).GetAwaiter().GetResult(), "existing plugin conflict");
        Check(Equal(existing, other) && !File.Exists(conflict), "existing plugin replaced");
        File.Delete(existing);

        using var embedded = typeof(RewardGuard).Assembly.GetManifestResourceStream(RewardGuard.Name);
        if (embedded == null)
        {
            Check(dmm.blocked != null, "missing plugin build not reported");
            return null;
        }
        using var stream = new MemoryStream();
        embedded.CopyTo(stream);
        var expected = stream.ToArray();
        File.WriteAllBytes(existing, expected);
        var valid = RewardGuard.InspectBin(bin);
        Check(valid.installed && valid.present && RewardGuard.Install(valid).GetAwaiter().GetResult() == valid, "existing plugin not detected");
        File.Delete(existing);
        var built = Path.Combine(home, "tools", RewardGuard.Name);
        if (File.Exists(built)) Check(Equal(built, expected), "embedded ASI does not match build output");

        // Simulate the detected runtime being removed before the user confirms.
        File.Delete(runtime);
        Reject<IOException>(() => RewardGuard.Install(dmm).GetAwaiter().GetResult(), "changed loader status");
        var target = Path.Combine(bin, RewardGuard.Name);
        Check(!File.Exists(target) && !File.Exists(conflict), "stale installation wrote a file");
        File.WriteAllBytes(runtime, other);
        var added = RewardGuard.Install(dmm).GetAwaiter().GetResult();
        Check(added.installed && added.dmm && !added.needsLoader && Equal(target, expected) &&
            Equal(runtime, other) && !File.Exists(conflict), "installation in isolated DMM folder");
        return target;
    }

    public static void Run(string path, string home, string backupHome)
    {
        GameGuard.Running(path);
        var local = Path.Combine(backupHome, "Guard-" + Guid.NewGuid().ToString("N"));
        GameGuard.Running(local);
        Directory.CreateDirectory(local);
        string? old = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        try
        {
            Environment.SetEnvironmentVariable("LOCALAPPDATA", local);
            Check(Environment.GetEnvironmentVariable("LOCALAPPDATA") == local, "test profile isolation");
            var plugin = Install(local, home);
            var main = File.ReadAllBytes(path);
            var lobby = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(path)!, "lobby.save"));
            byte[] expected = [.. SHA256.HashData(main), .. SHA256.HashData(lobby)];
            var profile = Path.Combine(local, "Pearl Abyss", "CD", "save", "测试");
            string Prepare(int slot)
            {
                var dir = Directory.CreateDirectory(Path.Combine(profile, "slot" + slot)).FullName;
                var file = Path.Combine(dir, "save.save");
                File.WriteAllBytes(file, main);
                File.WriteAllBytes(Path.Combine(dir, "lobby.save"), lobby);
                return file;
            }
            var target = Prepare(2);
            var companion = Path.Combine(Path.GetDirectoryName(target)!, "lobby.save");
            var root = RewardGuard.Folder(target, local)!;
            Check(root == Path.Combine(local, "PywelEditor", "RewardGuard", "测试", "slot2") &&
                RewardGuard.Folder(path, local) == null && RewardGuard.Folder(companion, local) == null &&
                RewardGuard.Folder(Path.Combine(profile, "slotX", "save.save"), local) == null, "marker mapping");
            var slot = new Slot(target, local);
            slot.MarkRewardPair(root);
            var marker = Path.Combine(root, "pending.rg");
            Check(Equal(marker, expected), "paired marker");
            var partial = Directory.CreateDirectory(Path.Combine(root, "partial_reward")).FullName;
            File.WriteAllBytes(Path.Combine(partial, "save.save"), main);
            File.WriteAllBytes(Path.Combine(partial, "pair.rg"), expected);
            Check(RewardGuard.Snapshots(target, local).Length == 0, "partial backup listed");
            RewardGuard.Verify(partial, main, lobby);
            Reject<InvalidDataException>(() => RewardGuard.Verify(partial, main, null), "missing companion");
            Reject<InvalidDataException>(() => RewardGuard.Verify(partial, lobby, main), "swapped save pair");
            if (plugin == null)
            {
                Console.WriteLine("PASS Reward Guard marker, digests and loader detection. Native test skipped without ASI.");
                return;
            }

            var unmarked = Prepare(100);
            Directory.CreateDirectory(RewardGuard.Folder(unmarked, local)!);
            var library = NativeLibrary.Load(plugin);
            try
            {
                var start = Marshal.GetDelegateForFunctionPointer<Initialize>(NativeLibrary.GetExport(library, "InitializeASI"));
                File.WriteAllBytes(companion, [.. lobby, 0]);
                Reject<IOException>(() => slot.MarkRewardPair(root), "stale companion file");
                start();
                Check(Equal(marker, expected) && RewardGuard.Snapshots(target, local).Length == 0, "stale lobby captured");
                File.WriteAllBytes(companion, lobby);
                File.WriteAllBytes(target, [.. main, 0]);
                start();
                Check(Equal(marker, expected) && RewardGuard.Snapshots(target, local).Length == 0, "stale main captured");
                File.WriteAllBytes(target, main);
                start();
                Check(!File.Exists(marker), "request not consumed");
                var folder = RewardGuard.Snapshots(target, local).Single();
                var manifest = Path.Combine(folder, "pair.rg");
                var savedMain = File.ReadAllBytes(Path.Combine(folder, "save.save"));
                var savedLobby = File.ReadAllBytes(Path.Combine(folder, "lobby.save"));
                Check(Equal(manifest, expected) && main.AsSpan().SequenceEqual(savedMain) &&
                    lobby.AsSpan().SequenceEqual(savedLobby), "backup byte mismatch");
                RewardGuard.Verify(folder, savedMain, savedLobby);
                Reject<InvalidDataException>(() => RewardGuard.Verify(folder, savedMain, [.. savedLobby, 0]), "bad lobby digest");
                Reject<InvalidDataException>(() => RewardGuard.Verify(folder, [.. savedMain, 0], savedLobby), "bad main digest");
                File.WriteAllBytes(manifest, new byte[64]);
                Reject<InvalidDataException>(() => RewardGuard.Verify(folder, savedMain, savedLobby), "modified manifest");
                File.WriteAllBytes(manifest, expected);
                start();
                Check(RewardGuard.Snapshots(target, local).Single() == folder && RewardGuard.Snapshots(unmarked, local).Length == 0,
                    "duplicate or unmarked capture");
                Check(Equal(target, main) && Equal(companion, lobby), "plugin altered the selected save");
            }
            finally { NativeLibrary.Free(library); }
            Console.WriteLine("PASS Reward Guard DMM installation, conflicts, marked and stale pairs, native backup and restore digest");
        }
        finally { Environment.SetEnvironmentVariable("LOCALAPPDATA", old); }
    }
}
