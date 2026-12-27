using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class Slot
{
    // A snapshot is immutable. A restore publishes its exact pair, including the game's timestamp.
    // The parent comes from the server-side profile inventory, never the snapshot's own directory.
    internal string? PublishSnapshot(string parent,int id,bool replacing,string home,Action recheck)
    {
        if(!BackupInventory.SlotIds.Contains(id) || Lobby==null || lobbySource==null ||
           SaveContainer.CheckHeader(source,source.Length).Version!=2 ||
           SaveContainer.CheckHeader(lobbySource,lobbySource.Length).Version!=2 ||
           SlotMetadata.Read(Lobby).GameDate==null)
            throw new InvalidDataException(Pick("请选择包含有效读档时间的完整 SAVE v2 备份。",
                "Select a complete SAVE v2 backup with a valid save date."));
        var folder=Path.GetDirectoryName(FileName)!;
        RewardGuard.Verify(folder,source,lobbySource);
        string destination=Path.Combine(parent,$"slot{id}");
        string output=Path.Combine(destination,"save.save");
        void Validate()
        {
            recheck();
            if(GameGuard.Running(output))
                throw new IOException(Pick("请退出游戏再恢复备份。","Close the game before restoring a backup."));
            CheckDisk();
        }
        Validate();
        if(replacing)
        {
            var target=new Slot(output,home);
            if(target.lobbySource==null)throw BackupInventory.Changed();
            Validate();
            return target.CommitPair(source,lobbySource,Validate);
        }
        // Publish a complete, verified pair atomically. A newly occupied slot fails the rename.
        string stage=Path.Combine(parent,".pywel_restore_"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        string stagedMain=Path.Combine(stage,"save.save"),stagedLobby=Path.Combine(stage,"lobby.save");
        try
        {
            WriteNew(stagedMain,source);
            WriteNew(stagedLobby,lobbySource);
            VerifyPair(stage);
            Validate();
            Directory.Move(stage,destination);
        }
        catch
        {
            try
            {
                File.Delete(stagedMain);
                File.Delete(stagedLobby);
                Directory.Delete(stage,false);
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
            throw;
        }
        return null;
    }
}
