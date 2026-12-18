using System.Text.Json;
using CDSE.Core.Saves;

namespace Pywel;

internal static class Skills
{
    static Dictionary<uint, SkillDefinition> Catalog => SkillCatalog.Shared.Skills;
    static bool Available(SkillDefinition skill) => skill.Owner is >= 0 and <= 2 &&
        !(DlcContent.Hidden && DlcContent.Shared.Knowledge.Contains(skill.Key));

    // Non-journal knowledge required by the Ascend skills of all three heroes.
    // Accept only the known keys even when an external catalog has been modified.
    static readonly uint[] Ascend = [1005960, 1005961, 1005962, 1005963, 1006006,
        1006007, 1006008, 1006009, 1006010, 1006441];

    static void SharedKnowledge(SaveDocument doc, JsonElement args, uint key, bool learn)
    {
        uint[] keys = key == 0 ? Ascend : [key];
        if (DlcContent.Hidden || keys.Any(k => !Ascend.Contains(k) || !DlcContent.Shared.Knowledge.Contains(k) ||
            KnowledgeCatalog.Shared.LevelCounts.GetValueOrDefault(k) != 1 || Catalog.ContainsKey(k)) ||
            !args.TryGetProperty("total", out var count) || count.ValueKind != JsonValueKind.Number ||
            !count.TryGetInt32(out int total) || total != keys.Length)
            throw new InvalidDataException(Lang.Pick("极意条件与当前模式或目录不匹配。", "Ascend requirements do not match the current mode or catalog."));
        doc.EditKnowledgeKeys(keys, learn ? KnowledgeAction.Learn : KnowledgeAction.Unlearn, 1);
    }

    // The game counts innate skills and all grants from learned ranks even when
    // a save has no explicit knowledge row. These are the effective level floors.
    static Dictionary<uint, uint> Floors(SkillState state)
    {
        var floors = Catalog.Values.Where(s => s.Default != 0).ToDictionary(s => s.Key, _ => 1u);
        foreach (var skill in Catalog.Values)
            foreach (var grant in skill.Grants.Take((int)state.Level(skill.Key)).SelectMany(row => row))
                floors[grant[0]] = Math.Max(floors.GetValueOrDefault(grant[0]), grant[1]);
        return floors;
    }

    public static object Read(SaveDocument doc)
    {
        var stored = doc.ReadKnowledge();
        var state = doc.ReadSkills();
        var floors = Floors(state);
        return Catalog.Values.Where(Available).Select(skill => new
        {
            key = skill.Key, owner = skill.Owner, level = state.Level(skill.Key),
            stored = stored.GetValueOrDefault(skill.Key), min = floors.GetValueOrDefault(skill.Key),
            max = skill.Grants.Length, canObserve = skill.Observe != null, observed = state.Observed(skill.Key)
        }).ToArray();
    }

    // These two hidden abilities are shared between character trees. The catalog
    // associates them with Kliff, but a per-character operation must leave them alone.
    static bool InTree(SkillDefinition skill, int owner) =>
        skill.Owner == owner && skill.Key is not (40906 or 1001051) && Available(skill);

    sealed record BatchPlan(bool Maximize, SkillState Before, Dictionary<uint, uint> Targets, uint[] Changes);

