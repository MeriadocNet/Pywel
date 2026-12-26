using CDSE.Core.Catalogs;
using static CDSE.Core.Saves.Lang;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    // A pet normally inherits another pet's spawn. For a first pet use only the
    // active MainField transform, never a stale position from an instance.
    private Dictionary<string, object>? PlayerPetSpawn()
    {
        if (!CanAddWorkers || !MercenaryList(blob, Layout).Present || !Layout.Blocks.Any(b => b.Name == "TransformSaveData"))
            return null;
        var schema = Layout.Types.Single(t => t.Name == "MercenarySaveData").Fields;
        if (!schema.Any(f => f is { Name: "_spawnPosition", TypeName: "float3", Kind: 0, Size: 12 }) ||
            !schema.Any(f => f is { Name: "_spawnFieldInfoKey", TypeName: "FieldInfoKey", Kind: 0, Size: 4 }) ||
            !schema.Any(f => f is { Name: "_spawnYaw", TypeName: "float", Kind: 0, Size: 4 })) return null;
        var fields = SaveRecords.Read(blob, Layout, "TransformSaveData").Fields;
        bool Main(SaveField f) => f.Present && f.Scalar(blob, "FieldInfoKey", 4) == 1;
        if (!Main(fields.Named("_lastfieldInfoKey"))) return null;
        var matches = fields.Named("_fieldSaveDataList").Elements("TransformFieldSaveData")
            .Where(r => Main(r.ChildFields.Named("_fieldInfoKey"))).ToArray();
        if (matches is not [var active]) return null;
        var position = active.ChildFields.Named("_position");
        if (position is not { Present: true, TypeName: "float3", MetaSize: 12 } ||
            position.EndOffset - position.StartOffset != 12 ||
            !Enumerable.Range(0, 3).All(i => float.IsFinite(BitConverter.ToSingle(blob, position.StartOffset + i * 4))))
            return null;
        var rotation = active.ChildFields.Named("_rotation");
        float yaw = 0;
        if (rotation.Present)
        {
            if (rotation.TypeName != "quaternion" || rotation.EndOffset - rotation.StartOffset != 16) return null;
            float At(int offset) => BitConverter.ToSingle(blob, rotation.StartOffset + offset);
            float x = At(0), y = At(4), z = At(8), w = At(12);
            if (x * x + y * y + z * z + w * w is not (>= 0.99f and <= 1.01f)) return null;
            yaw = MathF.Atan2(2 * (w * y + x * z), 1 - 2 * (x * x + y * y));
        }
        return new()
        {
            ["_spawnPosition"] = blob[position.StartOffset..position.EndOffset],
            ["_spawnYaw"] = BitConverter.GetBytes(yaw),
            ["_spawnFieldInfoKey"] = BitConverter.GetBytes(1u)
        };
    }

    internal bool CanSpawnFirstPet => PlayerPetSpawn() != null;

    internal void AddFirstPet(uint key)
    {
        var before = ReadCompanions();
        if (before.Any(c => c.Group == "pet") || !PetChoices(before).Contains(key) || PlayerPetSpawn() is not { } spawn)
            throw new InvalidOperationException(Pick("请在主世界存档后再添加首只宠物。", "Save in the main world before adding the first pet."));
        var record = WorkerRecord(key, NewNumbers(1)[0], FieldTime())!;
        AppendCompanion(before, record with { Values = record.Values.Concat(spawn).ToDictionary() }, "Pet verification failed.");
    }

    internal static bool RosterAnimal(Companion companion) => companion.Group is "pet" or "horse" or "special" or "experimental" or "wagon" or "ship";

    // Keep the normal registration list unchanged. Only nonstandard horse /
    // special mount entries and the specific Golden Star test record qualify.
    internal static bool ExperimentalMount(uint key)
    {
        string group = CompanionTypes.Shared.Group(key);
        return group == "experimental" || (group is "horse" or "special" &&
            !GearCatalog.Shared.Addable[group].Contains(key) && !GearCatalog.Shared.Comes.ContainsKey(key));
    }

    internal static bool UniqueMount(uint key) =>
        key == CompanionTypes.GoldenStar || CompanionTypes.Shared.Single.Contains(key);

    internal static uint[] ExperimentalMountChoices(IEnumerable<Companion> roster, IReadOnlySet<uint> installed)
    {
        var present = roster.Select(c => c.Key).ToHashSet();
        return CompanionTypes.Shared.Characters.Keys.Append(CompanionTypes.GoldenStar)
            .Where(key => installed.Contains(key) && ExperimentalMount(key) &&
                (!DlcContent.Hidden || !DlcContent.Shared.Characters.Contains(key)) &&
                (!UniqueMount(key) || !present.Contains(key)))
            .Distinct().OrderByDescending(key => key == CompanionTypes.GoldenStar).ThenBy(key => key).ToArray();
    }

    internal void AddExperimentalMount(uint key, IReadOnlySet<uint> installed)
    {
        var before = ReadCompanions();
        if (!CanAddTo("special") || !ExperimentalMountChoices(before, installed).Contains(key))
            throw new InvalidOperationException(Pick("无法登记此实验性坐骑，请重新核对名单。",
                "This experimental mount cannot be registered. Check the roster again."));
        // No story unlock, spawn, equipment, or main mount changes.
        var record = WorkerRecord(key, NewNumbers(1)[0], FieldTime())!;
        AppendCompanion(before, record, "Experimental mount verification failed.");
    }

    // Evaluate the same restrictions for the picker and the write. Parse quest,
    // faction and shortcut references once for the entire list.
    internal Dictionary<ulong, (string Blocked, int Gear)> AnimalReleaseOptions(Companion[] roster)
    {
        var quests = QuestLinked();
        var workers = FactionWorkers();
        var referenced = ObjectNumbers(["EquipmentSaveData", "MercenaryClanSaveData"], "_reserveItemNo", "_recoveryItemNo");
        var space = BagSpace();
        var rows = MercenaryList(blob, Layout).Elements("MercenarySaveData")
            .ToDictionary(r => r.ChildFields.Named("_mercenaryNo").Scalar(blob, "MercenaryNo", 8));
        var equipment = Items.Where(i => i.Source == ItemSource.Mercenary && i.OwnerSlot == "equipped").ToLookup(i => i.OwnerNumber);
        string Block(Companion c, SaveField[] fields, int count)
        {
            if (DlcContent.Hidden && DlcContent.Shared.Characters.Contains(c.Key))
                return Pick("需要启用扩展内容。", "Enable the expansion to edit this entry.");
            switch (ReleaseBlock(c, quests))
            {
                case "main": return c.Group is "wagon" or "ship"
                    ? Pick("请先在游戏中更换主载具。", "Choose a different main vehicle in game first.")
                    : Pick("请先在游戏中更换主坐骑。", "Choose a different main mount in game first.");
                case "quest": return Pick("剧情专属或任务关联，无法移除。", "Story and quest-linked entries cannot be removed.");
                case "cargo": return Pick("请先清空货舱和携带的物品。", "Empty the cargo and carried items first.");
                case "crew": return Pick("请先在游戏中解除船员岗位。", "Clear ship station assignments in game first.");
                case null: break;
                default: return Pick("此类型无法移除。", "This entry cannot be removed.");
            }
            if (workers.Contains(c.Number) || fields.Any(f => f.Present && f.Name is "_workPlaceFactionNodeKey" or
                    "_fieldNPCSaveDataKey" or "_useItemReserveSlotSaveList" or "_recoveryItemNo") ||
                fields.Named("_lastSummoned") is { Present: true } summoned && summoned.Scalar(blob, "bool", 1) != 0)
                return Pick("该个体仍被召唤或关联其他记录。", "This entry is summoned or linked to other records.");
            var gear = equipment[c.Number];
            if (gear.Count() != count || gear.Any(i => !CanMoveGear(i) || ItemRules.Stack(i.Key) != 1 ||
                !GearCatalog.Shared.CanWear(c.Key, i.Slot, i.Key) || referenced.Contains(i.Number)))
                return Pick("装备存在引用或无法安全转移。", "Gear is linked or cannot be safely transferred.");
            if (count > 0 && space.Used + count > space.Total)
                return Pick($"需在背包留出 {count} 格以接收装备。", $"Free {count} inventory slots to return the gear.");
            return "";
        }
        return roster.Where(RosterAnimal).ToDictionary(c => c.Number, c =>
        {
            var fields = rows[c.Number].ChildFields;
            int count = fields.Named("_equipItemList").Elements("ItemSaveData").Length;
            return (Block(c, fields, count), count);
        });
    }

    // Removing the animal and returning every equipped record is one transaction.
    // The generic RemoveCompanion operation discards equipment with the animal.
    internal void ReleaseAnimal(Companion c)
    {
        var roster = ReadCompanions();
        if (!RosterAnimal(c) || !roster.Contains(c)) throw new InvalidOperationException("Animal selection changed.");
        var (blocked, count) = AnimalReleaseOptions([c])[c.Number];
        if (blocked.Length != 0) throw new InvalidOperationException(blocked);
        if (count == 0) { RemoveCompanion(c); return; }
        Room(InventoryBag, count);
        var gear = CompanionRow(c).ChildFields.Named("_equipItemList").Elements("ItemSaveData");
        var regions = RosterRegions([], c);
        regions.AddRange(AppendRegions(InventoryBag, gear.Select(Movable).ToArray()));
        var candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        var expected = roster.Where(row => row.Number != c.Number);
        var returned = Items.Where(i => i.Source == ItemSource.Mercenary && i.OwnerNumber == c.Number)
            .Select(i => i.Number).ToHashSet();
        Transact(candidate, ["InventorySaveData", "MercenaryClanSaveData"], (layout, after) =>
        {
            var bag = after.Where(i => i.Source == ItemSource.Inventory && i.Bag == InventoryBag).ToArray();
            if (!CompanionRecords(candidate, layout).Select(r => r.Value).SequenceEqual(expected) ||
                !Items.Select(i => (i.Number, i.Key, i.Quantity)).Order().SequenceEqual(after.Select(i => (i.Number, i.Key, i.Quantity)).Order()) ||
                bag.Count(i => returned.Contains(i.Number)) != count || bag.GroupBy(i => i.Slot).Any(g => g.Count() != 1))
                throw new InvalidDataException(Pick("无法验证装备回收结果。", "Could not verify returned equipment."));
        });
    }
}
