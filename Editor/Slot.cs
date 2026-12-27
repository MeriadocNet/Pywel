using System.Security.Cryptography;
using System.Text;
using CDSE.Core.Saves;

namespace Pywel;

/// <summary>Keep both files in memory. Only Commit/Restore may replace a live file.</summary>
internal sealed partial class Slot
{
    public readonly SaveDocument Main;
    public readonly SaveDocument? Lobby;
    readonly string backupRoot;
    readonly byte[] source;
    readonly byte[]? lobbySource;
    readonly byte[] opened;
    readonly byte[]? openedLobby;
    public string FileName => Main.SourcePath;
    public object FileInfoAtOpen { get; }
    string LobbyName => Path.Combine(Path.GetDirectoryName(FileName)!, "lobby.save");
    public bool Dirty => Main.IsDirty || Lobby?.IsDirty == true;
    public string Folder => Path.GetFileName(Path.GetDirectoryName(FileName))!;
    public Slot(string path, string home)
    {
        path = Path.GetFullPath(path);
        source = SaveContainer.ReadFile(path);
        Main = new(path, source, SaveContainer.Decode(source).Blob);
        if (!Main.Layout.Blocks.Any(b => b.Name == "InventorySaveData"))
            throw new InvalidDataException(Lang.Pick("请选择存档槽内的 save.save 主文件，配套的 lobby.save 会自动读取。", "Select save.save in a slot folder. The companion lobby.save file will load automatically."));
        if (Path.GetFileName(path).Equals("save.save", StringComparison.OrdinalIgnoreCase) && File.Exists(LobbyName))
        {
            lobbySource = SaveContainer.ReadFile(LobbyName);
            Lobby = new(LobbyName, lobbySource, SaveContainer.Decode(lobbySource).Blob);
            if (Lobby.Layout.Blocks is not [{ Name: "LobbySaveData" }] || Main.GeneratedNumber() == null)
                throw new InvalidDataException(Lang.Pick("配套的 lobby.save 无法识别。", "Unrecognized companion lobby.save file."));
        }
        FileInfoAtOpen = DescribeFile(path, SlotMetadata.Read(Lobby));
        backupRoot = Path.Combine(home, "backups", BackupGroup(path));
        opened = source;
        openedLobby = lobbySource;
        CheckDisk();
    }

