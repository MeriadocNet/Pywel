using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CDSE.Core.Saves;
using CDSE.Core.Catalogs;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// Voluntary, file-only protection. No game memory or platform account access.
internal static class RewardGuard
{
    internal const string Name = "PywelRewardGuard.asi";
    internal const string LoaderVersion = "10.1.4";
    internal const long LoaderArchiveBytes = 6_272_153;
    internal const string Source = "https://github.com/ThirteenAG/Ultimate-ASI-Loader/releases/download/v" + LoaderVersion + "/Ultimate-ASI-Loader_x64.zip";
    internal const string Digest = "67F8E8E775B8144301E69C38139AC231BF496A4DCC766C12E48D864EDA8608D3";
    internal static readonly string[] Folders = ["", "plugins", "scripts", "update", "mods"];
    internal static readonly string[] Loaders = ["winmm", "dinput8", "version", "dxgi", "dsound", "winhttp", "wininet",
        "d3d9", "d3d10", "d3d11", "d3d12", "xinput1_1", "xinput1_2", "xinput1_3", "xinput1_4", "xinput9_1_0",
        "xinputuap", "binkw64", "bink2w64", "vorbisFile", "asi-loader", "asiloader"];
    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static bool Plain(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
    static bool FileAt(string path) => File.Exists(path) && Plain(path);
    internal record Status(bool installed, bool present, bool dmm, string? loader, bool needsLoader, string? blocked, string bin, string version);

    internal static Status Inspect(string home)
    {
        var profile = LocalAssets.Installed(home);
        if (profile == null) throw new InvalidOperationException(Pick("无法定位游戏目录。", "Game folder unavailable."));
        return InspectBin(Path.Combine(profile.game,"bin64"));
    }

    internal static Status InspectBin(string bin)
    {
        if (!Directory.Exists(bin) || !Plain(bin) || !FileAt(Path.Combine(bin,"CrimsonDesert.exe")))
            throw new IOException(Pick("游戏目录无效。", "Invalid game directory."));
        var dirs = Folders.Select(folder => Path.Combine(bin,folder)).Where(p => Directory.Exists(p) && Plain(p)).ToArray();
        var plugins = dirs.Select(p=>Path.Combine(p,Name)).Where(Path.Exists).ToArray();
        bool present = plugins.Length > 0;
        bool dmm = dirs.Any(p=>FileAt(Path.Combine(p,"DmmRuntime.asi")) || FileAt(Path.Combine(p,"DmmRuntime.dll")));
        string? loader = null;
        foreach (var candidate in Loaders)
        {
            var p = Path.Combine(bin,candidate+".dll");
            if (!FileAt(p)) continue;
            var v = FileVersionInfo.GetVersionInfo(p);
            var text = string.Join(" ",v.ProductName,v.FileDescription,v.OriginalFilename).Replace('-',' ');
            if (text.Contains("ASI Loader",StringComparison.OrdinalIgnoreCase) || text.Contains("ASILoader",StringComparison.OrdinalIgnoreCase))
            {
                loader = Path.GetFileName(p)+" "+v.FileVersion;
                break;
            }
        }
        bool needs = !dmm && loader == null;
        string? blocked = null;
        if(dirs.Any(p=>Path.Exists(Path.Combine(p,Name+".disabled"))) ||
           (needs && Loaders.Any(n=>Path.Exists(Path.Combine(bin,n+".dll.disabled")))))
            blocked=Pick("特典保护或加载器已被禁用。请先在 MOD 管理器中检查并启用。",
                "Reward Guard or its loader is disabled. Check and enable it in the mod manager first.");
        if (needs && Path.Exists(Path.Combine(bin,"winmm.dll")))
            blocked = Pick("已有未知的 winmm.dll，已保留原文件。请先确认加载器。", "An unrecognized winmm.dll is present. Check your loader first. No files were replaced.");
        using var resource = typeof(RewardGuard).Assembly.GetManifestResourceStream(Name);
        if (resource == null)
            blocked = Pick("此构建未包含特典保护插件。请使用完整发布包。", "This build does not include Reward Guard. Use the full release package.");
        else if (present && (plugins.Length != 1 || !FileAt(plugins[0]) || new FileInfo(plugins[0]).Length != resource.Length ||
            !SHA256.HashData(resource).AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(plugins[0])))))
            blocked = Pick("检测到同名的不同版本、损坏文件或重复插件。请手动核实，未覆盖原文件。",
                "A different, damaged or duplicate plugin was found. Check your files. Nothing was overwritten.");
        return new(present && !needs && blocked == null, present,dmm,loader,needs,blocked,bin,LoaderVersion);
    }

    internal static async Task<byte[]> DownloadLoader()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(90), MaxResponseContentBufferSize = 12 << 20 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(PywelBuild.UserAgent);
        return ExtractLoader(await client.GetByteArrayAsync(Source));
    }

    internal static byte[] ExtractLoader(byte[] data)
    {
        if (Convert.ToHexString(SHA256.HashData(data)) != Digest)
            throw new InvalidDataException(Pick("加载器校验失败，已取消安装。", "Loader checksum mismatch. Installation cancelled."));
        using var archive = new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read);
        var dll = archive.GetEntry("dinput8.dll") ?? throw new InvalidDataException();
        using var stream = dll.Open();
        using var result = new MemoryStream();
        stream.CopyTo(result);
        return result.ToArray();
    }

    static void InstallNew(string path, byte[] bytes)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                stream.Write(bytes);
            if (!File.ReadAllBytes(temp).AsSpan().SequenceEqual(bytes)) throw new IOException("File verification failed.");
            File.Move(temp,path,false);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static async Task<Status> Install(Status expected)
    {
        string bin = expected.bin;
        if (expected.installed) return expected;
        if (expected.blocked != null) throw new IOException(expected.blocked);
        if (GameGuard.Running(bin)) throw new IOException(Pick("请先退出游戏。","Close the game first."));
        var dll = expected.needsLoader ? await DownloadLoader() : null;
        if (GameGuard.Running(bin) || InspectBin(bin) != expected)
            throw new IOException(Pick("加载器或游戏运行状态已变化，请重新检查。","The game or loader state changed. Check again."));
        string plugin = Path.Combine(bin,Name);
        byte[]? added = null;
        if (!expected.present)
        {
            using var source = typeof(RewardGuard).Assembly.GetManifestResourceStream(Name) ?? throw new InvalidDataException();
            using var data = new MemoryStream();
            source.CopyTo(data);
            added = data.ToArray();
            InstallNew(plugin,added);
        }
        try
        {
            if (dll != null) InstallNew(Path.Combine(bin,"winmm.dll"),dll);
        }
        catch
        {
            if (added != null && FileAt(plugin) && File.ReadAllBytes(plugin).AsSpan().SequenceEqual(added)) File.Delete(plugin);
            throw;
        }
        return InspectBin(bin);
    }

    // No mutable path is passed to the ASI. A marker contains just the two SHA-256 hashes.
    internal static string? Folder(string file, string? local = null)
    {
        local ??= Local;
        var dir = new FileInfo(file).Directory;
        if (dir?.Parent?.Parent == null || !Path.GetFileName(file).Equals("save.save",StringComparison.OrdinalIgnoreCase) ||
            !Regex.IsMatch(dir.Name, @"^slot[0-9]{1,8}$") ||
            !dir.Parent.Parent.FullName.Equals(Path.Combine(local,"Pearl Abyss","CD","save"),StringComparison.OrdinalIgnoreCase)) return null;
        string root = local;
        foreach (string part in new[]{"PywelEditor","RewardGuard",dir.Parent.Name,dir.Name})
        {
            root = Path.Combine(root,part);
            if (Path.Exists(root) && !Plain(root)) return null;
        }
        return root;
    }

    internal static void Mark(string root, byte[] main, byte[] lobby)
    {
        Directory.CreateDirectory(root);
        string file = Path.Combine(root,"pending.rg"), temp = file+"."+Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temp,[.. SHA256.HashData(main), .. SHA256.HashData(lobby)]);
            File.Move(temp,file,true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static string? AfterSave(string home, Slot slot)
    {
        try
        {
            if (slot.Lobby == null || Folder(slot.FileName) is not { } root ||
                !slot.Main.Items.Any(i=>i.Source != ItemSource.Vendor && ItemRules.Reward(i.Key) != null) || !Inspect(home).installed) return null;
            slot.MarkRewardPair(root);
            return Pick("已标记特典存档。下次游戏启动并加载插件后，请在「备份列表」确认保护副本。", "Reward save marked. Check Backups after the next game launch to confirm the plugin ran.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Pick("存档已保存，特典保护标记失败。","Save completed, but Reward Guard could not mark this pair. ") + ex.Message;
        }
    }

    internal static string[] Snapshots(string path, string? local = null)
    {
        try
        {
            if (Folder(path,local) is not { } root || !Directory.Exists(root)) return [];
            return Directory.GetDirectories(root,"*_reward").Where(p=>Plain(p) && FileAt(Path.Combine(p,"pair.rg")) &&
                FileAt(Path.Combine(p,"save.save")) && FileAt(Path.Combine(p,"lobby.save"))).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }
    internal static void Verify(string folder,byte[] main,byte[]? lobby)
    {
        if (!folder.EndsWith("_reward",StringComparison.OrdinalIgnoreCase)) return;
        if (lobby == null || !File.ReadAllBytes(Path.Combine(folder,"pair.rg")).AsSpan().SequenceEqual(
            (byte[])[.. SHA256.HashData(main), .. SHA256.HashData(lobby)]))
            throw new InvalidDataException(Pick("特典保护副本校验失败，未写入。","Reward Guard backup verification failed. Nothing was written."));
    }
}
