using System.Text.Json;
using System.Globalization;
using CDSE.Core.Saves;
using CDSE.Core.Catalogs;

namespace Pywel;

internal sealed partial class Session(string home, string? worldFolder = null, string? backupHome = null, bool dlcAvailable = false,
    string? backupLocal = null)
{
    readonly Ground ground = new(Path.Combine(worldFolder ?? Path.Combine(home, "world"), "ground.bin"));
    public Slot? Active { get; private set; }
    Slot Current => Active ?? throw new InvalidOperationException(Lang.Pick("请先打开一个存档。", "Open a save first."));
    SaveDocument Doc => Current.Main;
    public int Revision { get; private set; }
    public string? LastFolder { get; private set; }

    public object Open(string path)
    {
        Slot next = new(path, backupHome ?? home);
        next.RequireCompletePair();
        Active = next;
        Revision++;
        edits.Clear();
        recovery = null;
        return Summary();
    }

    static SaveField[] Fields(SaveDocument d, string block) => SaveRecords.Read(d.blob, d.Layout, block).Fields;
    static uint Number(SaveDocument d, SaveField f) => f.Present ? checked((uint)f.Scalar(d.blob, f.TypeName, f.MetaSize)) : 0;
    static float[]? Vector(SaveDocument d, SaveField f)
    {
        if (!f.Present || f.TypeName != "float3" || f.EndOffset - f.StartOffset != 12) return null;
        var xyz = Enumerable.Range(0, 3).Select(i => BitConverter.ToSingle(d.blob, f.StartOffset + i * 4)).ToArray();
        return xyz.All(float.IsFinite) ? xyz : null;
    }

    Ground.Point Surface(JsonElement a)
    {
        if (!a.TryGetProperty("x", out var x) || !a.TryGetProperty("z", out var z) ||
            x.ValueKind != JsonValueKind.Number || z.ValueKind != JsonValueKind.Number ||
            !x.TryGetSingle(out float east) || !z.TryGetSingle(out float north))
            throw new InvalidDataException(Lang.Pick("请输入有效的 X、Z 坐标。", "Enter valid X and Z coordinates."));
        return ground.Sample(east, north);
    }

    // Resolve the active field by its key. A save can retain positions for other scenes.
    static (float[]? Position, string? Path) Player(SaveDocument doc)
    {
        const string block = "TransformSaveData";
        var fields = Fields(doc, block);
        uint key = Number(doc, fields.Named("_lastfieldInfoKey"));
        var list = fields.Named("_fieldSaveDataList");
        var matches = list.ListElements.Where(r => Number(doc, r.ChildFields.Named("_fieldInfoKey")) == key).ToArray();
        if (matches is not [var active]) return (null, null);
        var position = active.ChildFields.Named("_position");
        var xyz = Vector(doc, position);
        // Ground data is for MainField only. It does not cover instances, the lobby or multiplayer.
        if (key != 1 || xyz == null || active.ChildTypeName != "TransformFieldSaveData") return (xyz, null);
        int index = doc.Layout.Blocks.Single(b => b.Name == block).Index;
        return (xyz, $"b{index}/{list.FieldIndex}/{Array.IndexOf(list.ListElements, active)}/{position.FieldIndex}");
    }

    static void WriteVector(SaveDocument doc, string path, float[] xyz) =>
        Explorer.Set(doc, path, string.Join(",", xyz.Select(x => x.ToString("R", CultureInfo.InvariantCulture))));

    // Slots can be sparse after a deletion. Preserve both the displayed stacks and every occupied slot number.
    static decimal MinCapacity(SaveDocument doc, decimal used)
    {
        int last = doc.Items.Where(i => i.Source == ItemSource.Inventory && i.Bag == SaveDocument.InventoryBag)
            .Select(i => i.Slot + 1).DefaultIfEmpty().Max();
        return Math.Max(used, Math.Max(SaveDocument.InventorySlots, last));
    }

    static void SetCapacity(SaveDocument doc, JsonElement value)
    {
        const int start = SaveDocument.InventorySlots, max = SaveDocument.MaxInventorySlots;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int total) || total < start || total > max)
            throw new ArgumentOutOfRangeException(nameof(value), Lang.Pick($"背包总容量须为 {start} 至 {max} 之间的整数。", $"Enter a whole number between {start} and {max} for inventory capacity."));
        var space = doc.BagSpace();
        decimal min = MinCapacity(doc, space.Used);
        if (total < min)
            throw new InvalidOperationException(Lang.Pick($"为保留现有物品及其位置，背包容量不能低于 {min} 格。", $"At least {min} slots are required to preserve all items and their positions."));
        const string block = "InventorySaveData";
        var list = Fields(doc, block).Named("_inventorylist");
        var bags = list.Elements("InventoryElementSaveData");
        var bag = bags.SingleOrDefault(row => row.ChildFields.Named("_inventoryKey").Scalar(doc.blob, "InventoryKey", 2) == SaveDocument.InventoryBag)
            ?? throw new InvalidDataException(Lang.Pick("此存档没有随身背包。", "This save has no inventory."));
        var grown = bag.ChildFields.Named("_varyExpandSlotCount");
        if (grown.TypeName != "TInventorySlotNo" || grown.MetaSize != 2 || grown.MetaKind is not (0 or 2))
            throw new InvalidDataException(Lang.Pick("此存档的背包扩容字段不受支持。", "Unsupported inventory expansion field."));
        if (total == space.Total) return;
        var index = doc.Layout.Blocks.Single(b => b.Name == block).Index;
        string path = $"b{index}/{list.FieldIndex}/{Array.IndexOf(bags, bag)}/{grown.FieldIndex}";
        // The save stores expansion above the base size and may omit a zero expansion entirely.
        Explorer.Set(doc, path, (total - start).ToString(CultureInfo.InvariantCulture));
    }

    public object Summary()
    {
        var metadata = SlotMetadata.Read(Current.Lobby);
        // Keep Undo reachable even if a structural edit clears the current field or bag.
        FieldClock? clock = null;
        (decimal Used, int Total) space = (0,0), storage = (0,0), pot = (0,0);
        decimal capacityMin = SaveDocument.InventorySlots;
        try { clock = Doc.ReadFieldTime(); } catch (InvalidDataException) { }
        try { space = Doc.BagSpace(); capacityMin = MinCapacity(Doc, space.Used); } catch (InvalidDataException) { }
        catch (InvalidOperationException) { }
        try { if (Doc.HasKukuPotBag) pot = Doc.BagSpace(SaveDocument.KukuPotBag); }
        catch (InvalidDataException) { }
        catch (InvalidOperationException) { }
        try { if (Doc.HasPersonalStorage) storage = Doc.BagSpace(SaveDocument.StorageBag); }
        catch (InvalidDataException) { }
        catch (InvalidOperationException) { }
        return new
        {
            revision = Revision, file = Current.FileInfoAtOpen, dirty = Current.Dirty,
            canUndo = edits.Any(e => e.Enabled), canRedo = edits.Any(e => e.Undone),
            labels = edits.Where(e => e.Enabled).Select(e => e.Label).ToArray(), lobby = Current.Lobby != null,
            history = edits.Select((e, index) => new { index, label = e.Label, enabled = e.Enabled,
                undone = e.Undone, savedEnabled = e.SavedEnabled }).ToArray(),
            version = SaveDocument.FormatGameVersion(SaveDocument.SavedGameVersion(Doc.blob, Doc.Layout)),
            blocks = Doc.Layout.Blocks.Count, types = Doc.Layout.Blocks.DistinctBy(b => b.Name).Count(),
            days = clock?.Days, time = clock?.TimeOfDay.ToString(@"hh\:mm"), used = space.Used, capacity = space.Total,
            capacityMin, capacityBase = SaveDocument.InventorySlots, capacityMax = SaveDocument.MaxInventorySlots,
            hasQuestBag = Doc.HasQuestBag,
            kukuPotAvailable = pot.Total > 0, kukuPotUsed = pot.Used, kukuPotCapacity = pot.Total,
            kukuPotOwned = Doc.HasKukuPotItem,
            storageAvailable = storage.Total > 0, storageUsed = storage.Used, storageCapacity = storage.Total,
            character = metadata.Character, quest = metadata.Quest, mission = metadata.Mission,
            title = metadata.Title, gameDate = metadata.GameDate, canStamp = metadata.DatePath != null
        };
    }

    public object Export(string parent)
    {
        LastFolder = Current.Export(parent);
        return LastFolder;
    }

    // Only offer in-game slots to a document opened from a discovered game
    // profile. Neither a profile path nor a destination comes from WebView.
    Slot GameSlot()
    {
        if (!Slot.Find().Contains(Current.FileName, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException(Lang.Pick("请从「切换存档」打开游戏目录中的存档。其他目录的文件可以使用「导出副本」。", "Select a slot in the game save folder. Use Export for files in other locations."));
        if (Current.Lobby == null)
            throw new InvalidOperationException(Lang.Pick("另存至游戏槽位需要配套的 lobby.save。", "Saving to a new slot requires the companion lobby.save file."));
        return Current;
    }

    public object SaveToNewSlot(JsonElement arg)
    {
        if (arg.Int("revision") != Revision) throw new InvalidOperationException(Lang.Pick("存档已更新，请重新选择槽位。", "The save has changed. Select a slot again."));
        int id = arg.Int("slot");
        if (!Slot.IsManualSlot(id)) throw new InvalidDataException(Lang.Pick("请选择空闲的手动存档槽。", "Select an empty manual save slot."));
        string path = GameSlot().SaveAsNewSlot(id);
        var data = Open(path);
        LastFolder = Path.GetDirectoryName(path);
        return new { data, folder = LastFolder, protection = RewardGuard.AfterSave(backupHome ?? home, Current) };
    }

    public object Commit(string? restore)
    {
        if(restore!=null && Current.Dirty)throw PendingRestore();
        LastFolder = Current.Commit(restore, out var next);
        Active = next;
        Revision++;
        edits = restore == null ? edits.Select(c => c with { Native = null, SavedEnabled = c.Enabled }).ToList() : [];
        return new { data = Summary(), folder = LastFolder, protection = restore == null ? RewardGuard.AfterSave(backupHome ?? home, Current) : null };
    }

    public object Read(string op, JsonElement arg)
    {
        switch (op)
        {
            case "recovery": return ScanRecovery(arg);
            case "backups": return Current.Backups();
            case "backupStatus": return new {running=GameGuard.Running(Active?.FileName??home),dirty=Active?.Dirty==true};
            case "backupList": return ListSnapshots();
            case "backupTargets": return SnapshotTargets(arg.Str("token"),arg.Str("profile"));
            case "backupWrite": return WriteSnapshot(arg.Str("ticket"),arg.Int("slot"));
            case "slotStamp": return SlotMetadata.Read(Current.Lobby).Stamp();
            case "freeSlots": return GameSlot().FreeManualSlots();
            case "ground":
                var surface = Surface(arg);
                return new { y = surface.Y, relief = surface.Relief };
            case "questFlows": return QuestFlow.List(Doc,home);
            case "homes": return HomeEditor.Read(Doc,home,arg);
            case "journal": return Journal.Read(Doc);
            case "relationships": return ReadRelationships(Doc);
            case "progress": return ReadProgress(Doc, arg);
            case "dlcProgress": return DlcProgress.Read(Doc, arg);
            case "questPath": return Journal.PathFor(Doc, arg.Str("kind"), arg.Key());
            case "checkpoint":
                var (plan, block) = QuestRecovery.Plan(Doc.ReadQuestJournal(), arg.Action(), arg.Key("quest"), arg.Key());
                return new { valid = plan != null, reason = block.ToString(), missions = plan?.MissionCount, stages = plan?.StageCount, unstarted = plan?.StartsUnstarted };
            case "map":
                var map = Doc.ReadMap();
                var player = Player(Doc);
                return new
                {
                    player = player.Position, canMovePlayer = player.Path != null,
                    destination = Vector(Doc, Fields(Doc, "ContentsMiscSaveData").Named("_savedTraceSelfDestinationData")),
                    fog = map.Fog.Full, overlay = Fog.Overlay(Doc), seen = map.Discoveries.Keys,
                    taken = map.Discoveries.Where(p => p.Value.Completed == 1).Select(p => p.Key),
                    activeTraces = RangeTravel.ActiveTraces(map,home), activeStones = RangeTravel.ActiveStones(map),
                    levels = map.Knowledge
                };
            case "warehouses": return Warehouses.Read(Doc, home);
            case "vehicleCargo": return VehicleCargo.Read(Doc, home);
            case "equipment": return ReadEquipment(Doc);
            case "animalRoster": return AnimalRoster.Read(Doc, CharacterKeys);
            case "animalSkills": return AnimalSkills.Read(Doc, home);
            case "mercenaries": return Mercenaries.Read(Doc, home);
            case "animals": return Animals.Read(Doc, ItemsForMode().Keys, ItemsForMode());
            case "inventory":
                return Doc.Items.Select((i, index) => new
                {
                    index, i.Key, number = i.Number.ToString(), quantity = i.Quantity.ToString(), i.Bag, i.Slot, i.StoreKey,
                    i.OwnerName, i.OwnerCharacter, source = i.Source.ToString(), i.Endurance, i.Sharpness, i.EnchantLevel, i.MaxEnchant,
                    i.CanEditQuantity, i.Locked, customizable = ItemRules.CanCustomize(i.Key) && i.Quantity == 1 && i.Number != ulong.MaxValue,
                    sockets = Math.Min(ItemRules.Sockets(i.Key), i.Sockets.Capacity), i.Sockets.Unlocked,
                    gems = i.Sockets.Slots.Take(i.Sockets.Unlocked).Select(x => x.Key)
                }).ToArray();
            case "itemPath": return PathForItem(Doc.Items[arg.Int("index")]);
            case "gemKeys":
                uint equipment = arg.Key();
                return ReadKeys("items").Where(k => ItemRules.CanInsert(equipment, k)).ToArray();
            case "knowledge": return Doc.ReadKnowledge();
            case "hiddenKnowledge": return HiddenState();
            case "knowledgeIndicators":
            {
                var levels=Doc.ReadKnowledge();
                return Doc.ReadKnowledgeIndicators().Where(k=>levels.GetValueOrDefault(k)>0 && SaveDocument.VisibleJournalEntry(k)).ToArray();
            }
            case "skills": return Skills.Read(Doc);
            case "research": return Research.Read(Doc, home);
            case "camp": return Camp.Read(Doc);
            case "estates": return Estates.Read(Doc);
            case "royalTrading": return RoyalTrading.Read(Doc, home);
            case "strongholds": return Strongholds.Read(Doc, home);
            case "regionStats": return RegionStats.Read(Doc);
            case "skillBatchPreview": return Skills.Preview(Doc, arg);
            case "config":
                var dlc = DlcContent.Shared;
                bool enabled = !DlcContent.Hidden;
                var catalog = ItemsForMode();
                var availableItems = catalog.Where(p => p.Value == "normal").Select(p => p.Key).ToArray();
                var rewards = catalog.Keys.Where(k => ItemRules.Reward(k) != null).ToDictionary(k => k, ItemRules.Reward);
                return new
                {
                    dlc = enabled, dlcAvailable = dlcAvailable || enabled,
                    unfinishedMods = PywelBuild.UnfinishedMods,
                    gameFolder = LocalAssets.RecordedGame(backupHome ?? home),
                    canFindGame = LocalAssets.HasGenerator(backupHome ?? home),
                    dlcItems = dlc.Items, dlcKnowledge = dlc.Knowledge,
                    dlcQuests = dlc.Quests, dlcMissions = dlc.Missions,
                    dlcStages = enabled || dlcAvailable ? ExpansionStages() : [],
                    dlcScenes = enabled ? MapAction.All.SelectMany(a => a.Scenes).Where(dlc.Scenes.Contains).Distinct().ToArray() : [],
                    addable = availableItems,
                    preorderItems = rewards.Where(p => p.Value == "preorder").Select(p => p.Key).ToArray(),
                    kukuPotItems = catalog.Keys.Where(FitsKukuPot).Order().ToArray(),
                    rewards, itemAccess = catalog, questItems = QuestItemKeys(), storyItems = storyItemKeys.Order().ToArray(),
                    archivedItems = ItemRules.ReferenceItems.Where(r => ItemRules.Visible(r.ItemKey) && !catalog.ContainsKey(r.ItemKey))
                        .ToDictionary(r => r.ItemKey, r => new { name = r.Name, en = r.Name, code = r.InternalName }),
                    customizable = catalog.Where(p => p.Value is "normal" or "experimental")
                        .Select(p => p.Key).Where(ItemRules.CanCustomize).ToArray(),
                    actions = MapAction.All.Select((a, n) => new { n, a.Mode, keys = a.CountKeys ?? a.Keys }),
                    levels = KnowledgeCatalog.Shared.LevelCounts.Where(p=>KnowledgeCatalog.Shared.ItemPaths.ContainsKey(p.Key) &&
                        (enabled || !dlc.Knowledge.Contains(p.Key))).ToDictionary(),
                    skills = SkillCatalog.Shared.Skills.Keys.Where(k => enabled || !dlc.Knowledge.Contains(k)),
                    challenge = ChallengeCatalog.Completion.Roots.Where(k => enabled || !dlc.Missions.Contains(k)),
                    journal = QuestCatalog.Shared.Missions.Values.Where(m => enabled ||
                        !dlc.Missions.Contains(m.Key) && !dlc.Quests.Contains(m.Quest)).Select(m => m.Key)
                };
            case "browse": return Explorer.Browse(Target(arg),arg.Str("path"),arg.Str("query"),arg.Int("page"));
            case "tree": return Explorer.JsonText(Target(arg),arg.Str("path"));
            default: throw new InvalidOperationException(Lang.Pick("未识别的指令。", "Unknown command."));
        }
    }

    uint[] ExpansionStages()
    {
        var baseRoot = DlcContent.Hidden ? home : Path.GetDirectoryName(home) ?? "";
        var original = Path.Combine(baseRoot, "catalog", "stages.json");
        var expanded = Path.Combine(LocalAssets.Root(baseRoot,true), "catalog", "stages.json");
        return File.Exists(original) && File.Exists(expanded)
            ? ReadIds(expanded).Except(ReadIds(original)).ToArray() : [];
    }

    HashSet<uint>? characterKeys;
    IReadOnlySet<uint> CharacterKeys => characterKeys ??= ReadKeys("characters").ToHashSet();

    uint[] ReadKeys(string file) => ReadIds(Path.Combine(home, "catalog", file+".json"));

    static uint[] ReadIds(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        return json.RootElement.EnumerateObject().Select(p => uint.Parse(p.Name, CultureInfo.InvariantCulture)).ToArray();
    }

    SaveDocument Target(JsonElement arg) => arg.TryGetProperty("lobby", out var use) && use.GetBoolean()
        ? Current.Lobby ?? throw new InvalidOperationException(Lang.Pick("没有配套存档。", "Companion save missing.")) : Doc;

    static void KnowledgeBatch(SaveDocument doc, JsonElement arg)
    {
        if (!arg.TryGetProperty("group", out var group) || !arg.TryGetProperty("action", out var action) ||
            action.ValueKind != JsonValueKind.String)
            throw new InvalidDataException(Lang.Pick("请选择知识分类和批量操作。", "Choose a knowledge category and a bulk action."));
        var command = action.GetString() switch
        {
            "learn" => KnowledgeAction.Learn,
            "forget" => KnowledgeAction.Unlearn,
            "max" => KnowledgeAction.LearnMaximum,
            _ => throw new InvalidDataException(Lang.Pick("无效的知识批量操作。", "Invalid bulk action for knowledge."))
        };
        bool all = group.ValueKind == JsonValueKind.String && group.GetString() == "all";
        uint id = 0;
        if (!all && (group.ValueKind != JsonValueKind.Number || !group.TryGetUInt32(out id) || id == 0))
            throw new InvalidDataException(Lang.Pick("请选择有效的知识分类。", "Select a valid knowledge category."));

        // Resolve the category in the built-in game catalog. Some groups contain
        // both direct entries and deeper subgroups, independent of UI pagination.
        var catalog = KnowledgeCatalog.Shared;
        bool dlcOnly = arg.TryGetProperty("dlcOnly", out var scope) && scope.GetBoolean();
        DlcContent.Refuse(dlcOnly);
        uint[] keys = catalog.ItemPaths.Where(row => (all || row.Value.Contains(id)) &&
            (dlcOnly ? DlcContent.Shared.Knowledge.Contains(row.Key) :
                !DlcContent.Hidden || !DlcContent.Shared.Knowledge.Contains(row.Key))).Select(row => row.Key).Order().ToArray();
        if (keys.Length == 0) throw new InvalidDataException(Lang.Pick("此知识分类不存在或没有可编辑的条目。", "This category does not exist or has no editable entries."));
        if (arg.TryGetProperty("total", out var total) && total.GetInt32() != keys.Length)
            throw new InvalidDataException(Lang.Pick("知识目录已变化，请重新打开编辑器并核对分类。", "The knowledge catalog has changed. Reopen the editor and check the category."));
        doc.EditKnowledge(keys, command);
    }

    private static readonly JsonSerializerOptions AttributeOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };
    private static ItemAttributes Attributes(JsonElement data)
    {
        try
        {
            return data.Deserialize<ItemAttributes>(AttributeOptions) ?? throw new InvalidDataException(Lang.Pick("缺少装备属性。", "Equipment attributes are missing."));
        }
        catch (JsonException ex) { throw new InvalidDataException(Lang.Pick("装备属性无效，请核对数值范围和插槽设置。", "Invalid equipment attributes. Check values and sockets."), ex); }
    }

    void Apply(string op, JsonElement a, SaveDocument d, InventoryItem? itemTarget)
    {
        if (itemTarget != null) DlcContent.Refuse(DlcContent.Shared.Items.Contains(itemTarget.Key));
        InventoryItem Item() => itemTarget ?? throw new InvalidOperationException(Lang.Pick("找不到此物品。", "Item not found."));
        switch (op)
        {
            case "setField": Explorer.Set(d, a.Str("path"), a.Str("value")); break;
            case "setTree": Explorer.SetJson(d, a.Str("path"), a.Str("value")); break;
            case "questFlow": QuestFlow.Complete(d,a,home); break;
            case "editHome": HomeEditor.Edit(d,a,home); break;
            case "capacity": SetCapacity(d, a.GetProperty("value")); break;
            case "quantity": d.SetQuantity(Item(), a.Key("value")); break;
            case "editWarehouse": Warehouses.Edit(d, a, home); break;
            case "editCargo": VehicleCargo.Edit(d, a, home); break;
            case "wear": Wear(d, a); break;
            case "rosterAnimal": AnimalRoster.Edit(d, a, CharacterKeys); break;
            case "animalSkill": AnimalSkills.Edit(d, a, home); break;
            case "animalSkillGear": Animals.EditSkillGear(d, a, home, ItemsForMode().Keys); break;
            case "editMercenary": Mercenaries.Edit(d, a, home); break;
            case "editAnimal": Animals.Edit(d, a, ItemsForMode().Keys, ItemsForMode()); break;
            case "recoverItem": ApplyRecovery(d, a); break;
            case "add": AddCatalogItem(d, a); break;
            case "customize": d.Customize(Item(), Attributes(a.GetProperty("attributes"))); break;
            case "delete": d.Delete([Item()]); break;
            case "enchant":
                var item = Item();
                int level = a.Int("value");
                if (level < 0 || level > item.MaxEnchant) throw new ArgumentOutOfRangeException(Lang.Pick("强化等级", "Refinement level"));
                SetItemField(d, item, "_enchantLevel", level); break;
            case "durability":
                int value = a.Int("value");
                if (value is < 0 or > 65535) throw new ArgumentOutOfRangeException(Lang.Pick("耐久度", "Durability"));
                SetItemField(d, Item(), "_endurance", value); break;
            case "sockets": d.SetUnlockedSockets(Item(), a.Int("value")); break;
            case "gems": d.SetSockets(Item(),a.GetProperty("gems").Deserialize<uint[]>()!); break;
            case "quest":
                string kind = a.Str("kind");
                if (DlcContent.Hidden && kind == "stage" && File.Exists(Path.Combine(home,"catalog","stages.json")))
                    DlcContent.Refuse(!ReadKeys("stages").Contains(a.Key()));
                Journal.Set(d, kind, a.Key(), a.GetProperty("value").GetByte()); break;
            case "challenge": d.CompleteChallenges([a.Key()]); break;
            case "recover":
                uint q = a.Key("quest"), m = a.Key();
                _ = a.Action() switch
                {
                    CheckpointAction.Rollback => d.RollbackToCheckpoint(q,m,true),
                    CheckpointAction.Restart => d.RestartMissionCheckpoint(q,m,true),
                    _ => d.SkipMissionCheckpoint(q,m,true)
                };
                break;
            case "reveal": d.RevealMap(); break;
            case "fogEdit": Fog.Edit(d, a, home); break;
            case "rangeTravel": RangeTravel.Apply(d, a, home); break;
            case "skill": Skills.Apply(d, a); break;
            case "editResearch": Research.Apply(d, a, home); break;
            case "editCamp": Camp.Apply(d, a); break;
            case "editEstate": Estates.Apply(d, a); break;
            case "editDlcProgress": DlcProgress.Apply(d, a); break;
            case "relationship": EditRelationship(d, a); break;
            case "relationshipTopic": d.ReplaceTopic(a.Key(),a.Int("slot"),a.Key("previous"),a.Key("replacement")); break;
            case "editProgress": EditProgress(d, a); break;
            case "dyeGear": DyeGear(d, Item(), a); break;
            case "editRoyal": RoyalTrading.Apply(d, a, home); break;
            case "editStronghold": Strongholds.Apply(d, home, a); break;
            case "editRegion": RegionStats.Apply(d, a); break;
            case "editLandmarks":
            {
                int landmark = a.Int("group");
                var keys = a.GetProperty("keys").Deserialize<uint[]>();
                if (landmark is < 4 or > 8 || keys == null || keys.Length == 0 ||
                    keys.Length != keys.Distinct().Count() || keys.Any(k => !MapAction.All[landmark].Keys.Contains(k)
                        || DlcContent.Hidden && DlcContent.Shared.Knowledge.Contains(k)))
                    throw new InvalidDataException(Lang.Pick("不支持的遗迹或建筑。", "Unsupported ruin or building."));
                d.ActivateMapEntries(keys.Select(k => new MapEntry(landmark, Key: k)).ToArray());
                break;
            }
            case "skillBatch": Skills.Batch(d, a); break;
            case "knowledgeBatch": KnowledgeBatch(d, a); break;
            case "knowledgeSelection": KnowledgeSelection(d, a); break;
            case "knowledgeIndicators":
                d.SetKnowledgeIndicators(ProgressKeys(a,KnowledgeCatalog.Shared.ItemPaths.Keys.Where(SaveDocument.VisibleJournalEntry)),
                    a.GetProperty("unread").GetBoolean());
                break;
            case "paint":
                Fog.Paint(d, a.GetProperty("x").GetSingle(), a.GetProperty("z").GetSingle(), a.Int("radius"), a.GetProperty("reveal").GetBoolean());
                break;
            case "learn":
                DlcContent.Refuse(DlcContent.Shared.Knowledge.Contains(a.Key()));
                var command = a.Str("action") switch {
                    "learn" => KnowledgeAction.Learn, "max" => KnowledgeAction.LearnMaximum,
                    "level" => KnowledgeAction.Level, "forget" => KnowledgeAction.Unlearn,
                    _ => throw new InvalidOperationException(Lang.Pick("无效的知识操作。", "Invalid knowledge action.")) };
                d.EditKnowledge([a.Key()], command, a.Key("value")); break;
            case "forgetMap":
                uint forgotten = a.Key();
                if (!MapAction.All.Any(action => action.Mode != "icons" && action.Keys.Contains(forgotten)))
                    throw new InvalidOperationException(Lang.Pick("地图中找不到该地点。", "Location not found on the map."));
                if(MapAction.All[21].Keys.Contains(forgotten)) RangeTravel.Set(d,home,[forgotten],[],"disable");
                else d.EditKnowledgeKeys([forgotten],KnowledgeAction.Unlearn,1);
                break;
            case "repairWaypoints":
            {
                var repairTraces = a.GetProperty("traces").Deserialize<uint[]>() ?? throw new InvalidDataException();
                var repairStones = a.GetProperty("stones").Deserialize<string[]>() ?? throw new InvalidDataException();
                var savedMap = d.ReadMap();
                if(repairTraces.Any(k=>savedMap.Knowledge.GetValueOrDefault(k)==0) ||
                    repairStones.Any(s=>!savedMap.Discoveries.ContainsKey(s))) throw new InvalidOperationException(
                        Lang.Pick("传送点状态已变化，请刷新地图。","Waypoint state has changed. Refresh the map."));
                RangeTravel.Set(d,home,repairTraces,repairStones,"enable");
                break;
            }
            case "waypoint":
            case "marker":
                int group = a.Int("group");
                string scene = a.Str("scene");
                if (group == 21 && scene.Length != 0)
                {
                    var travel = JsonSerializer.Deserialize<Dictionary<string,uint>>(File.ReadAllBytes(Path.Combine(home,"catalog","nexus.json")))!;
                    if (!MapAction.All[group].Scenes.Contains(scene) || travel.GetValueOrDefault(scene) != a.Key())
                        throw new InvalidOperationException(Lang.Pick("该传送点与知识编号不匹配。", "The travel point and knowledge ID do not match."));
                }
                if(group is 21 or 22)
                    RangeTravel.Set(d,home,group==21?[a.Key()]:[],group==22?[scene]:[],op=="marker"?"enable":a.Str("action"));
                else if(op=="waypoint" || group<0 || group>=MapAction.All.Length) throw new InvalidDataException();
                else d.ActivateMapEntries([MapAction.All[group].Mode == "icons" ? new(group,Scene:scene) : new(group,Key:a.Key())]);
                break;
            case "unmark":
                if(MapAction.All[22].Scenes.Contains(a.Str("scene"))) RangeTravel.Set(d,home,[],[a.Str("scene")],"disable");
                else ForgetScene(d, a.Str("scene"));
                break;
            case "player":
                var playerPath = Player(d).Path ?? throw new InvalidOperationException(Lang.Pick("此存档没有可编辑的帕卫尔主世界玩家位置。", "This save has no editable player position in the Pywel overworld."));
                WriteVector(d, playerPath, Surface(a).Xyz);
                break;
            case "destination":
                var xyz = a.TryGetProperty("x", out _) || a.TryGetProperty("z", out _)
                    ? Surface(a).Xyz : a.GetProperty("xyz").Deserialize<float[]>();
                if (xyz == null || xyz.Length != 3 || xyz.Any(v=>!float.IsFinite(v) || Math.Abs(v)>100000)) throw new InvalidDataException(Lang.Pick("坐标无效。", "Invalid coordinates."));
                var block = d.Layout.Blocks.Single(b=>b.Name=="ContentsMiscSaveData");
                var field = Fields(d, block.Name).Named("_savedTraceSelfDestinationData");
                if (field.TypeName!="float3") throw new InvalidDataException(Lang.Pick("未识别的目的地类型。", "Unknown destination type."));
                WriteVector(d,$"b{block.Index}/{field.FieldIndex}",xyz);
                break;
            case "time": d.AdvanceFieldTime(d.ReadFieldTime().After(0, a.Key("value"),0)); break;
            default: throw new InvalidOperationException(Lang.Pick("未知操作。", "Unknown action."));
        }
    }

    static void ForgetScene(SaveDocument d, string id)
    {
        DlcContent.Refuse(DlcContent.Shared.Scenes.Contains(id));
        const string name = "DiscoveredLevelGimmickSceneObjectSaveData";
        var list = Fields(d,name).Named("_discoveredLevelGimmickSceneObjectSaveDataList");
        int index = d.Layout.TypeIndex("LevelGimmickSceneObjectElementSaveData");
        var type = d.Layout.Types[index];
        if (!d.ReadMap().Discoveries.TryGetValue(id, out var found) || found.Completed == 1)
            throw new InvalidOperationException(Lang.Pick("无法移除已完成的场景记录。", "Cannot remove a completed discovery."));
        var rows = list.ListElements.Select(row=>RecordLists.Fields(d.blob,type,row) ?? throw new InvalidDataException(Lang.Pick("场景数据不受支持。", "Unsupported scene data."))).ToList();
        if (!RecordLists.ListBytes(list.StartOffset,type,index,rows).AsSpan().SequenceEqual(d.blob.AsSpan(list.StartOffset,list.EndOffset-list.StartOffset)))
            throw new InvalidDataException(Lang.Pick("场景数据无法无损重建。", "Scene data cannot be rebuilt without data loss."));
        int removed = rows.RemoveAll(row => $"{BitConverter.ToUInt32(row["_levelGimmickSceneObjectInfoKey"].Span)}:{Convert.ToHexStringLower(row["_sceneObjectUuid"].Span)}" == id);
        if (removed!=1) throw new InvalidDataException(Lang.Pick("地图标记不存在或重复。", "Map marker missing or duplicated."));
        var candidate = RecordLists.RewriteRegions(d.blob, n=> new byte[n],
            [(list.StartOffset,list.EndOffset, start=>RecordLists.ListBytes(start,type,index,rows))]);
        d.Transact(candidate,[name],(layout,_)=>{
            if (SaveRecords.Read(candidate,layout,name).Fields.Named(list.Name).ListElements.Length!=rows.Count)
                throw new InvalidDataException(Lang.Pick("场景数量校验失败。", "Scene count verification failed."));
        });
    }

    static (string Path, SaveField Row) Locate(SaveDocument doc, InventoryItem item)
    {
        var block = doc.Layout.Blocks.Single(b=>b.Name==Inventory.ClassName(item.Source));
        int offset = item.RecordOffset;
        (string, SaveField)? Visit(SaveField[] fields, string path)
        {
            for (int i=0; i<fields.Length; i++)
            {
                var f = fields[i];
                if (!f.Present || offset < f.StartOffset || offset >= f.EndOffset) continue;
                string here = path+"/"+i;
                if (f.StartOffset==offset && f.ChildTypeName=="ItemSaveData") return (here,f);
                var hit = Visit(f.ChildFields,here) ?? Visit(f.ListElements,here);
                if (hit!=null) return hit;
            }
            return null;
        }
        return Visit(Fields(doc,block.Name),"b"+block.Index) ?? throw new InvalidOperationException(Lang.Pick("找不到物品记录。", "Item record not found."));
    }
    string PathForItem(InventoryItem item) => Locate(Doc,item).Path;
    static void SetItemField(SaveDocument doc,InventoryItem item,string name,int value)
    {
        var (path,row)=Locate(doc,item);
        var field=row.ChildFields.Named(name);
        Explorer.Set(doc,path+"/"+field.FieldIndex,value.ToString(CultureInfo.InvariantCulture));
    }
}

internal static class Arguments
{
    public static uint Key(this JsonElement e,string name="key") => e.GetProperty(name).GetUInt32();
    public static string Str(this JsonElement e,string name) => e.GetProperty(name).GetString() ?? "";
    public static int Int(this JsonElement e,string name) => e.GetProperty(name).GetInt32();
    public static CheckpointAction Action(this JsonElement e) => e.Str("action") switch
    {
        "skip" => CheckpointAction.Skip, "restart" => CheckpointAction.Restart, "rollback" => CheckpointAction.Rollback,
        _ => throw new InvalidOperationException(Lang.Pick("未知检查点操作。", "Unknown checkpoint action."))
    };
}
