using System.Buffers.Binary;
using System.Diagnostics;
using CDSE.Core.Saves;

namespace Pywel;

internal sealed partial class Slot
{
    const int FirstManualSlot = 100, LastManualSlot = 108;

    internal static bool IsManualSlot(int id) => id is >= FirstManualSlot and <= LastManualSlot;

    // Only a paired slot can supply a profile. The caller also checks that the
    // profile belongs to the installed game, not an export or a backup.
    string? ManualSlotParent()
    {
        if (Lobby == null || lobbySource == null ||
            !Path.GetFileName(FileName).Equals("save.save", StringComparison.OrdinalIgnoreCase) ||
            !Folder.StartsWith("slot", StringComparison.OrdinalIgnoreCase) || Folder.Length <= 4 ||
            Folder.AsSpan(4).ContainsAnyExceptInRange('0', '9')) return null;
        return Directory.GetParent(Path.GetDirectoryName(FileName)!)?.FullName;
    }

    internal int[] FreeManualSlots()
    {
        if (ManualSlotParent() is not { } parent) return [];
        // A partial slot, an empty directory or a file of the same name is occupied.
        return Enumerable.Range(FirstManualSlot, LastManualSlot - FirstManualSlot + 1)
            .Where(id => !Path.Exists(Path.Combine(parent, $"slot{id}"))).ToArray();
    }

    static void RequireGameClosedForNewSlot()
    {
        var processes = Process.GetProcessesByName("CrimsonDesert");
        foreach (var process in processes) process.Dispose();
        if (processes.Length != 0)
            throw new IOException(Lang.Pick("请先退出游戏再保存至新槽位。也可以先导出副本。", "Close the game before saving to a new slot, or export a copy."));
    }

    internal string SaveAsNewSlot(int id)
    {
        if (!IsManualSlot(id))
            throw new ArgumentOutOfRangeException(nameof(id), Lang.Pick("请选择手动存档 01 至 09。", "Choose a manual save slot from 01 to 09."));
        if (ManualSlotParent() is not { } parent || Lobby == null || lobbySource == null)
            throw new InvalidOperationException(Lang.Pick("请先打开同一游戏存档槽中的 save.save 和配套的 lobby.save。", "Open save.save with its companion lobby.save from the same game slot."));
        string target = Path.Combine(parent, $"slot{id}");
        if (Path.Exists(target)) throw new IOException(Lang.Pick($"手动存档 {id - FirstManualSlot + 1:00} 已被占用，请选择其他空槽。", $"Manual Save {id - FirstManualSlot + 1:00} is occupied. Select an empty slot."));
        RequireGameClosedForNewSlot();
        CheckDisk();
        if (SaveContainer.CheckHeader(source, source.Length).Version != 2 ||
            SaveContainer.CheckHeader(lobbySource, lobbySource.Length).Version != 2)
            throw new InvalidDataException(Lang.Pick("保存至新槽位需要 SAVE v2 格式的主文件和配套文件。", "Saving to a new slot requires both files in SAVE v2 format."));

        // Stamp a private copy, preserving the live document and its undo history.
        // LobbyBlob also reserves any item numbers used by pending edits.
        if (SlotMetadata.Read(Lobby).DatePath == null)
            throw new InvalidDataException(Lang.Pick("原存档缺少有效的游戏读档时间，无法创建新槽位。", "The original save has no valid in-game date. Cannot create a new slot."));
        byte[] lobbyRaw = LobbyBlob()!;
        var time = SaveRecords.Read(lobbyRaw, Lobby.Layout, "LobbySaveData").Fields.Named("_slotSaveData")
            .ChildFields.Named("_generatedTime");
        BinaryPrimitives.WriteInt64LittleEndian(lobbyRaw.AsSpan(time.StartOffset, 8), SlotMetadata.CurrentGameSeconds());
        byte[] main = Main.IsDirty ? SaveContainer.Encode(source, Main.blob) : source;
        byte[] lobby = SaveContainer.Encode(lobbySource, lobbyRaw);

        // A same-volume rename publishes the complete pair without replacing a
        // slot created by the game, cloud sync or another editor in the meantime.
        string staging = Path.Combine(parent, ".pywel_new_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        string stagedMain = Path.Combine(staging, "save.save"), stagedLobby = Path.Combine(staging, "lobby.save");
        try
        {
            WriteNew(stagedMain, main);
            WriteNew(stagedLobby, lobby);
            VerifyPair(staging);
            if (!SaveContainer.Decode(SaveContainer.ReadFile(stagedMain)).Blob.AsSpan().SequenceEqual(Main.blob) ||
                !SaveContainer.Decode(SaveContainer.ReadFile(stagedLobby)).Blob.AsSpan().SequenceEqual(lobbyRaw))
                throw new IOException(Lang.Pick("新槽位回读校验失败。", "The new save slot failed verification."));
            CheckDisk();
            RequireGameClosedForNewSlot();
            Directory.Move(staging, target);
        }
        catch
        {
            try
            {
                File.Delete(stagedMain);
                File.Delete(stagedLobby);
                Directory.Delete(staging, false);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
        return Path.Combine(target, "save.save");
    }
}
