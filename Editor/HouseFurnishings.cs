using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// Prefabs place furniture in the world. Free builds keep plot-local parts in
// CustomHouseSaveData and business decorations share FieldSaveData with homes.
internal static class HouseFurnishings
{
    const string Block = "FieldSaveData", KeyType = "FieldGimmickSaveDataKey";
    const string Identity = "_fieldGimmickSaveDataKey", Trigger = "_housingPlacedGamePlayTriggerInfoKey";
    sealed record Part(uint gimmick, uint item, ushort group, byte kind);
    public sealed record Row(int index, uint key, string id, double x, double y, double z, double yaw, bool editable, string note);
    sealed record Target(Row Row, SaveField Transform, Quaternion Rotation);

    static InvalidDataException Invalid() => new(Pick("请重新选择住宅内的独立家具，检查位置和角度。",
        "Select a freestanding furnishing in this home and check its position and angle."));

    static uint Number(byte[] raw, SaveField row, string name, string type) =>
        row.ChildFields.Named(name) is { Present: true } f ? checked((uint)f.Scalar(raw, type, 4)) : 0;

    // Count incoming references too. A normal placement owns one key and may
    // reference itself in its tilt constraint. A separate child can point back
    // at the root even when the root carries no child list.
    static void References(byte[] raw, SaveField field, Dictionary<uint, int> counts)
    {
        if (!field.Present) return;
        void Count(uint id)
        {
            if (counts.TryGetValue(id, out int n)) counts[id] = n + 1;
        }
        if (field.TypeName == KeyType)
        {
            if (field.MetaKind == 0) Count((uint)field.Scalar(raw, KeyType, 4));
            else
            {
                var data = raw.AsSpan(field.StartOffset, field.EndOffset - field.StartOffset);
                if (field.MetaKind != 3 || field.MetaSize != 4 || data.Length < 5 || data[0] != 0 ||
                    5 + 4L * BinaryPrimitives.ReadInt32LittleEndian(data[1..]) != data.Length) throw Invalid();
                for (int i = 5; i < data.Length; i += 4)
                    Count(BinaryPrimitives.ReadUInt32LittleEndian(data[i..]));
            }
        }
        foreach (var child in field.ChildFields) References(raw, child, counts);
        foreach (var row in field.ListElements) References(raw, row, counts);
    }

    static bool Independent(byte[] raw, SaveField row, uint id, int references)
    {
        var fields = row.ChildFields;
        const string joints = "_fieldGimmickSaveData_ConstraintList";
        if (fields.Any(f => f.Present && ((f.MetaKind == 6 && f.Name != joints) ||
            f.Name is "_saveRootFieldGimmickSaveDataKey" or "_originSpawnTransform" or "_stageKey" or
                "_levelOriginSceneObjectUuid" or "_housingPlacedRoomTriggerTagHash" or "_isBroken" or "_isLockState")))
            return false;
        var constraints = fields.Named(joints).ListElements;
        return references == 1 + constraints.Length && (constraints.Length == 0 ||
            constraints is [var joint] && Number(raw, joint, Identity, KeyType) == id &&
            joint.ChildFields.Named("_constraintData").ChildTypeName == "BlockTiltConstraintData");
    }

    static SaveField[] OnPlot(byte[] raw, SaveObject[] fields, uint plot) => fields
        .SelectMany(o => o.Fields.Named("_fieldGimmickSaveDataList").Elements("FieldGimmickSaveData"))
        .Where(r => Number(raw, r, Trigger, "GamePlayTriggerInfoKey") == plot).ToArray();

