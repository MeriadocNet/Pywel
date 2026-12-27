using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class Session
{
    sealed record BackupPlan(string Ticket,int Revision,BackupInventory.Source Source,string Parent,BackupInventory.Destination[] Choices);
    BackupInventory? snapshots;
    BackupPlan? restorePlan;
    static InvalidOperationException PendingRestore()=>new(Pick("请先保存或撤销当前修改，再恢复备份。",
        "Save or undo pending changes before restoring a backup."));

    object ListSnapshots()
    {
        restorePlan=null;
        snapshots=new(backupHome??home,backupLocal??Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Active?.FileName);
        return snapshots.Scan();
    }

    object SnapshotTargets(string token,string profile)
    {
        restorePlan=null;
        var inventory=snapshots??throw BackupInventory.Changed();
        var source=inventory.Get(token);
        string parent=inventory.Account(source,profile);
        var targets=inventory.Choices(source,parent);
        var ticket=Guid.NewGuid().ToString("N");
        restorePlan=new(ticket,Revision,source,parent,targets);
        return new{ticket,targets=targets.Select(t=>t.Item).ToArray(),running=inventory.Running};
    }

    object WriteSnapshot(string ticket,int id)
    {
        var plan=restorePlan??throw BackupInventory.Changed();
        restorePlan=null;
        var inventory=snapshots??throw BackupInventory.Changed();
        if(plan.Ticket!=ticket || plan.Revision!=Revision)throw BackupInventory.Changed();
        if(Active?.Dirty==true)throw PendingRestore();
        var dest=plan.Choices.SingleOrDefault(x=>x.Item.Id==id)??throw BackupInventory.Changed();
        void Check()
        {
            if(Revision!=plan.Revision || Active?.Dirty==true)throw BackupInventory.Changed();
            inventory.Check(plan.Source,dest);
        }
        Check();
        string root=backupHome??home;
        var snapshot=new Slot(Path.Combine(plan.Source.Folder,"save.save"),root);
        string? backup=snapshot.PublishSnapshot(plan.Parent,id,dest.Item.Occupied,root,Check);
        snapshots=null;
        LastFolder=dest.Folder;
        object data;
        try { data=Open(Path.Combine(dest.Folder,"save.save")); }
        catch(Exception error) when(error is not OutOfMemoryException)
        {
            // The commit is complete. Invalidate the old session so a stale editor cannot
            // write it over the restored files if the game or cloud client took the slot.
            Active=null;
            Revision++;
            edits.Clear();
            recovery=null;
            string warning=Pick("备份已写入，但重新打开失败。请检查目标槽位并重新打开存档。 ",
                "Backup written. The restored save could not be reopened. Check the destination slot and open it again. ")+error.Message;
            return new {data=(object?)null,folder=dest.Folder,backup,created=!dest.Item.Occupied,warning};
        }
        return new{data,folder=dest.Folder,backup,created=!dest.Item.Occupied,
            protection=backupLocal==null?RewardGuard.AfterSave(root,Current):null};
    }
}