    internal static string BackupGroup(string path)
    {
        path=Path.GetFullPath(path);
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant())))[..12];
        return Path.GetFileName(Path.GetDirectoryName(path))+"-"+hash;
    }

    // Rebuild from the exact input containers captured by Open, never from
    // a newer file that happens to have the same name. SaveDocument also
    // reads the companion number counter, so verify the pair on both sides.
    private Slot(Slot baseline, byte[] disk, byte[]? diskLobby, bool rewind, bool reset = false)
    {
        source = disk;
        lobbySource = diskLobby;
        opened = reset ? disk : baseline.opened;
        openedLobby = reset ? diskLobby : baseline.openedLobby;
        backupRoot = baseline.backupRoot;
        FileInfoAtOpen = rewind ? baseline.FileInfoAtOpen : Describe(baseline.FileName);
        Main = SaveDocument.ForReplay(baseline.FileName, source, rewind ? opened : source);
        if (lobbySource != null)
        {
            Lobby = SaveDocument.ForReplay(baseline.LobbyName, lobbySource, rewind ? openedLobby! : lobbySource);
            if (Main.GeneratedNumber() == null) throw new IOException(Lang.Pick("无法读取配套存档的流水号。", "Cannot read the serial number in the companion save."));
        }
        CheckDisk();
    }

    internal Slot ReplayBaseline(bool rewind = true)
    {
        CheckDisk();
        return new(this, source, lobbySource, rewind);
    }

    // Committing an added item can advance the on-disk counter independently
    // of explicit lobby edits. Never undo that allocator floor on replay.
    internal bool SyncCommittedCounter()
    {
        if (Lobby == null || ReferenceEquals(openedLobby, lobbySource)) return false;
        var raw = SaveContainer.Decode(lobbySource!).Blob;
        var floor = SaveRecords.Read(raw, ParcLayout.Parse(raw), "LobbySaveData").Fields.Named("_generateNo")
            .Scalar(raw, "int64", 8);
        var field = SaveRecords.Read(Lobby.blob, Lobby.Layout, "LobbySaveData").Fields.Named("_generateNo");
        if (field.Scalar(Lobby.blob, "int64", 8) >= floor) return false;
        var updated = Lobby.blob.ToArray();
        BitConverter.GetBytes(floor).CopyTo(updated, field.StartOffset);
        Lobby.Transact(updated, ["LobbySaveData"]);
        return true;
    }

    public static string[] Find()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pearl Abyss", "CD", "save");
        if (!Directory.Exists(root)) return [];
        return Directory.EnumerateDirectories(root).SelectMany(profile => Directory.EnumerateDirectories(profile, "slot*"))
            .Select(s => Path.Combine(s, "save.save")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
    }

    public static object Describe(string path) => DescribeFile(path, SlotMetadata.Beside(path));

    static object DescribeFile(string path, SlotMetadata metadata)
    {
        var f = new FileInfo(path);
        return new { path, name = f.Directory!.Name, profile = f.Directory.Parent?.Name, file = f.Name,
            date = f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
            size = f.Length, gameDate = metadata.GameDate, title = metadata.Title, quest = metadata.Quest,
            mission = metadata.Mission };
    }

    void CheckDisk()
    {
        if (!SaveBackups.Hash(FileName).AsSpan().SequenceEqual(SHA256.HashData(source)) ||
            (Path.GetFileName(FileName).Equals("save.save", StringComparison.OrdinalIgnoreCase) &&
            ((lobbySource != null) != File.Exists(LobbyName) || lobbySource != null &&
                !SaveBackups.Hash(LobbyName).AsSpan().SequenceEqual(SHA256.HashData(lobbySource)))))
            throw new IOException(Lang.Pick("磁盘上的存档已经变化。请先导出副本保留修改，然后重新打开存档。", "The save has changed on disk. Export a copy of your edits first, then reopen the save."));
    }

    internal void MarkRewardPair(string root)
    {
        CheckDisk();
        RewardGuard.Mark(root,source,lobbySource ?? throw new InvalidDataException());
    }

    public string[] Backups() => (Directory.Exists(backupRoot) ?
        Directory.GetDirectories(backupRoot).Where(dir => !File.Exists(Path.Combine(dir,MixedFile)) && File.Exists(Path.Combine(dir, "save.save")) &&
        File.Exists(Path.Combine(dir,"lobby.save")) == (Lobby != null)) : [])
        .Concat(Lobby == null ? [] : RewardGuard.Snapshots(FileName))
        .OrderByDescending(p => Path.GetFileName(p),StringComparer.Ordinal).ToArray();

    static string Unique(string root, string prefix = "")
    {
        string dir = Path.Combine(root, prefix + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss_fff") + "_" + Guid.NewGuid().ToString("N")[..5]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    // The lobby's counter must cover any new items. Never lower a running counter on a normal edit.
    byte[]? LobbyBlob()
    {
        if (Lobby == null) return null;
        byte[] raw = Lobby.blob.ToArray();
        var f = SaveRecords.Read(raw, Lobby.Layout, "LobbySaveData").Fields.Named("_generateNo");
        ulong current = f.Scalar(raw, "int64", 8);
        ulong safe = SaveDocument.CheckedSerial(Math.Max(current, Main.GeneratedNumber()!.Value));
        BitConverter.GetBytes(safe).CopyTo(raw, f.StartOffset);
        return raw;
    }

    public string Export(string root)
    {
        var lobby = LobbyBlob();
        string dir = Unique(root, Folder + "_");
        SaveContainer.Write(source, Main.blob, Path.Combine(dir, "save.save"));
        if (lobby != null) SaveContainer.Write(lobbySource!, lobby, Path.Combine(dir, "lobby.save"));
        VerifyPair(dir);
        return dir;
    }

    static void VerifyPair(string dir)
    {
        var main = SaveDocument.Open(Path.Combine(dir, "save.save"));
        if (!main.Layout.Blocks.Any(b => b.Name == "InventorySaveData")) throw new InvalidDataException(Lang.Pick("无效的主存档。", "Invalid main save."));
        string lobby = Path.Combine(dir, "lobby.save");
        if (File.Exists(lobby) && (ParcLayout.Parse(SaveContainer.Check(lobby).Blob).Blocks is not [{ Name: "LobbySaveData" }] ||
            main.GeneratedNumber() == null)) throw new InvalidDataException(Lang.Pick("无效的配套存档。", "Invalid companion save."));
    }

    static void WriteNew(string path, byte[] bytes)
    {
        using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            f.Write(bytes);
            f.Flush(true);
        }
        if (!SaveBackups.Hash(path).AsSpan().SequenceEqual(SHA256.HashData(bytes))) throw new IOException(Lang.Pick("写入后文件校验失败。", "The file failed verification after writing."));
    }

    public string Commit(string? restore, out Slot next)
    {
        RequireCompletePair();
        if (GameGuard.Running(FileName))
            throw new IOException(Lang.Pick("请先退出游戏再写入。也可以先导出副本。", "Close the game before saving, or export a copy."));
        CheckDisk();
        byte[] main;
        byte[]? lobby;
        if (restore == null)
        {
            main = Main.IsDirty ? SaveContainer.Encode(source, Main.blob) : source;
            byte[]? raw = LobbyBlob();
            lobby = raw == null ? null : raw.AsSpan().SequenceEqual(SaveContainer.Decode(lobbySource!).Blob)
                ? lobbySource : SaveContainer.Encode(lobbySource!, raw);
            if (!SaveContainer.Decode(main).Blob.AsSpan().SequenceEqual(Main.blob) ||
                (lobby != null && !SaveContainer.Decode(lobby).Blob.AsSpan().SequenceEqual(raw)))
                throw new IOException(Lang.Pick("封装存档时校验失败。", "The encoded save failed verification."));
        }
        else
        {
            if (!Backups().Contains(restore)) throw new IOException(Lang.Pick("该备份不属于当前存档。", "This backup does not belong to the current save."));
            VerifyPair(restore);
            main = SaveContainer.ReadFile(Path.Combine(restore, "save.save"));
            lobby = Lobby == null ? null : SaveContainer.ReadFile(Path.Combine(restore, "lobby.save"));
            RewardGuard.Verify(restore,main,lobby);
        }
        string backup=CommitPair(main,lobby);
        next = new(this, main, lobby, rewind: false, reset: restore!=null);
        return backup;
    }

    string CommitPair(byte[] main,byte[]? lobby,Action? recheck=null)
    {
        // Prepare and parse both files before changing either destination.
        string staging = Unique(Path.GetDirectoryName(FileName)!, ".pywel_");
        string stagedMain = Path.Combine(staging, "save.save"), stagedLobby = Path.Combine(staging, "lobby.save");
        string rollback = Path.Combine(staging, "rollback.save");
        try
        {
            WriteNew(stagedMain, main);
            if (lobby != null) WriteNew(stagedLobby, lobby);
            VerifyPair(staging);
            CheckDisk();
            recheck?.Invoke();
            string backup = Unique(backupRoot);
            // Keep both existing files even when recovering an interrupted write, but
            // never present that unpaired copy as a restorable snapshot.
            if(recheck!=null && HasInterruptedPair())WriteNew(Path.Combine(backup,MixedFile),[1]);
            WriteNew(Path.Combine(backup, "save.save"), source);
            if (lobbySource != null) WriteNew(Path.Combine(backup, "lobby.save"), lobbySource);
            VerifyPair(backup);
            string? journal=null;
            if(lobby!=null&&lobbySource!=null&&!main.AsSpan().SequenceEqual(source)&&!lobby.AsSpan().SequenceEqual(lobbySource))
            {
                journal=Path.Combine(backup,JournalFile);
                WriteNew(journal,[..Fingerprint(source,lobbySource),..Fingerprint(main,lobby)]);
            }
            CheckDisk();
            recheck?.Invoke();
            bool switched = false;
            try
            {
                if (lobby != null && !lobby.AsSpan().SequenceEqual(lobbySource))
                {
                    SaveBackups.ReplacePrepared(stagedLobby, LobbyName, SHA256.HashData(lobbySource!), false);
                    switched = true;
                }
                SaveBackups.ReplacePrepared(stagedMain, FileName, SHA256.HashData(source), false);
            }
            catch (Exception e) when (switched)
            {
                try
                {
                    WriteNew(rollback, lobbySource!);
                    SaveBackups.ReplacePrepared(rollback, LobbyName, SHA256.HashData(lobby!), false);
                    if(journal!=null)FinishJournal(journal);
                }
                catch (Exception problem)
                {
                    throw new IOException(Lang.Pick($"写入中断，配套文件未能回滚。请使用完整备份 {backup}。{problem.Message}", $"Writing was interrupted and the companion save could not be rolled back. Restore the complete backup at {backup}. {problem.Message}"), e);
                }
                throw;
            }
            if(journal!=null)FinishJournal(journal);
            return backup;
        }
        finally
        {
            try
            {
                foreach (string file in new[]{stagedMain, stagedLobby, rollback}) File.Delete(file);
                Directory.Delete(staging, false);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
