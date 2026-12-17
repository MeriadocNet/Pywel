using System.Buffers.Binary;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    internal const string WantedBlock = "WantedRegionData";
    internal const ushort CurrencyBag = 1;

    // The points spendable at a contribution shop are ordinary stacks in the currency bag.
    // Return replacements so the sublevel and balance can be committed as a single edit.
    internal IEnumerable<(int Start, int End, Func<int, byte[]> Encode)> ContributionBalance(
        uint key, InventoryItem? item, ulong value)
    {
        if (key is not (1000658 or 1001753 or 1001754 or 1001755 or 1001759 or 1003749) || value > MaxQuantity ||
            item != null && (item.Source != ItemSource.Inventory || item.Bag != CurrencyBag || item.Key != key || item.Snapshot != snapshot))
            throw new InvalidDataException(Lang.Pick("无效的贡献度货币。", "Invalid contribution currency."));
        if (value == (item?.Quantity ?? 0)) return [];
        if (item == null)
        {
            var row = With(PlainRow(key, value), ("_itemNo", Bytes(NewNumbers(1)[0], 8)), ("_isNewMark", new byte[] { 1 }));
            return AppendRegions(CurrencyBag, [row]);
        }
        if (value != 0)
            return [(item.QuantityOffset, item.QuantityOffset + 8, _ => BitConverter.GetBytes(value))];
        // Leave a present, possibly empty list. Do not leave a zero-sized stack in a used slot.
        var list = Bag(CurrencyBag)!.ChildFields.Named("_itemList");
        var rows = list.Elements("ItemSaveData");
        var held = rows.Single(r => r.StartOffset == item.RecordOffset);
        return [(list.StartOffset + 1, list.StartOffset + 5, _ => BitConverter.GetBytes(rows.Length - 1)),
                (held.StartOffset, held.EndOffset, _ => [])];
    }

    // A bounty is a flat top-level record per faction. A cleared bounty has no table entry.
    // Records before the edit move by one table entry, later ones also move by the payload size.
    internal static byte[] ResizeBountyTable(byte[] raw, int index, byte[]? insert)
    {
        var layout = ParcLayout.Parse(raw);
        var block = layout.Blocks[index];
        bool adding = insert != null;
        if (adding ? block.Name != "QuestSaveData" || insert!.Length == 0 : block.Name != WantedBlock)
            throw new InvalidDataException(Lang.Pick("无法定位通缉记录。", "Cannot locate the regional bounty record."));
        var (pointers, _, _) = ParcReader.Validate(raw, layout);
        int delta = adding ? 1 : -1, payload = adding ? insert!.Length : -block.Size;
        int table = layout.SchemaEnd + 12, entry = table + 20 * index, at = block.Offset;
        byte[] result = new byte[checked(raw.Length + delta * 20 + payload)];
        raw.AsSpan(0, entry).CopyTo(result);
        int from = entry + (adding ? 0 : 20), to = entry + (adding ? 20 : 0);
        raw.AsSpan(from, at - from).CopyTo(result.AsSpan(to));
        raw.AsSpan(at + (adding ? 0 : block.Size)).CopyTo(result.AsSpan(at + 20 * delta + (adding ? payload : 0)));
        int Move(int position) => position + 20 * delta + (position < at ? 0 : payload);
        void Write(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(offset), value);
        // All object pointers address the zero word immediately after the pointer.
        foreach (int pointer in pointers) Write(Move(pointer), Move(pointer) + 4);
        foreach (var kept in layout.Blocks)
        {
            if (!adding && kept.Index == index) continue;
            int nextIndex = kept.Index < index ? kept.Index : kept.Index + delta;
            Write(table + 20 * nextIndex + 12, Move(kept.Offset));
        }
        if (adding)
        {
            Write(entry, layout.TypeIndex(WantedBlock));
            Write(entry + 4, -1);
            Write(entry + 8, -1);
            Write(entry + 12, at + 20);
            Write(entry + 16, payload);
            insert!.CopyTo(result, at + 20);
        }
        Write(layout.SchemaEnd + 4, layout.Blocks.Count + delta);
        Write(layout.SchemaEnd + 8, result.Length);
        return result;
    }
}
