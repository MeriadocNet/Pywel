using System.Buffers.Binary;
using CDSE.Core.Catalogs;

internal sealed class Equipment(Dictionary<uint, ClientRecord> items,
    Dictionary<uint, ClientRecord> statuses, Dictionary<uint, ClientRecord> buffs)
{
    public Dictionary<uint, Dictionary<string, int>[]> Data { get; } = new();

    // Preserve the original enchant limit even if a level has no displayable stats.
    public int? Read(uint key, ClientRecord row, int start)
    {
        var levels = ClientTables.EnchantLevels(row, start, statuses, items);
        if (levels is null)
        {
            var fixedStats = FixedStats(row, start);
            if (fixedStats.Count > 0) Data.Add(key, [fixedStats]);
            return null;
        }

        var result = levels.Select(level =>
        {
            var stats = new Dictionary<string, int>();
            foreach (var entry in level!["stats"]!.AsArray())
                AddStat(stats, statuses[entry!["key"]!.GetValue<uint>()].Name,
                    entry["kind"]!.GetValue<string>(), entry["value"]!.GetValue<long>());
            return stats;
        }).ToArray();
        if (result.Any(stats => stats.Count > 0)) Data.Add(key, result);
        return levels.Count - 1;
    }

    // DDD / DPV are stored in thousandths. The signed one-byte rate *levels*
    // are already display units. Raw rates, conditional skills and other
    // effects have different scaling and are deliberately not added here.
    private static void AddStat(Dictionary<string, int> stats, string code, string kind, long value)
    {
        string? label = (kind, code) switch
        {
            ("stat", "DDD") => "攻击力",
            ("stat", "DPV") => "防御力",
            ("level", "CriticalRate") => "暴击率等级",
            ("level", "AttackSpeedRate") => "攻击速度等级",
            ("level", "MoveSpeedRate") => "移动速度等级",
            _ => null
        };
        if (label is null || value == 0) return;
        if (kind == "stat")
        {
            if (value < 0 || value % 1000 != 0) return;
            value /= 1000;
        }
        stats.Add(label, checked((int)value));
    }

    // EnchantLevels validates multi-level tables. Abyss gears and fixed
    // equipment have only level zero. Follow their optional arrays to the
    // level block directly, since a 1 marker alone is highly ambiguous.
    private Dictionary<string, int> FixedStats(ClientRecord row, int start)
    {
        var r = new ClientReader(row.Bytes, start);
        void Optional(int width)
        {
            byte present = r.U8();
            if (present == 1) r.Array(width);
            else if (present != 0) throw new InvalidDataException("Invalid optional array.");
        }
        try
        {
            Optional(8);
            r.Take(10);
            Optional(4);
            if (r.U16() != 0 || r.U8() != 1 || r.U32() != 1 || r.U16() != 0) return [];
            var stats = new Dictionary<string, int>();
            foreach (string kind in new[] { "maximum", "regen", "stat", "level" })
            {
                for (int i = r.Count(32); i > 0; i--)
                {
                    if (!statuses.TryGetValue(r.U32(), out var status)) return [];
                    long value = kind == "level" ? (sbyte)r.U8() : BinaryPrimitives.ReadInt64LittleEndian(r.Take(8));
                    if (value is < -1000000000000 or > 1000000000000) return [];
                    AddStat(stats, status.Name, kind, value);
                }
            }
            int prices = r.Count(8);
            if (prices == 0) return [];
            for (int i = 0; i < prices; i++)
            {
                if (!items.ContainsKey(r.U32()) || r.U64() > 1000000000000) return [];
                r.Take(4);
                if (!items.ContainsKey(r.U32())) return [];
            }
            int effects = r.Count(32);
            if (effects == 1 && (row.Name.StartsWith("Item_Skill_AbyssGear_", StringComparison.Ordinal) ||
                                 row.Name.StartsWith("Item_Stat_AbyssGear_", StringComparison.Ordinal)))
                ReadGearBuff(stats, row.Name, r.U32(), r.U32());
            else
                r.Take(effects * 8);
            r.Take(r.Count(32) * 4);
            r.Take(4);
            return stats;
        }
        catch (InvalidDataException) { return []; }
    }

    // The two UInt32s are a BuffInfo key and a buff level, never a percentage.
    // Only include named effects whose identifier and internal description agree.
    private void ReadGearBuff(Dictionary<string, int> stats, string itemName, uint id, uint level)
    {
        if (level == 0 || !buffs.TryGetValue(id, out var buff)) return;
        var r = new ClientReader(buff.Bytes, buff.Prefix + 20);
        uint limit = r.U32(), entries = r.U32();
        if (level > limit || limit > entries || entries > 1000) return;
        if (!itemName.EndsWith($"_LV{level}", StringComparison.Ordinal) &&
            !(itemName.EndsWith("_Special", StringComparison.Ordinal) && level == limit)) return;
        string? label = buff.Name switch
        {
            "BuffLevel_AdditionalVehicleExp" => "马匹经验加成等级",
            "BuffLevel_AdditionalPetFriendly" => "宠物亲密度加成等级",
            "BuffLevel_AdditionalFriendly" => "亲密度加成等级",
            "BuffLevel_HPRegen" => "生命恢复等级",
            "BuffLevel_MpRegen" => "勇气恢复等级",
            "BuffLevel_Socket_AttackDamageReduction" => "伤害减免等级",
            "BuffLevel_Socket_GuardPVRate" => "防御效率提升等级",
            "BuffLevel_Socket_ClimbSpeedRate" => "攀爬速度提升等级",
            "BuffLevel_Socket_SwimSpeedRate" => "游泳速度提升等级",
            "BuffLevel_Machine_AddDamageRate" => "对机械增伤等级",
            "BuffLevel_CommonHumanoid_AddDamageRate" => "对人形敌人增伤等级",
            "BuffLevel_CommonAnimal_AddDamageRate" => "对动物增伤等级",
            "BuffLevel_Socket_AddMoneyDropRate" => "银币掉落率提升等级",
            "BuffLevel_Socket_BlockAmmoConsume" => "箭矢免消耗概率提升等级",
            "BuffLevel_FoodSkillLevelUp" => "食物恢复效果提升等级",
            "BuffLevel_ReduceCraftMaterial" => "制作材料消耗减免等级",
            "BuffLevel_Socket_AdditionalThief" => "额外偷窃等级",
            "BuffLevel_CollectDrop_Ore" => "矿石掉落率提升等级",
            "BuffLevel_CollectDrop_Plant" => "植物掉落率提升等级",
            "BuffLevel_CollectDrop_Animal" => "动物材料掉落率提升等级",
            "BuffLevel_CollectDrop_Log" => "木材掉落率提升等级",
            "BuffLevel_Socket_ContributionExp" => "贡献度经验加成等级",
            "BuffLevel_Socket_SkillPointExp" => "技能经验加成等级",
            "BuffLevel_EquipDropRate" => "装备掉落率提升等级",
            "BuffLevel_Attack_HPRecover" => "命中恢复生命等级",
            "BuffLevel_Attack_MPRecover" => "命中恢复勇气等级",
            "BuffLevel_Attack_SPRecover" => "命中恢复耐力等级",
            "BuffLevel_Socket_AddCriticalRateByMaterialKey_PlateArmor" => "对板甲暴击率提升等级",
            "BuffLevel_Socket_AddCriticalRateByMaterialKey_LeatherArmor" => "对皮甲暴击率提升等级",
            "BuffLevel_Socket_AddCriticalRateByMaterialKey_FabricArmor" => "对布甲暴击率提升等级",
            _ => null
        };
        if (label is not null) stats.Add(label, (int)level);
    }
}