    static BatchPlan Plan(SaveDocument doc, JsonElement args)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("owner", out var id) ||
            id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out int owner) || owner is < 0 or > 2)
            throw new InvalidDataException(Lang.Pick("请选择可操作的角色。", "Select a playable character."));
        if (!args.TryGetProperty("action", out var action) || action.ValueKind != JsonValueKind.String ||
            action.GetString() is not ("max" or "reset"))
            throw new InvalidDataException(Lang.Pick("请选择技能满级或重置。", "Choose Max Out or Reset."));

        var before = doc.ReadSkills();
        bool maximize = action.GetString() == "max";
        // A stored origin (including a scripted None entry) differs from an
        // absent row. Ordinary investment has no origin, grants have their own.
        bool Keep(uint key) => before.Level(key) > 0 && before.Follow.TryGetValue(key, out uint origin) &&
            (LearnFrom)origin is not (LearnFrom.SkillPoint or LearnFrom.LearnedPriorKnowledge or LearnFrom.RemoveKnowledge);
        var targets = Catalog.Values.Where(s => InTree(s, owner)).ToDictionary(s => s.Key,
            s => maximize ? (uint)s.Grants.Length : s.Default != 0 || Keep(s.Key) ? 1u : 0u);

        // Resolve grants from the planned ranks, never from the old maximized
        // tree. Queue newly granted skills too, just as SkillState.Read does.
        var pending = new Queue<uint>(targets.Where(p => p.Value != 0).Select(p => p.Key));
        while (pending.TryDequeue(out uint key))
        {
            foreach (var grant in Catalog[key].Grants.Take((int)targets[key]).SelectMany(row => row))
            {
                if (!targets.TryGetValue(grant[0], out uint level) || grant[1] > Catalog[grant[0]].Grants.Length)
                    throw new InvalidDataException(Lang.Pick("技能关联超出当前角色的技能树。", "A linked skill is outside this character’s skill tree."));
                if (grant[1] <= level) continue;
                targets[grant[0]] = grant[1];
                pending.Enqueue(grant[0]);
            }
        }
        return new(maximize, before, targets, targets.Keys.Where(k => before.Level(k) != targets[k]).ToArray());
    }

    public static object Preview(SaveDocument doc, JsonElement args)
    {
        var plan = Plan(doc, args);
        return new
        {
            total = plan.Targets.Count,
            changed = plan.Changes.Length,
            retained = plan.Maximize ? 0 : plan.Targets.Values.Count(level => level > 0)
        };
    }

    public static void Batch(SaveDocument doc, JsonElement args)
    {
        var plan = Plan(doc, args);
        if (plan.Changes.Length == 0) return;
        var staged = new SaveDocument("skill-batch", [], (byte[])doc.blob.Clone());
        byte[] candidate;
        if (plan.Maximize)
        {
            staged.EditKnowledgeKeys(plan.Changes, KnowledgeAction.LearnMaximum, 1);
            candidate = staged.blob;
        }
        else
        {
            var forgotten = plan.Changes.Where(k => plan.Targets[k] == 0).ToArray();
            if (forgotten.Length > 0) staged.EditKnowledgeKeys(forgotten, KnowledgeAction.Unlearn, 1);
            // Lower retained skills in one list rewrite. Unlearning then
            // relearning would discard the observation and story records.
            var lower = plan.Changes.Where(k => plan.Targets[k] > 0).ToArray();
            candidate = staged.blob;
            if (lower.Length > 0)
            {
                var list = SaveRecords.Read(staged.blob, staged.Layout, "KnowledgeSaveData").Fields.Named("_list");
                var rows = lower.ToDictionary(k => k, k => new Dictionary<string, ScalarValue>
                {
                    ["_key"] = new("KnowledgeKey", 4, k), ["_level"] = new("TLevel", 4, plan.Targets[k])
                });
                candidate = RecordLists.Rewrite(staged.blob, staged.Layout, n => new byte[n],
                    new ListEdit(list, "KnowledgeElementSaveData", "_key", rows));
            }
        }
        // Publish only the verified final tree as one undoable edit.
        doc.Transact(candidate, ["KnowledgeSaveData"], (layout, _) =>
        {
            var after = SkillState.Read(candidate, layout);
            foreach (uint key in Catalog.Keys)
            {
                uint target = plan.Targets.GetValueOrDefault(key, plan.Before.Level(key));
                if (after.Level(key) != target || target > 0 &&
                    after.Follow.GetValueOrDefault(key, uint.MaxValue) != plan.Before.Follow.GetValueOrDefault(key, uint.MaxValue))
                    throw new InvalidDataException(Lang.Pick("技能等级或习得来源校验失败，已取消批量修改。", "Skill level or learning method failed verification. The batch was canceled."));
            }
        });
    }

    public static void Apply(SaveDocument doc, JsonElement args)
    {
        uint key = args.Key();
        string action = args.TryGetProperty("action", out var mode) ? mode.GetString() ?? "" : "level";
        if (action is "ascendLearn" or "ascendForget")
        {
            SharedKnowledge(doc, args, key, action == "ascendLearn");
            return;
        }
        if (!Catalog.TryGetValue(key, out var skill) || !Available(skill) || skill.Owner != args.Int("owner"))
            throw new InvalidDataException(Lang.Pick("技能不存在，或不属于所选角色。", "This skill is missing or does not belong to this character."));
        var before = doc.ReadSkills();
        if (action == "observe")
        {
            if (skill.Observe == null) throw new InvalidOperationException(Lang.Pick("此技能不支持观察习得。", "This skill cannot be learned through observation."));
            if (!before.Observed(key)) doc.ObserveSkills([key]);
            return;
        }
        if (action != "level") throw new InvalidDataException(Lang.Pick("无法识别的技能操作。", "Unknown skill action."));
        if (!args.TryGetProperty("value", out var input) || input.ValueKind != JsonValueKind.Number ||
            !input.TryGetUInt32(out uint value) || value > skill.Grants.Length)
            throw new ArgumentOutOfRangeException("value", Lang.Pick($"技能等级须为 0 至 {skill.Grants.Length} 的整数。", $"Enter a skill level from 0 to {skill.Grants.Length}."));
        uint min = Floors(before).GetValueOrDefault(key);
        if (value < min) throw new InvalidOperationException(Lang.Pick($"默认或关联技能的等级不能低于 {min}。", $"Default or linked skills cannot go below level {min}."));
        uint old = before.Level(key);
        if (old == value) return;

        // Level changes, linked rows and their learn-from records form one undo step.
        // The shipped rank tables only grant level-one, single-rank skills of the same owner.
        int start = (int)Math.Min(value, old), end = (int)Math.Max(value, old);
        var links = skill.Grants[start..end].SelectMany(row => row).ToArray();
        if (links.Any(g => g[1] != 1 || !Catalog.TryGetValue(g[0], out var child) || child.Owner != skill.Owner ||
            !Available(child) || child.Grants.Length != 1))
            throw new InvalidDataException(Lang.Pick("关联技能不属于当前角色，或技能目录版本不匹配。", "The linked skill belongs to another character or the skill catalog is incompatible."));
        var linked = links.Select(g => g[0]).Distinct().ToArray();
        var staged = new SaveDocument("skill-preview", [], (byte[])doc.blob.Clone());
        if (value > old)
        {
            // Ordinary investment does not create observation records. The game
            // stores newly granted abilities as level-one knowledge alongside it.
            uint[] learn = linked.Where(k => before.Level(k) == 0).Prepend(key).ToArray();
            staged.EditKnowledgeKeys(learn, KnowledgeAction.Learn, 1);
        }
        if (value == 0) staged.EditKnowledgeKeys([key], KnowledgeAction.Unlearn, 1);
        else if (value != 1 || old > 1) staged.EditKnowledgeKeys([key], KnowledgeAction.Level, value);
        if (old > value && linked.Length > 0)
        {
            var floors = Floors(staged.ReadSkills());
            // Keep children that are still granted or that have an independent
            // learn source such as observation or a scripted encounter.
            var release = linked.Where(k => !floors.ContainsKey(k) &&
                (!before.Follow.TryGetValue(k, out uint origin) || origin == (uint)LearnFrom.LearnedPriorKnowledge)).ToArray();
            if (release.Length > 0) staged.EditKnowledgeKeys(release, KnowledgeAction.Unlearn, 1);
        }
        doc.Transact(staged.blob, ["KnowledgeSaveData"], (layout, _) =>
        {
            var after = SkillState.Read(staged.blob, layout);
            if (after.Level(key) != value || Catalog.Values.Any(s => s.Owner != skill.Owner &&
                (before.Level(s.Key) != after.Level(s.Key) || before.Observed(s.Key) != after.Observed(s.Key))))
                throw new InvalidDataException(Lang.Pick("技能等级或角色归属校验失败，已取消修改。", "Skill level or character ownership failed verification. The edit was canceled."));
        });
    }
}
