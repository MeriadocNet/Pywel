using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;
internal static class KukuPotTests
{
    public static void Run(string folder,string home)
    {
        string path=Path.Combine(folder,"save.save");
        GameGuard.Running(path);
        var s=new Session(home,backupHome:GameGuard.TestDirectory);
        s.Open(path);
        SaveDocument Doc()=>s.Active!.Main;
        void Check(bool ok){if(!ok) throw new Exception("Kuku Pot validation");}
        void Add(uint key,int value,bool riskAccepted=true)=>s.Change("add",JsonSerializer.SerializeToElement(new{key,value,bag=13,riskAccepted,revision=s.Revision}));
        void Reject(uint key,int count,bool accepted=true){
            var before=(s.Revision,Doc().BlobSha256);
            try{Add(key,count,accepted);}
            catch(Exception e) when(e is InvalidDataException or InvalidOperationException or ArgumentOutOfRangeException){
                Check(before==(s.Revision,Doc().BlobSha256));return;
            }
            throw new Exception("Accepted invalid Kuku Pot edit");
        }
        var cfg=JsonSerializer.SerializeToElement(s.Read("config",JsonSerializer.SerializeToElement(new{})));
        var keys=cfg.GetProperty("kukuPotItems").Deserialize<HashSet<uint>>()!;
        Check(keys.Count==133 && new uint[]{1002782,1002063,1003633,1000451,111005}.All(keys.Contains));
        Reject(410011,1);Reject(53016,1);Reject(1002782,1,false);Reject(1002063,12001);
        if(!Doc().HasKukuPotBag || Doc().BagSpace(13).Used>234)return;
        var source=File.ReadAllBytes(path);string original=Doc().BlobSha256;
        var other=Doc().Items.Where(i=>i.Bag!=13).Select(i=>(i.Key,i.Number,i.Quantity)).ToArray();
        ulong Count(SaveDocument doc)=>doc.Items.Where(i=>i.Bag==13 && i.Key==1002782).Aggregate(0UL,(sum,i)=>sum+i.Quantity);
        ulong prev=Count(Doc());
        Add(1002782,8);Add(1002782,3);Add(1003633,2);Add(1000451,1);
        var bytes=SaveContainer.Encode(source,Doc().blob);
        var after=new SaveDocument(path,bytes,SaveContainer.Decode(bytes).Blob);
        Check(Count(after)==prev+11 && after.Items.Where(i=>i.Bag!=13).Select(i=>(i.Key,i.Number,i.Quantity)).SequenceEqual(other));
        Check(after.Items.Any(i=>i.Bag==13 && i.Key==1000451));
        for(int i=0;i<4;i++)s.Change("undo",JsonSerializer.SerializeToElement(new{revision=s.Revision}));
        Check(Doc().BlobSha256==original);
        Console.WriteLine("PASS Kuku Pot, 133-item selector, new rows, stacking, charged gear, capacity, readback and undo");
    }
}
