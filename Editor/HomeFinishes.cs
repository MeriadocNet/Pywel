using System.Text.Json;
using System.Text.Json.Nodes;
using CDSE.Core.Saves;

namespace Pywel;

internal static partial class HomeEditor
{
    const string Rooms = "_customHouseRoomSaveDataList", Paths = "_housingPlacedPathSubGridSaveDataList";
    const string Cells = "_placedHousingObjectKeyList", Materials = "_textureHousingObjectKeyList";
    const string FloorMaterial = "_floorTextureHousingObjectKey", CeilingMaterial = "_ceilingTextureHousingObjectKey";
    const int HalfW = SaveDocument.BoxHalfX, HalfH = SaveDocument.BoxHalfZ;

    static IEnumerable<(int X,int Z,JsonObject Grid)> Grids(JsonObject design)
    {
        if (design[Paths] == null) yield break;
        var seen = new HashSet<(int,int)>();
        foreach (var node in design[Paths]!.AsArray())
        {
            if (node is not JsonObject grid || grid[Cells] is not JsonArray { Count:64 }) throw Invalid();
            int[] at = SaveDocument.Ints(grid,"_subGridIndex",2);
            if (!seen.Add((at[0],at[1]))) throw Invalid();
            yield return (at[0],at[1],grid);
        }
    }

    static bool InYard(int x,int z) => x >= -HalfW && x < HalfW && z >= -HalfH && z < HalfH;

    static object Finishes(HouseLayout plan,Dictionary<uint, Definition> catalog)
    {
        var design=plan.House;
        var paths=new List<int[]>();
        foreach (var (x,z,grid) in Grids(design))
        {
            int[] cells=SaveDocument.Ints(grid,Cells,64);
            for(int i=0;i<64;i++)
            {
                if (cells[i]==0) continue;
                int gx=checked(x*8+i%8),gz=checked(z*8+i/8);
                if (InYard(gx,gz)) paths.Add([gx,gz,cells[i]]);
            }
        }
        var surfaces=new List<object>();
        if(design[Rooms] is JsonArray rooms)
            for(int i=0;i<rooms.Count;i++)
            {
                var room=rooms[i]!.AsObject();
                int[] at=SaveDocument.Ints(room,"_localAnchorIndex",2);
                surfaces.Add(new {type="room",index=i,objectId=Fingerprint(room),floor=Int(room,"_floor"),
                    x=at[0]*.5,z=at[1]*.5,first=Int(room,FloorMaterial),second=Int(room,CeilingMaterial),
                    ceiling=room["_hasCeiling"]?.GetValue<bool>()??true});
            }
        if(design[Objects] is JsonArray parts)
            for(int i=0;i<parts.Count;i++)
            {
                var part=parts[i]!.AsObject();
                int key=Int(part,Key);
                if (key<=0 || catalog.GetValueOrDefault((uint)key)?.kind!=2 || part[Materials] is not JsonArray {Count:2} ||
                    part[Transform] is not JsonArray {Count:10}) continue;
                int[] materials=SaveDocument.Ints(part,Materials,2);
                var t=Values(part);
                surfaces.Add(new {type="wall",index=i,key,objectId=Fingerprint(part),floor=Int(part,"_floor"),
                    x=t[7],z=t[9],first=materials[0],second=materials[1]});
            }
        return new {halfW=HalfW,halfH=HalfH,paths,surfaces};
    }

    // Use arithmetic shifts so the tile just below zero belongs to subgrid -1.
    // Never recreate a subgrid wholesale or change cells outside the selected area.
    static void PaintPaths(JsonObject design, JsonElement a, Dictionary<uint,Definition> catalog)
    {
        var tiles=a.GetProperty("tiles");
        if (tiles.ValueKind!=JsonValueKind.Array || tiles.GetArrayLength() is 0 or > 4*HalfW*HalfH) throw Invalid();
        var rows=Grids(design).ToDictionary(e=>(e.X,e.Z),e=>e.Grid);
        var seen=new HashSet<(int,int)>();
        var touched=new HashSet<JsonObject>();
        if (design[Paths]==null) design[Paths]=new JsonArray();
        var list=design[Paths]!.AsArray();
        foreach (var tile in tiles.EnumerateArray())
        {
            if(tile.ValueKind!=JsonValueKind.Array || tile.GetArrayLength()!=3 || !tile[0].TryGetInt32(out int x) ||
                !tile[1].TryGetInt32(out int z) || !tile[2].TryGetUInt16(out ushort key) || !InYard(x,z) ||
                !seen.Add((x,z)) || key!=0 && catalog.GetValueOrDefault(key)?.kind!=14) throw Invalid();
            int tx=x>>3,tz=z>>3;
            if(!rows.TryGetValue((tx,tz),out var grid))
            {
                if(key==0) continue;
                grid=new JsonObject {["$type"]="HousingPlacedPathSubGridSaveData",
                    [Cells]=new JsonArray(Enumerable.Range(0,64).Select(_=>(JsonNode)0).ToArray())};
                if(tx!=0||tz!=0) grid["_subGridIndex"]=new JsonArray(tx,tz);
                list.Add(grid);
                rows.Add((tx,tz),grid);
            }
            grid[Cells]!.AsArray()[(z&7)*8+(x&7)]=(int)key;
            touched.Add(grid);
        }
        foreach(var grid in touched)
            if(SaveDocument.Ints(grid,Cells,64).All(c=>c==0)) list.Remove(grid);
        if(list.Count==0) design.Remove(Paths);
    }

    static void FinishSurface(JsonObject design, JsonElement a, Dictionary<uint,Definition> catalog)
    {
        bool room=a.Str("type") switch { "room"=>true,"wall"=>false,_=>throw Invalid() };
        int index=a.Int("index");
        if (design[room?Rooms:Objects] is not JsonArray objects || index<0 || index>=objects.Count ||
            objects[index] is not JsonObject row || Fingerprint(row)!=a.Str("objectId")) throw Invalid();
        if (!room && (catalog.GetValueOrDefault(checked((uint)Int(row,Key)))?.kind!=2 || row[Materials] is not JsonArray {Count:2}))
            throw Invalid();
        int[] old=room?[Int(row,FloorMaterial),Int(row,CeilingMaterial)]:SaveDocument.Ints(row,Materials,2);
        int Read(string name,int original)
        {
            if(!a.GetProperty(name).TryGetUInt16(out ushort key) ||
                key!=original && key!=0 && catalog.GetValueOrDefault(key)?.kind!=4) throw Invalid();
            return key;
        }
        int first=Read("first",old[0]),second=Read("second",old[1]);
        if(!room) {row[Materials]=new JsonArray(first,second);return;}
        bool ceiling=a.GetProperty("ceiling").GetBoolean();
        if(!ceiling && second!=old[1] && second!=0) throw Invalid();
        void Set(string name,int key){ if(key==0) row.Remove(name); else row[name]=key; }
        Set(FloorMaterial,first);
        Set(CeilingMaterial,second);
        if(ceiling) row.Remove("_hasCeiling"); else row["_hasCeiling"]=false;
    }
}
