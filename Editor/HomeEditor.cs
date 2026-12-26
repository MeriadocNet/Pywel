using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static partial class HomeEditor
{
    const string Objects = "_housingObjectSaveDataList";
    const string Transform = "_localTransform";
    const string Key = "_housingObjectKey";
    sealed record Definition(int kind, uint item);
    static Dictionary<uint, Definition> Catalog(string home) =>
        JsonSerializer.Deserialize<Dictionary<uint, Definition>>(File.ReadAllBytes(Path.Combine(home,"catalog","housing-objects.json"))) ?? throw Invalid();
    static InvalidDataException Invalid() => new(Pick("住宅、部件或位置已变化，请重新选择。", "The plot, part or position is invalid or has changed. Select it again."));
    static HousingPlot[] Sites(SaveDocument d) => d.ReadHousing()
        .Where(p=> !DlcContent.Hidden || p.Info.Kliff).ToArray();
    static HousingPlot Plot(SaveDocument d, uint key) => Sites(d).SingleOrDefault(p=>p.Key==key) ?? throw Invalid();
    static string Fingerprint(JsonObject part) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(part)));
    static int Int(JsonObject row,string field) => SaveDocument.OptionalInt(row,field);
    static double Angle(Quaternion q) => Math.Atan2(2*(q.W*q.Y+q.X*q.Z),1-2*(q.Y*q.Y+q.X*q.X))*180/Math.PI;
    static float[] Values(JsonObject row)
    {
        if (row[Transform] is not JsonArray {Count:10} a) throw Invalid();
        return a.Select(x=>x is JsonValue v && v.TryGetValue<float>(out var n) && float.IsFinite(n) ? n : throw Invalid()).ToArray();
    }
    static Quaternion Q(float[] t) => new(t[3],t[4],t[5],t[6]);
    static bool Decor(JsonObject p) => Int(p,"_placementType")==0;
    static readonly string[] Lists = [Objects,"_fenceHousingObjectSaveDataList","_roofHousingObjectSaveDataList","_stairHousingObjectSaveDataList","_curvedWallHousingObjectSaveDataList"];
    static IEnumerable<object> Parts(HouseLayout layout, Dictionary<uint, Definition> catalog)
    {
        foreach (string list in Lists)
        {
            if (layout.House[list] is not JsonArray rows) continue;
            for(int index=0;index<rows.Count;index++)
            {
                if (rows[index] is not JsonObject elem) continue;
                var part = list==Objects ? elem : elem["_housingObjectSaveData"] as JsonObject;
                if (part?[Transform] is not JsonArray {Count:10}) continue;
                float[] t=Values(part);
                uint key=checked((uint)Int(part,Key));
                bool editable=list==Objects && Decor(part) && catalog.GetValueOrDefault(key)?.kind==7 && Q(t).LengthSquared() is > .98f and < 1.02f;
                yield return new {index,key,id=Fingerprint(part),list,editable,x=t[7],y=t[8],z=t[9],yaw=Angle(Q(t)),
                    floor=Int(part,"_floor"),min=SaveDocument.Ints(part,"_minLocalIndex",3),max=SaveDocument.Ints(part,"_maxLocalIndex",3)};
            }
        }
    }
    public static object Read(SaveDocument d,string home,JsonElement a)
    {
        var sites=Sites(d);
        uint wanted=a.TryGetProperty("plot",out var v)?v.GetUInt32():0;
        var current=sites.FirstOrDefault(p=>p.Key==wanted) ?? sites.FirstOrDefault(p=>p.FreeBuild) ?? sites.FirstOrDefault();
        object[] rows=[];
        object? finishes=null;
        if (current is {FreeBuild:true})
        {
            var plan=d.ExportHouse(current.Key);
            var catalog=Catalog(home);
            rows=Parts(plan,catalog).ToArray();
            if(!DlcContent.Hidden) finishes=Finishes(plan,catalog);
        }
        else if(current is {Owned:true,Placed:>0}) rows=HouseFurnishings.Read(d,current.Key,home).Cast<object>().ToArray();
        return new { selected=current?.Key, rows, finishes, limit=HouseCounts.PlacedLimit, plots=sites.Select(p=>new{
            key=p.Key,knowledge=p.Info.NameKnowledge,kind=p.Kind.ToString(),p.Active,p.CanActivate,p.FreeBuild,
            canImport=p.CanImport && !DlcContent.Hidden,canRotate=p.FreeBuild && !DlcContent.Hidden && SaveDocument.RotationBlock(p)==null,
            p.Counts,placed=p.FreeBuild?p.Counts.Placed:p.Placed
        })};
    }
    static HouseLayout Decode(string data) => HouseFiles.Read(Convert.FromBase64String(data));
    public static object Inspect(string path)
    {
        if (new FileInfo(path).Length>40*1024*1024) throw new InvalidDataException(Pick("布局文件过大。","Layout file too large."));
        var data=File.ReadAllBytes(path);
        var layout=HouseFiles.Read(data);
        if(layout.LeftOut?.Any==true || layout.BeyondBox>0 || layout.Counts.OverLimit)
            throw new InvalidDataException(Pick("布局超出地块、件数限制或含无法完整导入的组件。","The layout exceeds plot or object limits or cannot be imported without loss."));
        return new {data=Convert.ToBase64String(data),name=Path.GetFileName(path),layout.Counts,layout.GameVersion,layout.SourcePlot};
    }
    public static void Export(SaveDocument d,uint plot,string path)
    {
        if(!Plot(d,plot).FreeBuild || !path.EndsWith(".cdse",StringComparison.OrdinalIgnoreCase)) throw Invalid();
        HouseFiles.Write(path,d.ExportHouse(plot));
    }

    public static void Edit(SaveDocument d, JsonElement a,string home)
    {
        uint plot=a.Key("plot");
        var target=Plot(d,plot);
        string operation=a.Str("action");
        if(operation=="prefab") {
            if(target.FreeBuild || !target.Owned) throw Invalid();
            HouseFurnishings.Edit(d,a,home);
            return;
        }
        if(DlcContent.Hidden) throw Invalid();
        if(operation=="activate" && target.CanActivate) { d.ActivatePlots([plot]);return; }
        if(!target.CanImport || !target.Active) throw Invalid();
        if(operation=="rotate" && target.FreeBuild){ d.RotateHouse(plot);return; }
        if(operation=="import" || operation=="copy")
        {
            var layout=operation=="import" ? Decode(a.Str("data")) :
                a.Key("source")!=plot && Plot(d,a.Key("source")).FreeBuild ? d.ExportHouse(a.Key("source")) : throw Invalid();
            if(layout.LeftOut?.Any==true) throw Invalid();
            if(operation=="import") _=Parts(layout,Catalog(home)).ToArray();
            d.ImportHouse(plot,layout);
            return;
        }
        if(operation=="create" && !target.FreeBuild)
        {
            d.ImportHouse(plot,new HouseLayout(new JsonObject(),plot,null,"pywel"));
            return;
        }
        if(!target.FreeBuild) throw Invalid();
        if(operation is "paths" or "surface")
        {
            var plan=d.ExportHouse(plot);
            if(operation=="paths") PaintPaths(plan.House,a,Catalog(home));
            else FinishSurface(plan.House,a,Catalog(home));
            d.ImportHouse(plot,plan with {House=JsonNode.Parse(plan.House.ToJsonString())!.AsObject()});
            return;
        }
        if(operation is not ("add" or "move" or "duplicate" or "remove")) throw Invalid();
        var design=d.ExportHouse(plot);
        if(design.House[Objects]==null) design.House[Objects]=new JsonArray();
        var parts=design.House[Objects]!.AsArray();
        uint key=a.Key();
        if(Catalog(home).GetValueOrDefault(key)?.kind!=7) throw Invalid();
        JsonObject part;
        if(operation=="add")
        {
            part=new JsonObject { ["$type"]="HousingObjectSaveData",[Key]=checked((int)key),
                ["_textureHousingObjectKeyList"]=new JsonArray(0,0),[Transform]=new JsonArray(1f,1f,1f,0f,0f,0f,1f,0f,0f,0f) };
            parts.Add(part);
        }
        else
        {
            int index=a.Int("index");
            if(index<0 || index>=parts.Count || parts[index] is not JsonObject existing ||
                Int(existing,Key)!=key || Fingerprint(existing)!=a.Str("objectId") || !Decor(existing)) throw Invalid();
            if(operation=="remove")
            {
                parts.RemoveAt(index);
                if(parts.Count==0) design.House.Remove(Objects);
                d.ImportHouse(plot,design);
                return;
            }
            part=existing;
            if(operation=="duplicate") {part=(JsonObject)part.DeepClone();parts.Add(part);}
        }
        var t=Values(part);
        float Number(string name,float min,float max) => a.GetProperty(name).TryGetSingle(out float f) &&
            float.IsFinite(f) && f>=min && f<=max ? f : throw Invalid();
        float x=Number("x",-14,14),y=Number("y",-20,20),z=Number("z",-12,12),yaw=Number("yaw",-360,360);
        int floor=a.Int("floor");
        if(floor is < -10 or > 10) throw Invalid();
        var q=Q(t);
        if(q.LengthSquared() is < .98f or > 1.02f) throw Invalid();
        var delta=Math.IEEERemainder(yaw-Angle(q),360);
        if(Math.Abs(delta)>.001)
        {
            q=Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY,(float)(delta*Math.PI/180))*q);
            t[3]=q.X;t[4]=q.Y;t[5]=q.Z;t[6]=q.W;
            if(!SaveDocument.Hangs((int)key)) part["_rotationStep"]=((int)Math.Round(yaw/45)+8)%8;
        }
        foreach(string field in new[]{"_minLocalIndex","_maxLocalIndex"})
        {
            if(part[field] is not JsonArray)continue;
            int[] grid=SaveDocument.Ints(part,field,3);
            float[] next=[x,y,z];
            for(int i=0;i<3;i++)grid[i]=checked(grid[i]+(int)(Math.Round(next[i]*2)-Math.Round(t[7+i]*2)));
            part[field]=JsonSerializer.SerializeToNode(grid);
        }
        t[7]=x;t[8]=y;t[9]=z;
        part[Transform]=JsonSerializer.SerializeToNode(t);
        if(floor!=0)part["_floor"]=floor;else part.Remove("_floor");
        d.ImportHouse(plot,design with {House=JsonNode.Parse(design.House.ToJsonString())!.AsObject()});
    }
}
