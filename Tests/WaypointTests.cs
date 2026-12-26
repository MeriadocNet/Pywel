using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class WaypointTests
{
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Travel: " + detail);
    }

    public static void Run(string folder, string home)
    {
        string path = Path.Combine(folder, "save.save");
        GameGuard.Running(path);
        var input = File.ReadAllBytes(path);
        var d = new SaveDocument(path, input, SaveContainer.Decode(input).Blob);
        var map = d.ReadMap();
        var nexus = JsonSerializer.Deserialize<Dictionary<string,uint>>(
            File.ReadAllBytes(Path.Combine(home,"catalog","nexus.json")))!;
        var stones = MapAction.All[22];
        var places = MapAction.All[21];
        Check(nexus.Count == places.Keys.Length && nexus.Keys.ToHashSet().SetEquals(places.Scenes) &&
            nexus.Values.ToHashSet().SetEquals(places.Keys), "one knowledge key for every scene");
        Check(nexus["1000008:303df7afd510d85ed38e464600000000"] == 1000048 &&
              nexus["1000053:41131d7b521174563cc0fcce00000000"] == 1000868, "island and housing aliases");
        var target = nexus.First(p => map.Knowledge.GetValueOrDefault(p.Value) == 0 && !map.Discoveries.ContainsKey(p.Key));
        var second = nexus.First(p => p.Key != target.Key && !map.Discoveries.ContainsKey(p.Key));
        var stone = stones.SceneRoots!.First(p => !map.Discoveries.ContainsKey(p.Key) && map.Progress.Mission.GetValueOrDefault(p.Value)?.State != 5);
        // An older trace edit with no scene, a pivotless scene and an unsolved Cresset.
        d.EditMapState(new() { [target.Value] = 1, [second.Value] = 1 }, [second.Key, stone.Key],
            new() { [stone.Key] = stones.Pivots![stone.Key].ToLowerInvariant() }, [], []);
        var legacy = d.ReadMap();
        var temp = Directory.CreateDirectory(Path.Combine(GameGuard.TestDirectory!, DlcContent.Hidden?"legacy":"legacy-dlc")).FullName;
        var filename = Path.Combine(temp, "save.save");
        File.WriteAllBytes(filename,SaveContainer.Encode(input,d.blob));
        File.Copy(Path.Combine(folder,"lobby.save"),Path.Combine(temp,"lobby.save"));
        var s = new Session(home,backupHome:GameGuard.TestDirectory);
        s.Open(filename);
        SaveDocument Doc()=>s.Active!.Main;
        void Change(string command,object? data=null)
        {
            var request=JsonSerializer.SerializeToNode(data??new{})!.AsObject();
            request["revision"]=s.Revision;
            s.Change(command,JsonSerializer.SerializeToElement(request));
        }
        var before=Doc().BlobSha256;
        var lobby=s.Active!.Lobby!.BlobSha256;
        Check(!RangeTravel.ActiveTraces(legacy,home).Intersect([target.Value,second.Value]).Any() &&
            !RangeTravel.ActiveStones(legacy).Contains(stone.Key), "legacy partial state must not count as active");
        var traces=new[]{target.Value,second.Value};
        Change("repairWaypoints",new{traces, stones=Array.Empty<string>()});
        var fixedMap=Doc().ReadMap();
        Check(traces.All(k=>RangeTravel.ActiveTraces(fixedMap,home).Contains(k)) &&
            legacy.Progress.Matches(fixedMap.Progress) && fixedMap.Discoveries[stone.Key]==legacy.Discoveries[stone.Key],
            "Nexus repair must leave unsolved Cressets alone");
        Change("undo");
        Check(Doc().BlobSha256==before,"single undo of repair");
        Change("repairWaypoints",new{traces,stones=new[]{stone.Key}});
        var after=Doc().BlobSha256;
        byte[] packed=SaveContainer.Encode(input,Doc().blob);
        var reloaded=new SaveDocument(path,packed,SaveContainer.Decode(packed).Blob).ReadMap();
        Check(traces.All(k=>RangeTravel.ActiveTraces(reloaded,home).Contains(k)) &&
            RangeTravel.ActiveStones(reloaded).Contains(stone.Key) && reloaded.Progress.Mission[stone.Value].State==5 &&
            reloaded.Discoveries[stone.Key]==legacy.Discoveries[stone.Key] &&
            legacy.Discoveries.All(p=>p.Key==second.Key || reloaded.Discoveries[p.Key]==p.Value) &&
            legacy.Knowledge.OrderBy(p=>p.Key).SequenceEqual(reloaded.Knowledge.OrderBy(p=>p.Key)) &&
            lobby==s.Active!.Lobby!.BlobSha256,"paired repair, original pivots, unrelated knowledge and lobby");
        foreach(string scene in new[]{target.Key,second.Key})
        {
            var bytes=Convert.FromHexString(reloaded.Discoveries[scene].Pivot!);
            Check(BitConverter.ToSingle(bytes,4)==0 && Math.Abs(BitConverter.ToSingle(bytes,0)) is >0 and <=20 &&
                Math.Abs(BitConverter.ToSingle(bytes,8))<=20,"horizontal local offset");
        }
        Change("undo");
        Check(Doc().BlobSha256==before,"combined undo");
        Change("redo");
        Check(Doc().BlobSha256==after,"combined redo");
        Change("waypoint",new{group=22,scene=stone.Key,action="disable"});
        var disabled=Doc().ReadMap();
        Check(!disabled.Discoveries.ContainsKey(stone.Key) && reloaded.Progress.Matches(disabled.Progress),
            "disable keeps earned challenges");
        Change("waypoint",new{group=21,scene=target.Key,key=target.Value,action="disable"});
        Check(!Doc().ReadMap().Discoveries.ContainsKey(target.Key) && Doc().ReadKnowledge().GetValueOrDefault(target.Value)==0,
            "disable both Nexus flags");
        Change("waypoint",new{group=21,scene=target.Key,key=target.Value,action="enable"});
        Check(RangeTravel.ActiveTraces(Doc().ReadMap(),home).Contains(target.Value),"single enable");
        Check(input.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "original unchanged");
        Console.WriteLine($"PASS {nexus.Count} Nexus mappings, legacy repairs, Cressets, local offsets, undo/redo and packed readback");
    }
}
