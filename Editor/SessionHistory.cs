using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CDSE.Core.Saves;

namespace Pywel;

internal sealed partial class Session
{
    // Keep replay data independently of the core's bounded native undo buffers.
    // Never keep a reference to a dropped native snapshot or an old document.
    private const int MaxCommands = 4096, MaxBytes = 64 * 1024 * 1024;
    private List<Command> edits = [];

    private sealed record ItemIdentity(ItemSource Source, ulong Number, uint Key, ushort Bag, ushort Store,
        ulong Owner, uint Character, string Slot)
    {
        public static ItemIdentity Of(InventoryItem item) => new(item.Source, item.Number, item.Key,
            item.Bag, item.StoreKey, item.OwnerNumber, item.OwnerCharacter, item.OwnerSlot);

        public InventoryItem Resolve(SaveDocument doc)
        {
            var matches = doc.Items.Where(i => i.Number == Number && Of(i) == this).Take(2).ToArray();
            return matches is [var found] ? found :
                throw new InvalidOperationException(Lang.Pick("原物品已不存在或标识不唯一，无法安全定位。", "The original item is missing or its ID is ambiguous. Cannot safely locate it."));
        }
    }

    // Native is true for a recorded change, false for a replayed command that
    // no longer changes anything, null when no corresponding fast undo exists.
    private sealed record Command(string Op, string Label, bool Lobby, byte[] Args, int Size,
        ItemIdentity? Item, string? Target, ulong? Counter, ulong PushTime, bool Enabled = true, bool Undone = false,
        bool? Native = true, bool SavedEnabled = false)
    {
        public long Bytes => Args.Length + 2L * Label.Length;
        public SaveDocument Document(Slot slot) => Lobby ? slot.Lobby ??
            throw new InvalidOperationException(Lang.Pick("缺少配套存档。", "Companion save missing.")) : slot.Main;

        public JsonDocument Arguments()
        {
            if (Size == Args.Length) return JsonDocument.Parse(Args);
            using var input = new MemoryStream(Args, writable: false);
            using var reader = new BrotliStream(input, CompressionMode.Decompress);
            byte[] full = new byte[Size];
            reader.ReadExactly(full);
            return JsonDocument.Parse(full);
        }
    }

    private static InvalidOperationException Limit() =>
        new(Lang.Pick("本次操作记录已达容量限制。请先写入存档或导出副本，然后重新打开存档再继续编辑。", "Session history is full. Save or export your changes, then reopen the save to continue."));

