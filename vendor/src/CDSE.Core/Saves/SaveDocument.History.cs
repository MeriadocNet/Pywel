using System.Buffers.Binary;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    // The same command must produce byte-identical rows even when reapplied later.
    internal ulong? ItemPushTime { get; set; }

    // Replay begins at the opened data, but dirty comparisons must always use
    // the last verified disk state, including after multiple in-session saves.
    internal static SaveDocument ForReplay(string path, byte[] disk, byte[] opened)
    {
        var doc = new SaveDocument(path, disk, SaveContainer.Decode(opened).Blob);
        if (!ReferenceEquals(disk, opened)) doc.savedBlob = SaveContainer.Decode(disk).Blob;
        return doc;
    }

    // Reconstruct the original allocator floor during an inventory command.
    // A later save may already have advanced the live lobby beyond this point.
    internal bool ReplayWithCounter(ulong? floor, Func<bool> edit)
    {
        if (floor == null) return edit();
        byte[] live = lobbyFile ?? throw new InvalidOperationException(Lang.Pick("缺少配套的物品流水号。", "Missing item serial number in the companion save."));
        var (raw, offset, value) = LobbyCounter(live);
        if (HighestNumber() > floor.Value)
            throw new InvalidOperationException(Lang.Pick("物品流水号已被另一项操作使用。", "Another action has already used this item serial number."));
        if (value == floor.Value) return edit();
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(offset), floor.Value);
        lobbyFile = SaveContainer.Encode(live, raw);
        try { return edit(); }
        finally { lobbyFile = live; }
    }
}
