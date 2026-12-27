using System.Security.Cryptography;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class Slot
{
    // A process can stop between the two Windows file replacements. The marker contains
    // only hashes, never paths or instructions. Opening a save must never write to it.
    internal const string JournalFile="pair.pending", MixedFile="pair.incomplete";

    static byte[] Fingerprint(byte[] main,byte[] lobby)=>[..SHA256.HashData(main),..SHA256.HashData(lobby)];

    internal static bool Interrupted(string folder,ReadOnlySpan<byte> original,ReadOnlySpan<byte> current)
    {
        if(original.Length!=64||current.Length!=64)return false;
        string file=Path.Combine(folder,JournalFile);
        if(!ModFiles.FileAt(file)||!BackupInventory.DirectorySafe(folder))return false;
        using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length!=128)return false;
        Span<byte> ids=stackalloc byte[128];
        stream.ReadExactly(ids);
        if(!original.SequenceEqual(ids[..64])||original.SequenceEqual(current)||current.SequenceEqual(ids[64..]))return false;
        return current[..32].SequenceEqual(ids[..32])&&current[32..].SequenceEqual(ids[96..])
            || current[..32].SequenceEqual(ids[64..96])&&current[32..].SequenceEqual(ids[32..64]);
    }

    bool HasInterruptedPair()
    {
        if(lobbySource==null||!BackupInventory.DirectorySafe(backupRoot))return false;
        byte[]? disk=null;
        foreach(string dir in Directory.EnumerateDirectories(backupRoot))
        {
            if(!ModFiles.Folder(dir)||!ModFiles.FileAt(Path.Combine(dir,JournalFile)))continue;
            string main=Path.Combine(dir,"save.save"),lobby=Path.Combine(dir,"lobby.save");
            if(!ModFiles.FileAt(main)||!ModFiles.FileAt(lobby))continue;
            disk??=Fingerprint(source,lobbySource);
            if(Interrupted(dir,[..SaveBackups.Hash(main),..SaveBackups.Hash(lobby)],disk))return true;
        }
        return false;
    }

    internal void RequireCompletePair()
    {
        if(HasInterruptedPair()||File.Exists(Path.Combine(Path.GetDirectoryName(FileName)!,MixedFile)))
            throw new IOException(Pick(
                "上次写入中断，主存档与配套文件来自不同时间。请在「备份列表」选择标记为「中断前备份」的完整副本进行恢复。",
                "The previous write was interrupted. The two files do not match. Open Backups and restore the complete copy marked Before interruption."));
    }

    static void FinishJournal(string file)
    {
        // A completed (or fully rolled back) pair can never match the interrupted state.
        try { File.Delete(file); }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){ }
    }
}