    private static Command Capture(string op, JsonElement arg, SaveDocument doc, bool lobby, out InventoryItem? item)
    {
        string label = arg.TryGetProperty("label", out var text) && text.ValueKind == JsonValueKind.String
            ? text.GetString()! : op;
        if (label.Length > 2048) throw new InvalidDataException(Lang.Pick("操作名称过长。", "Action name is too long."));
        item = op is "quantity" or "delete" or "enchant" or "durability" or "sockets" or "gems" or "customize" or "dyeGear"
            ? doc.Items[arg.Int("index")] : null;
        string? target = FieldIdentity(op, arg, doc);
        var bytes = Encoding.UTF8.GetBytes(arg.GetRawText());
        int size = bytes.Length;
        if (size > MaxBytes) throw Limit();
        if (size >= 1024)
        {
            using var packed = new MemoryStream();
            using (var writer = new BrotliStream(packed, CompressionLevel.Fastest, leaveOpen: true)) writer.Write(bytes);
            if (packed.Length < size) bytes = packed.ToArray();
        }
        var counter = op is "recoverItem" or "add" or "quantity" or "editRegion" or "editDlcProgress" or "editProgress" or "editAnimal" or "wear" or "rosterAnimal" or "editMercenary" or "animalSkillGear" or "editWarehouse" or "editCargo" ? doc.GeneratedNumber() : null;
        return new(op, label, lobby, bytes, size, item == null ? null : ItemIdentity.Of(item), target, counter,
            checked((ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
    }

    // Raw paths contain list indices. Capture row identities to avoid silently
    // editing a neighbour after an earlier row was inserted or removed.
    private static string? FieldIdentity(string op, JsonElement arg, SaveDocument doc)
    {
        if (op is not ("setTree" or "setField")) return null;
        string path = arg.Str("path");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(string s) => hash.AppendData(Encoding.UTF8.GetBytes(s + "\0"));
        var parts = path.Split('/');
        if (!parts[0].StartsWith('b') || !int.TryParse(parts[0].AsSpan(1), out int index) ||
            index < 0 || index >= doc.Layout.Blocks.Count) throw new InvalidDataException(Lang.Pick("无效的字段路径。", "Invalid field path."));
        var block = doc.Layout.Blocks[index];
        Add(block.Name);
        Add(doc.Layout.Blocks.Take(index).Count(b => b.Name == block.Name).ToString(CultureInfo.InvariantCulture));
        var fields = ParcReader.Read(doc.blob, doc.Layout, block).Fields;
        if (block.Name == "WantedRegionData")
            foreach (var key in fields.Where(f => f.Name == "_factionKey" && f.Present))
                hash.AppendData(doc.blob.AsSpan(key.StartOffset, key.EndOffset - key.StartOffset));
        SaveField? parent = null;
        for (int level = 1; level < parts.Length; level++)
        {
            if (parent?.MetaKind == 3)
            {
                hash.AppendData(doc.blob.AsSpan(parent.StartOffset, parent.EndOffset - parent.StartOffset));
                break;
            }
            if (!int.TryParse(parts[level], NumberStyles.None, CultureInfo.InvariantCulture, out int i) ||
                i < 0 || i >= fields.Length) throw new InvalidDataException(Lang.Pick("原字段已不存在。", "The original field no longer exists."));
            var f = fields[i];
            Add(f.Name); Add(f.ChildTypeName);
            if (parent?.MetaKind is 6 or 7)
            {
                bool identified = false;
                if (parent.MetaKind == 7)
                {
                    hash.AppendData(doc.blob.AsSpan(f.ChildPayloadOffset - 12, 8));
                    identified = true;
                }
                foreach (var key in f.ChildFields.Where(k => k.Present && k.MetaKind is 0 or 2 &&
                    (k.Name.EndsWith("Key", StringComparison.OrdinalIgnoreCase) ||
                     k.Name is "_itemNo" or "_mercenaryNo" or "_sceneObjectUuid")))
                {
                    Add(key.Name);
                    hash.AppendData(doc.blob.AsSpan(key.StartOffset, key.EndOffset - key.StartOffset));
                    identified = true;
                }
                if (!identified) Add(Explorer.JsonText(doc, string.Join('/', parts.Take(level + 1))));
            }
            parent = f;
            fields = f.MetaKind is 6 or 7 ? f.ListElements : f.ChildFields;
        }
        // A whole-tree replacement must not accidentally reinstate data from
        // a disabled predecessor that was included in the submitted JSON.
        if (op == "setTree") Add(Explorer.JsonText(doc, path));
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private bool Execute(Command command, JsonElement arg, SaveDocument doc, InventoryItem? item)
    {
        var previous = doc.Position == 0 ? null : doc.History[doc.Position - 1];
        doc.ItemPushTime = command.PushTime;
        try { Apply(command.Op, arg, doc, item); }
        finally { doc.ItemPushTime = null; }
        return doc.Position > 0 && previous != doc.History[doc.Position - 1];
    }

    private bool Append(Slot slot, List<Command> plan, string op, JsonElement arg)
    {
        bool lobby = (op is "setTree" or "setField") && arg.TryGetProperty("lobby", out var flag) && flag.GetBoolean();
        var doc = lobby ? slot.Lobby ?? throw new InvalidOperationException(Lang.Pick("没有配套存档。", "Companion save missing.")) : slot.Main;
        var command = Capture(op, arg, doc, lobby, out var item);
        if (plan.Count >= MaxCommands || plan.Sum(c => c.Bytes) + command.Bytes > MaxBytes) throw Limit();
        if (!Execute(command, arg, doc, item))
        {
            // A later stroke inside an earlier one can be redundant now yet
            // become visible if the earlier stroke is subsequently disabled.
            if (op != "fogEdit" || !arg.TryGetProperty("mask", out _)) return false;
            command = command with { Native = false };
        }
        if (command.Counter != null && doc.GeneratedNumber() == command.Counter)
            command = command with { Counter = null };
        plan.Add(command);
        return true;
    }

    private void Replay(List<Command> plan)
    {
        var scratch = Current.ReplayBaseline();
        for (int i = 0; i < plan.Count; i++)
        {
            var step = plan[i];
            if (!step.Enabled) { plan[i] = step with { Native = null }; continue; }
            try
            {
                var doc = step.Document(scratch);
                using var request = step.Arguments();
                if (FieldIdentity(step.Op, request.RootElement, doc) != step.Target)
                    throw new InvalidOperationException(Lang.Pick("原字段或对象的内容已变化。", "The original field or object has changed."));
                var item = step.Item?.Resolve(doc);
                bool recorded = doc.ReplayWithCounter(step.Counter, () => Execute(step, request.RootElement, doc, item));
                plan[i] = step with { Native = recorded };
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                throw new InvalidOperationException(Lang.Pick($"无法重放第 {i + 1} 项「{step.Label}」。{error.Message} 请先停用依赖此操作的记录。", $"Cannot replay action {i + 1} ({step.Label}). {error.Message} Disable dependent changes first."), error);
            }
        }
        if (scratch.SyncCommittedCounter())
            for (int i = 0; i < plan.Count; i++)
                if (plan[i].Lobby) plan[i] = plan[i] with { Native = null };
        (Active, edits) = (scratch, plan);
    }

    private void Toggle(JsonElement arg)
    {
        int i = arg.Int("index");
        if (i < 0 || i >= edits.Count) throw new InvalidOperationException(Lang.Pick("操作记录已失效。", "This history entry is no longer available."));
        bool enabled = arg.GetProperty("enabled").GetBoolean();
        if (edits[i].Enabled == enabled) return;
        var plan = edits.ToList();
        // Reactivating a later undone step leaves preceding undone steps off.
        // They remain individually selectable, outside the linear redo suffix.
        if (enabled)
            for (int j = 0; j < i; j++)
                if (plan[j].Undone) plan[j] = plan[j] with { Undone = false };
        plan[i] = plan[i] with { Enabled = enabled, Undone = false };
        Replay(plan);
    }

    private void Move(bool redo)
    {
        int i = redo ? edits.FindIndex(c => c.Undone) : edits.FindLastIndex(c => c.Enabled);
        if (i < 0) return;
        var step = edits[i];
        var doc = step.Document(Current);
        var next = step with { Enabled = redo, Undone = !redo };
        if (step.Native == null || (step.Native == true && !(redo ? doc.CanRedo : doc.CanUndo)))
        {
            var plan = edits.ToList();
            plan[i] = next;
            Replay(plan);
            return;
        }
        if (step.Native == true)
        {
            if (redo) doc.Redo();
            else doc.Undo();
        }
        edits[i] = next;
    }

    private void Batch(JsonElement arg)
    {
        if (!arg.TryGetProperty("steps", out var steps) || steps.ValueKind != JsonValueKind.Array ||
            steps.GetArrayLength() is 0 or > MaxCommands) throw new InvalidDataException(Lang.Pick("无效的迷雾操作列表。", "Invalid fog action list."));
        var scratch = Current.ReplayBaseline(rewind: false);
        // Prime the isolated pair from current RAM, without replaying every older
        // brush for every batch. Crossing this boundary uses command replay.
        static void Prime(SaveDocument from, SaveDocument to)
        {
            if (from.IsDirty)
                to.Transact((byte[])from.blob.Clone(), from.Layout.Blocks.Select(b => b.Name).Distinct().ToArray());
        }
        Prime(Doc, scratch.Main);
        if (Current.Lobby != null) Prime(Current.Lobby, scratch.Lobby!);
        var plan = edits.Where(c => !c.Undone).Select(c => c with { Native = null }).ToList();
        int prior = plan.Count;
        foreach (var step in steps.EnumerateArray())
        {
            if (step.ValueKind != JsonValueKind.Object) throw new InvalidDataException(Lang.Pick("无效的迷雾操作。", "Invalid fog action."));
            Append(scratch, plan, "fogEdit", step);
        }
        if (plan.Count != prior) (Active, edits) = (scratch, plan);
    }

    public object Change(string op, JsonElement arg)
    {
        if (arg.Int("revision") != Revision) throw new InvalidOperationException(Lang.Pick("存档已更新，请重新选择记录。", "The save has changed. Select the record again."));
        if (op == "recoverItem") arg = PrepareRecovery(arg);
        switch (op)
        {
            case "undo": Move(false); break;
            case "redo": Move(true); break;
            case "historyToggle": Toggle(arg); break;
            case "fogBatch": Batch(arg); break;
            default:
                var plan = edits.Where(e => !e.Undone).ToList();
                if (Append(Current, plan, op, arg)) edits = plan;
                break;
        }
        Revision++;
        return Summary();
    }
}
