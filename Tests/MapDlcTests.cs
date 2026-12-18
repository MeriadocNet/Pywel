using System.IO.Compression;
using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class MapDlcTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("DLC map test failed: " + message);
    }

    // Compare edits with the full RLE grid, independently of the cropped UI overlay.
    static byte[] Decode(SaveDocument doc)
    {
        var codes = doc.ReadMap().Fog.Codes;
        var runs = SaveRecords.Read(doc.blob, doc.Layout, "FogSaveData").Fields.Named("_fogRLESaveData")
            .ChildFields.Named("_lengthList");
        var result = new byte[3488 * 436];
        int offset = 0;
        for (int i = 0; i < codes.Length; i++)
        {
            int length = doc.blob[runs.StartOffset + 5 + i];
            result.AsSpan(offset, length).Fill(codes[i]);
            offset += length;
        }
        Check(offset == result.Length, "fog grid size");
        return result;
    }

    public static void Run(string path, string home)
    {
        var dlc = DlcContent.Shared;
        var session = new Session(home, backupHome: Path.GetDirectoryName(path));
        session.Open(path);
        SaveDocument Doc() => session.Active!.Main;
        void Change(string op, object? args = null)
        {
            var input = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
            input["revision"] = session.Revision;
            session.Change(op, JsonSerializer.SerializeToElement(input));
        }
        T Data<T>(string folder, string name) =>
            JsonSerializer.Deserialize<T>(File.ReadAllBytes(Path.Combine(home, folder, name + ".json")))!;
        var nodes = Data<Dictionary<uint, double[]>>("world", "nodes");
        var regions = Data<Dictionary<uint, double[]>>("world", "regions");
        var points = Data<Dictionary<string, JsonElement>>("catalog", "points");
        var nexus = Data<Dictionary<string, uint>>("catalog", "nexus");
        var traces = MapAction.All[21].Scenes.Where(dlc.Scenes.Contains).ToArray();
        var stones = MapAction.All[22].Scenes.Where(dlc.Scenes.Contains).ToArray();
        Check(traces.Length == 27 && traces.All(t => dlc.Knowledge.Contains(nexus[t])) &&
            stones.Length == 29 && stones.All(s => MapAction.All[22].Pivots!.ContainsKey(s)), "travel IDs and pivots");
        Check(nodes.Keys.Count(dlc.Knowledge.Contains) == 139 && regions.Keys.Count(dlc.Knowledge.Contains) == 16 &&
            MapAction.All[3].Keys.Where(dlc.Knowledge.Contains).All(nodes.ContainsKey), "ocean regions, submerged caves and island nodes");
        Check(points.Keys.Count(dlc.Scenes.Contains) == 710 && points.Where(p => dlc.Scenes.Contains(p.Key))
            .All(p => new MapExtent(true).Contains(p.Value[1].GetDouble(), p.Value[3].GetDouble())), "DLC scenes within bounds");

        string trace = traces.Single(t => points[t][4].GetString() == "AbyssRuins_Ocean_0002_DLC01");
        string stone = stones.First(s => points[s][3].GetSingle() < -7700);
        float x = points[trace][1].GetSingle(), z = points[trace][3].GetSingle();
        var ground = new Ground(Path.Combine(home, "world", "ground.bin"));
        Check(Math.Abs(ground.Sample(x, z).Y - 370) < 2, "DLC terrain at an island waypoint");
        string original = Doc().BlobSha256;
        byte[] before = Decode(Doc());
        bool learned = Doc().ReadKnowledge().GetValueOrDefault(nexus[trace]) > 0;
        Change("rangeTravel", new { x, z, radius = 50, action = "invert" });
        Check((Doc().ReadKnowledge().GetValueOrDefault(nexus[trace]) > 0) != learned &&
            Decode(Doc()).AsSpan().SequenceEqual(before), "area waypoint edit independent of ocean fog");
        Change("undo");
        Check(Doc().BlobSha256 == original, "undo area travel");

        var mask = new byte[2160 * 270];
        var expected = (byte[])before.Clone();
        foreach (var (col, row) in new[] { (0, 0), (2159, 0), (2159, 2159), (0, 2159), (368, 1904) })
        {
            mask[row * 270 + col / 8] |= (byte)(1 << (col % 8));
            int bit = (row + 1148) * 3488 + col + 875;
            expected[bit / 8] ^= (byte)(1 << (bit % 8));
        }
        using var buffer = new MemoryStream();
        using (var stream = new ZLibStream(buffer, CompressionLevel.Optimal, true)) stream.Write(mask);
        var edit = new { mask = Convert.ToBase64String(buffer.ToArray()), mode = "invert",
            travel = new[] { nexus[trace] }, stones = new[] { stone } };
        Change("fogEdit", edit);
        Check(Decode(Doc()).AsSpan().SequenceEqual(expected) && Doc().ReadMap().Discoveries.ContainsKey(stone) &&
            Doc().ReadKnowledge().GetValueOrDefault(nexus[trace]) > 0, "DLC mask corners and both travel types");
        string edited = Doc().BlobSha256;
        Change("undo");
        Check(Doc().BlobSha256 == original, "one undo for the entire stroke");
        Change("redo");
        Check(Doc().BlobSha256 == edited, "redo stroke");
        var packed = SaveContainer.Encode(File.ReadAllBytes(path), Doc().blob);
        var reopened = new SaveDocument(path, packed, SaveContainer.Decode(packed).Blob);
        Check(reopened.BlobSha256 == edited && Decode(reopened).AsSpan().SequenceEqual(expected), "DLC map compressed round trip");

        session.Open(path);
        foreach (int group in new[] { 0, 1, 3, 8, 9, 18, 21, 22 })
        {
            var action = MapAction.All[group];
            string scene = action.Scenes.FirstOrDefault(dlc.Scenes.Contains) ?? "";
            uint key = group == 21 ? nexus[scene] : action.Keys.FirstOrDefault(dlc.Knowledge.Contains);
            Change("marker", new { group, scene, key });
            Check(action.Mode == "icons" ? Doc().ReadMap().Discoveries.ContainsKey(scene) :
                Doc().ReadKnowledge().GetValueOrDefault(key) > 0, $"DLC marker group {group}");
        }
        Check(Decode(Doc()).AsSpan().SequenceEqual(before), "discovery edits preserve fog");

        // A base-mode session must reject the expansion even if accidentally
        // given the wrong catalog. Never change a live session's mode in the UI.
        try
        {
            DlcContent.Hidden = true;
            session = new Session(home, backupHome: Path.GetDirectoryName(path));
            session.Open(path);
            void Reject(string op, object data)
            {
                try { Change(op, data); }
                catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or ArgumentOutOfRangeException)
                {
                    Check(Doc().BlobSha256 == original, "base game atomic refusal");
                    return;
                }
                throw new InvalidOperationException("Unexpected DLC map action in base mode: " + op);
            }
            Reject("rangeTravel", new { x, z, radius = 50, action = "enable" });
            Reject("fogEdit", edit);
            Reject("paint", new { x, z, radius = 50, reveal = true });
            Reject("marker", new { group = 21, scene = trace, key = nexus[trace] });
            Reject("fogEdit", new { toggle = Convert.ToBase64String(new byte[1200 * 150]), travel = Array.Empty<uint>(), stones = new[] { stone } });
        }
        finally { DlcContent.Hidden = false; }
        Console.WriteLine("PASS 710 DLC scenes, 139 nodes, 16 regions, extended fog, ground, waypoints, undo and mode isolation");
    }
}
