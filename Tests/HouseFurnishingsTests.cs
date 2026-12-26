using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class HouseFurnishingsTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("House furnishings: " + message);
    }

    public static void Run(string folder, string home)
    {
        var path = Path.Combine(folder, "save.save");
        GameGuard.Running(path);
        var source = File.ReadAllBytes(path);
        SaveDocument Load(byte[] bytes) => new(path, bytes, SaveContainer.Decode(bytes).Blob);
        var d = Load(source);
        var original = (byte[])d.blob.Clone();
        var plots = d.ReadHousing();
        Check(HouseFurnishings.Read(d, 0, home).Length == 0, "zero plot");
        int checkedHomes = 0;
        foreach (var p in plots.Where(p => p.Owned && !p.FreeBuild && p.Placed > 0))
        {
            uint plot = p.Key;
            var before = HouseFurnishings.Read(d, plot, home);
            Check(before.Length <= p.Placed && before.Select((r, i) => r.index == i &&
                double.IsFinite(r.yaw) && (r.editable ? r.key > 0 && r.note == "" : r.note.Length > 0)).All(v => v),
                "placement identity and status");
            if (before.FirstOrDefault(r => r.editable) is not { } row) continue;
            checkedHomes++;
            void Edit(object payload) => HouseFurnishings.Edit(d, JsonSerializer.SerializeToElement(payload), home);
            void Reject(object payload)
            {
                var state = (d.BlobSha256, d.Position);
                try { Edit(payload); }
                catch (InvalidDataException)
                {
                    Check(state == (d.BlobSha256, d.Position), "rejected input changed the document");
                    return;
                }
                throw new InvalidOperationException("Unexpectedly accepted an invalid furniture edit.");
            }
            var move = new { plot, row.index, objectId = row.id, row.key, x = row.x + 0.25, y = row.y + 0.125, z = row.z - 0.5, yaw = 35.0 };
            Reject(move with { plot = 0u });
            Reject(move with { index = int.MaxValue });
            Reject(move with { objectId = row.id + "1" });
            Reject(move with { key = 0u });
            Reject(move with { x = row.x + 1024 });
            Reject(move with { y = row.y - 100 });
            Reject(move with { yaw = 361 });
            if (before.FirstOrDefault(r => !r.editable) is { } linked)
                Reject(move with { index = linked.index, objectId = linked.id, key = linked.key,
                    x = linked.x + 0.25, y = linked.y, z = linked.z });
            Edit(new { plot, row.index, row.key, objectId = row.id, row.x, row.y, row.z, row.yaw });
            Check(d.Position == 0 && original.AsSpan().SequenceEqual(d.blob), "same position created an edit");

            var target = SaveRecords.ReadObjects(d.blob, d.Layout, "FieldSaveData")
                .SelectMany(f => f.Fields.Named("_fieldGimmickSaveDataList").Elements("FieldGimmickSaveData"))
                .Where(f => f.ChildFields.Named("_housingPlacedGamePlayTriggerInfoKey") is { Present: true } key &&
                    key.Scalar(d.blob, "GamePlayTriggerInfoKey", 4) == plot)
                .ElementAt(row.index).ChildFields.Named("_transform");
            Edit(move);
            Check(d.Position == 1 && d.blob.Length == original.Length &&
                d.blob.AsSpan(0, target.StartOffset + 12).SequenceEqual(original.AsSpan(0, target.StartOffset + 12)) &&
                d.blob.AsSpan(target.EndOffset).SequenceEqual(original.AsSpan(target.EndOffset)),
                "non-transform fields or scale changed");
            var reopened = Load(SaveContainer.Encode(source, d.blob));
            var after = HouseFurnishings.Read(reopened, plot, home);
            var moved = after[row.index];
            Check(moved.id == row.id && moved.key == row.key && moved.editable &&
                moved.x == (float)move.x && moved.y == (float)move.y && moved.z == (float)move.z &&
                Math.Abs(moved.yaw - move.yaw) < 0.001, "position or angle did not survive reopening");
            Check(plots.SequenceEqual(reopened.ReadHousing()) &&
                before.Where(r => r.id != row.id).SequenceEqual(after.Where(r => r.id != row.id)), "other placements changed");
            d.MoveTo(0);
            Check(d.blob.AsSpan().SequenceEqual(original), "undo");
            d.MoveTo(1);
            Check(d.blob.AsSpan().SequenceEqual(reopened.blob), "redo");
            d.MoveTo(0);
        }
        Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(source), "input file changed");
        Console.WriteLine(checkedHomes == 0 ? "SKIP no movable prefab furniture in sample" :
            $"PASS furniture movement, rotation, isolation and undo in {checkedHomes} prefab homes");
    }
}