    static Target[] Targets(SaveDocument d, uint plot, string home)
    {
        var shared = new SaveDocument.SharedReads();
        if (plot == 0 || !d.Layout.Blocks.Any(b => b.Name == Block) ||
            !d.ReadHousing(shared).Any(p => p.Key == plot && p.Owned && !p.FreeBuild &&
                p.Kind is HouseKind.Small or HouseKind.Medium or HouseKind.Large &&
                (!DlcContent.Hidden || p.Info.Variable == 0))) return [];
        var fields = shared.Objects(d, Block, (raw, layout) => SaveRecords.ReadObjects(raw, layout, Block));
        var objects = OnPlot(d.blob, fields, plot);
        if (objects.Length == 0) return [];
        var catalog = JsonSerializer.Deserialize<Dictionary<uint, Part>>(
            File.ReadAllBytes(Path.Combine(home, "catalog", "housing-objects.json"))) ?? throw Invalid();
        var byGimmick = catalog.Where(p => p.Value.gimmick != 0).GroupBy(p => p.Value.gimmick)
            .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
        var refs = objects.Select(r => Number(d.blob, r, Identity, KeyType)).Distinct().ToDictionary(id => id, _ => 0);
        foreach (var o in fields)
            foreach (var f in o.Fields) References(d.blob, f, refs);

        return objects.Select((obj, index) =>
        {
            uint id = Number(d.blob, obj, Identity, KeyType);
            uint gimmick = Number(d.blob, obj, "_gimmickInfoKey", "GimmickInfoKey");
            var (key, part) = byGimmick.GetValueOrDefault(gimmick);
            var savedItem = obj.ChildFields.Named("_item");
            uint item = savedItem.Present ? Number(d.blob, savedItem, "_itemKey", "ItemKey") : 0;
            var t = obj.ChildFields.Named("_transform");
            if (t is not { Present: true, TypeName: "Transform", MetaKind: 0, MetaSize: 40 } ||
                t.EndOffset - t.StartOffset != 40) throw Invalid();
            // Transform is scale[3], quaternion XYZW, position XYZ in world metres.
            float F(int i) => BinaryPrimitives.ReadSingleLittleEndian(d.blob.AsSpan(t.StartOffset + i * 4));
            if (!Enumerable.Range(0, 10).All(i => float.IsFinite(F(i)))) throw Invalid();
            var q = new Quaternion(F(3), F(4), F(5), F(6));
            double yaw = Math.IEEERemainder(360 * Math.Atan2(q.Y, q.W) / Math.PI, 360);
            string note = part is not { kind: 7, group: >= 16961 and <= 16978 or 16981 } ||
                item != 0 && part.item != item
                ? Pick("特殊设施或目录未识别的摆设。", "Special facility or unidentified furnishing.")
                : id == 0 || !Independent(d.blob, obj, id, refs[id])
                ? Pick("组合摆设或有关联的部件，请在游戏中移动。", "Move linked or composite furnishings in the game.")
                : Math.Abs(q.LengthSquared() - 1) > 0.001 || Math.Abs(q.X) > 0.001 || Math.Abs(q.Z) > 0.001
                ? Pick("该摆设有倾斜或特殊旋转。", "Tilted or unsupported rotation.") : "";
            var row = new Row(index, key, id.ToString(CultureInfo.InvariantCulture), F(7), F(8), F(9), yaw, note.Length == 0, note);
            return new Target(row, t, q);
        }).ToArray();
    }

    public static Row[] Read(SaveDocument d, uint plot, string home) =>
        Targets(d, plot, home).Select(t => t.Row).ToArray();

    public static void Edit(SaveDocument d, JsonElement a, string home)
    {
        JsonElement Field(string name) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v)
            ? v : throw Invalid();
        uint Key(string name) => Field(name) is { ValueKind: JsonValueKind.Number } v && v.TryGetUInt32(out uint n)
            ? n : throw Invalid();
        double Value(string name) => Field(name) is { ValueKind: JsonValueKind.Number } v &&
            v.TryGetDouble(out double n) && double.IsFinite(n) ? n : throw Invalid();

        uint plot = Key("plot"), index = Key("index"), key = Key("key");
        double x = Value("x"), y = Value("y"), z = Value("z"), yaw = Value("yaw");
        var rows = Targets(d, plot, home);
        if (index >= rows.Length || Field("objectId") is not { ValueKind: JsonValueKind.String } id) throw Invalid();
        var target = rows[index];
        var old = target.Row;
        if (!old.editable || old.key != key || old.id != id.GetString()) throw Invalid();
        // Reject jumps longer than the diagonal of a 28 x 24 metre plot.
        // This does not test furniture collisions or infer the plot's origin.
        double dx = x - old.x, dz = z - old.z;
        if (dx * dx + dz * dz > 28 * 28 + 24 * 24 || Math.Abs(y - old.y) > 20 || yaw is < -360 or > 360)
            throw Invalid();
        byte[] data = (byte[])d.blob.Clone();
        int start = target.Transform.StartOffset;
        void Put(int i, float n) => BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(start + 4 * i), n);
        double angle = Math.IEEERemainder(yaw - old.yaw, 360);
        if (Math.Abs(angle) > 0.000001)
        {
            // A world-Y delta preserves the tiny pitch/roll present on some floors.
            var q = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(angle * Math.PI / 180)) * target.Rotation);
            Put(3, q.X); Put(4, q.Y); Put(5, q.Z); Put(6, q.W);
        }
        Put(7, (float)x); Put(8, (float)y); Put(9, (float)z);
        if (data.AsSpan(start, 40).SequenceEqual(d.blob.AsSpan(start, 40))) return;
        d.Transact(data, [Block], (layout, _) =>
        {
            var after = OnPlot(data, SaveRecords.ReadObjects(data, layout, Block), plot);
            if (after.Length != rows.Length || Number(data, after[index], Identity, KeyType).ToString(CultureInfo.InvariantCulture) != old.id ||
                after[index].ChildFields.Named("_transform").StartOffset != start) throw Invalid();
        });
    }
}
