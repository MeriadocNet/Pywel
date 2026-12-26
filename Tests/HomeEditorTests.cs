using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;
internal static class HomeEditorTests
{
    static void Check(bool ok,string name){ if(!ok)throw new Exception("Home editor: "+name); }
    public static void Run(string folder,string home)
    {
        var path=Path.Combine(folder,"save.save");
        GameGuard.Running(path);
        var s=new Session(home,backupHome:GameGuard.TestDirectory);
        s.Open(path);
        SaveDocument Doc()=>s.Active!.Main;
        var source=File.ReadAllBytes(path);
        void Change(string op,object? args=null){
            var input=JsonSerializer.SerializeToNode(args??new{})!.AsObject();
            input["revision"]=s.Revision;
            s.Change(op,JsonSerializer.SerializeToElement(input));
        }
        void Reject(object args){
            var before=(s.Revision,Doc().BlobSha256);
            try {Change("editHome",args);}
            catch(Exception e) when(e is InvalidDataException or InvalidOperationException){
                Check(before==(s.Revision,Doc().BlobSha256),"rejection");return;
            }
            throw new Exception("Accepted unsafe housing change.");
        }
        var plots=Doc().ReadHousing();
        if(plots.FirstOrDefault(p=>!p.FreeBuild && p.Placed!=0) is {} occupied)
            Reject(new{action="create",plot=occupied.Key});
        var empty=plots.Where(p=>p.CanActivate).Take(2).ToArray();
        if(empty.Length<2) { Console.WriteLine("SKIP house fixture requires two vacant plots");return; }
        var original=Doc().BlobSha256;
        uint plot=empty[0].Key,other=empty[1].Key;
        Change("editHome",new{action="activate",plot});
        Change("editHome",new{action="activate",plot=other});
        Change("editHome",new{action="create",plot});
        var catalog=JsonSerializer.Deserialize<Dictionary<uint,JsonElement>>(File.ReadAllBytes(Path.Combine(home,"catalog","housing-objects.json")))!;
        uint key=catalog.First(p=>p.Value.GetProperty("kind").GetInt32()==7).Key;
        Change("editHome",new{action="add",plot,key,x=1,y=0,z=-1,yaw=45,floor=0});
        var state=JsonSerializer.SerializeToElement(s.Read("homes",JsonSerializer.SerializeToElement(new{plot})),new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var part=state.GetProperty("rows")[0];string objectId=part.GetProperty("id").GetString()!;
        Check(Math.Abs(part.GetProperty("yaw").GetDouble()-45)<.01,"angle");
        Reject(new{action="move",plot,key,index=0,objectId,x=99,y=1,z=-2,yaw=0,floor=0});
        Change("editHome",new{action="move",plot,key,objectId,index=0,x=2,y=1,z=-2,yaw=90,floor=1});
        Reject(new{action="remove",plot,key,objectId,index=0});
        Change("editHome",new{action="rotate",plot});
        var file=Path.Combine(folder,"sample.cdse");
        HomeEditor.Export(Doc(),plot,file);
        var payload=JsonSerializer.SerializeToElement(HomeEditor.Inspect(file)).GetProperty("data").GetString();
        Change("editHome",new{action="import",plot=other,data=payload});
        Change("undo");
        Change("redo");
        var bytes=SaveContainer.Encode(source,Doc().blob);
        var read=new SaveDocument(path,bytes,SaveContainer.Decode(bytes).Blob);
        Check(read.ExportHouse(other).Counts.Decorations==1 && read.ExportHouse(plot).House.ToJsonString()==read.ExportHouse(other).House.ToJsonString(),"import and compressed reread");
        Change("undo");
        Change("editHome",new{action="copy",source=plot,plot=other});
        string NextId()=>JsonSerializer.SerializeToElement(s.Read("homes",JsonSerializer.SerializeToElement(new{plot}))).GetProperty("rows")[0].GetProperty("id").GetString()!;
        Change("editHome",new{action="duplicate",plot,key,index=0,objectId=NextId(),x=3,y=0,z=0,yaw=180,floor=0});
        Check(Doc().ExportHouse(plot).Counts.Decorations==2,"duplicate");
        Change("editHome",new{action="remove",plot,key,index=0,objectId=NextId()});
        Check(Doc().ExportHouse(plot).Counts.Decorations==1 && Doc().ExportHouse(other).Counts.Decorations==1,"remove and copy isolation");
        for(int i=0;i<9;i++)Change("undo");
        Check(original==Doc().BlobSha256 && source.SequenceEqual(File.ReadAllBytes(path)),"undo all");
        Console.WriteLine("PASS custom house creation, furniture transform, limits, rotate, copy, layout file, Undo and readback");
    }
}
