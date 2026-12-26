using System.Text.Json;
using CDSE.Core.Saves;
using CDSE.Core.Catalogs;
using Pywel;

internal static class HomeFinishesTests
{
    static void Check(bool ok,string name){ if(!ok)throw new Exception("HomeFinishes tests "+name); }
    public static void Run(string folder,string home)
    {
        var path=Path.Combine(folder,"save.save");
        GameGuard.Running(path);
        var s=new Session(home,backupHome:GameGuard.TestDirectory);
        s.Open(path);
        SaveDocument Doc()=>s.Active!.Main;
        var source=File.ReadAllBytes(path);
        JsonElement Json(object? value)=>JsonSerializer.SerializeToElement(value);
        void Change(string command,object? args=null)
        {
            var input=JsonSerializer.SerializeToNode(args??new{})!.AsObject();
            input["revision"]=s.Revision;
            s.Change(command,Json(input));
        }
        void Reject(string command,object args)
        {
            var before=(s.Revision,Doc().BlobSha256);
            try {Change(command,args);}
            catch(Exception e) when(e is InvalidDataException or InvalidOperationException or ArgumentException)
            {
                Check(before==(s.Revision,Doc().BlobSha256),"rejection left everything unchanged");
                return;
            }
            throw new InvalidOperationException("Accepted an invalid "+command);
        }
        SaveDocument Decode()
        {
            var bytes=SaveContainer.Encode(source,Doc().blob);
            return new SaveDocument(path,bytes,SaveContainer.Decode(bytes).Blob);
        }
        if(Doc().ReadHousing().FirstOrDefault(p=>p.CanActivate) is not {} target)
        { Console.WriteLine("SKIP a vacant plot is needed for finish tests");return; }
        var plot=target.Key;
        var house=System.Text.Json.Nodes.JsonNode.Parse("""
        {"_customHouseRoomSaveDataList":[{"$type":"CustomHouseRoomSaveData","_localAnchorIndex":[-1,1],"_wallScaleY":3}],
        "_housingObjectSaveDataList":[{"$type":"HousingObjectSaveData","_housingObjectKey":16967,"_placementType":1,
        "_textureHousingObjectKeyList":[0,0],"_localTransform":[1,1,1,0,0,0,1,0,0,0]}]}
        """)!.AsObject();
        var layout=Path.Combine(GameGuard.TestDirectory,"room-test.cdse");
        HouseFiles.Write(layout,new HouseLayout(house,plot,null,"test"));
        Change("editHome",new{plot,action="activate"});
        Change("editHome",new{plot,action="import",data=Convert.ToBase64String(File.ReadAllBytes(layout))});
        JsonElement Finishes()=>Json(s.Read("homes",Json(new{plot}))).GetProperty("finishes");
        JsonElement Surface(int i)=>Finishes().GetProperty("surfaces")[i];
        string before=Doc().BlobSha256;
        void Paths(int[][] tiles)=>Change("editHome",new{plot,action="paths",tiles});
        foreach(int[][] tiles in new int[][][]{[[28,0,18259]],[[0,-25,18259]],[[0,0,17960]],[[1,0,18259],[1,0,18260]]})
            Reject("editHome",new{plot,action="paths",tiles});
        Paths([[-28,23,18259],[-1,-1,18260],[0,0,18260],[1,0,18259],[27,-24,18259]]);
        Check(Finishes().GetProperty("paths").GetArrayLength()==5,"path edges");
        string painted=Doc().BlobSha256;
        Change("undo");Check(Doc().BlobSha256==before,"undo stroke");
        Change("redo");Check(Doc().BlobSha256==painted,"restore stroke");
        Paths([[-28,23,0],[-1,-1,0],[0,0,0]]);
        var left=Finishes().GetProperty("paths").Deserialize<int[][]>()!;
        Check(left.Length==2&&left.Any(a=>a.SequenceEqual(new[]{27,-24,18259}))&&left.Any(a=>a.SequenceEqual(new[]{1,0,18259})),"negative subgrids");
        var room=new{plot,action="surface",type="room",index=0,objectId=Surface(0).Str("objectId"),first=17958,second=17959,ceiling=true};
        Reject("editHome",room with{first=18259});
        Change("editHome",room);
        Reject("editHome",room);
        Change("editHome",new{plot,action="surface",type="wall",index=0,objectId=Surface(1).Str("objectId"),first=17960,second=17959});
        Check(Surface(0).Int("first")==17958&&Surface(0).Int("second")==17959&&
            Surface(1).Int("first")==17960&&Surface(1).Int("second")==17959,"room and wall");
        Change("editHome",new{plot,action="rotate"});
        Check(Finishes().GetProperty("paths").GetArrayLength()==2,"rotate");
        Check(Decode().ExportHouse(plot).House.ToJsonString()==Doc().ExportHouse(plot).House.ToJsonString(),"compressed readback");
        Check(File.ReadAllBytes(path).SequenceEqual(source),"source preserved");
        Console.WriteLine("PASS house path grid, bounds, negative subgrids, history, room, wall, rotation and readback");
    }
}
