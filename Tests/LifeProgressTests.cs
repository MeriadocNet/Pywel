using System.Text.Json;
using CDSE.Core.Saves;
using CDSE.Core.Catalogs;
using Pywel;

internal static class LifeProgressTests
{
    static void Check(bool ok,string name){ if(!ok)throw new Exception("LifeProgress tests "+name); }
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
        JsonElement Info(string kind)=>Json(s.Read("progress",Json(new{kind})));
        string original=Doc().BlobSha256;
        var hero=Info("heroes").GetProperty("rows").EnumerateArray().First(p=>p.GetProperty("main").GetBoolean()&&p.GetProperty("hp").ValueKind==JsonValueKind.String);
        var health=new{kind="heroes",key=hero.Key(),number=hero.Str("number"),hp=hero.Str("hp")=="1234"?"1233":"1234"};
        Reject("editProgress",health with{hp="0"});
        Change("editProgress",health);
        Check(Info("heroes").GetProperty("rows").EnumerateArray().Single(r=>r.Key()==health.key).Str("hp")==health.hp,"hero HP");
        Change("undo");Check(Doc().BlobSha256==original,"revert hero HP");

        using var file=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(home,"catalog","play-guides.json")));
        var guides=file.RootElement.EnumerateObject().Where(p=>p.Value.GetProperty("journal").GetBoolean()).Select(p=>uint.Parse(p.Name)).ToArray();
        var before=Doc().ReadPlayGuides();
        bool use=guides.Except(before).Any();
        var toggle=new{kind="guides",keys=guides,register=use};
        Reject("editProgress",toggle with{keys=[guides[0],guides[0]]});
        Change("editProgress",toggle);
        Check(use?guides.All(Doc().ReadPlayGuides().Contains):!guides.Intersect(Doc().ReadPlayGuides()).Any(),"bulk guide flags");
        var all=Doc().BlobSha256;
        Change("undo");Check(Doc().BlobSha256==original,"guide undo");
        Change("redo");Check(Doc().BlobSha256==all,"guide redo");
        var fish=Doc().ReadFishing().Where(x=>x.Fish.RecordSupported&&(!DlcContent.Hidden||!DlcContent.Shared.Knowledge.Contains(x.Fish.Key))).OrderByDescending(x=>x.Level).First();
        uint fishKey=fish.Fish.Key;
        if(fish.Level==0)Change("editProgress",new{kind="journal",root=4,keys=new[]{fishKey},action="learn"});
        var size=new{kind="fishing",key=fishKey,action="size",allowFirst=true,size=222.5};
        if(Doc().CanStartFishingRecords)Reject("editProgress",size with{allowFirst=false});
        Reject("editProgress",size with{size=1001});
        Change("editProgress",size);
        Check(Doc().ReadFishing().Single(f=>f.Fish.Key==fishKey).Size==size.size,"catch");
        Change("editProgress",new{kind="fishing",key=fishKey,action="remove"});
        Check(Doc().ReadFishing().Single(f=>f.Fish.Key==fishKey).Size==null,"remove catch");
        Change("undo");
        var catalog=GearCatalog.Shared;
        var info=Info("dyes");
        var sample=info.GetProperty("rows").EnumerateArray().First(x=>x.GetProperty("slots").GetArrayLength()>=2);
        var parts=catalog.PartsOf(sample.Key());
        var color=new{index=sample.Int("index"),key=sample.Key(),serial=sample.Str("serial"),action="paint",rgb="233d57",
            slots=parts,group=catalog.ColorGroups.Keys.First(),texture=2,grime=20,hideSymbol=true,allowFirst=true};
        if(Doc().CanStartDyes)Reject("dyeGear",color with{allowFirst=false});
        Reject("dyeGear",color with{serial="0"});
        Reject("dyeGear",color with{rgb="?",grime=150});
        Change("dyeGear",color);
        var painted=Doc().BlobSha256;
        Change("dyeGear",color with{slots=[parts[0]],action="clear"});
        Change("undo");
        Check(painted==Doc().BlobSha256,"dye undo");
        var verified=Decode();
        var dyed=verified.ReadDyes().Single(e=>e.Item.Key==color.key&&e.Item.Number.ToString()==color.serial);
        Check(parts.All(k=>dyed.Parts.Any(part=>part.Part==k&&part.R==35&&part.G==61&&part.B==87&&part.Grime==20&&part.HideSymbol)),
            "dye readback");
        Check(verified.ReadFishing().Single(f=>f.Fish.Key==fishKey).Size==size.size,"catch readback");
        Check(File.ReadAllBytes(path).SequenceEqual(source),"source preserved");
        Console.WriteLine("PASS life, hero stats, guide batch, fish sizes, dye, rejection paths, undo and compressed readback");
    }
}
