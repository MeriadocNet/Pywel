using System.Buffers.Binary;
using CDSE.Core.Saves;
using Pywel;

internal static class SerialNumberTests
{
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Serial numbers: " + detail);
    }

    static void Exhausted(SaveDocument doc, int count)
    {
        try { doc.NewNumbers(count); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Allocated past the signed lobby limit.");
    }

    public static void Run(string input, string temp)
    {
        GameGuard.Running(input);
        var root = Path.Combine(temp, "serial-" + Guid.NewGuid().ToString("N"));
        GameGuard.Running(root);
        var folder = Directory.CreateDirectory(Path.Combine(root, "slot100")).FullName;
        var main = Path.Combine(folder, "save.save");
        var lobby = Path.Combine(folder, "lobby.save");
        var original = new Slot(input, temp);
        var mainBytes = File.ReadAllBytes(input);
        var lobbyBytes = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(input)!, "lobby.save"));
        var raw = original.Main.blob.ToArray();
        var meta = original.Lobby!.blob.ToArray();
        int offset = SaveRecords.Read(meta, original.Lobby.Layout, "LobbySaveData").Fields.Named("_generateNo").StartOffset;
        void SetCounter(ulong counter)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(meta.AsSpan(offset), counter);
            File.WriteAllBytes(lobby, SaveContainer.Encode(lobbyBytes, meta));
        }
        ulong ReadCounter(string dir)
        {
            var data = SaveContainer.Check(Path.Combine(dir, "lobby.save")).Blob;
            return SaveRecords.Read(data, ParcLayout.Parse(data), "LobbySaveData").Fields.Named("_generateNo")
                .Scalar(data, "int64", 8);
        }

        // Build a mixed-ID fixture on any save, including ones without the
        // special 0xFFFFFFFFxxxxxxxx IDs found in some 2.05.00 inventories.
        var numbers = SaveRecords.Read(raw, original.Main.Layout, "InventorySaveData").Fields.Named("_inventorylist")
            .Elements("InventoryElementSaveData").SelectMany(r=>r.ChildFields.Named("_itemList").Elements("ItemSaveData"))
            .Select(r=>r.ChildFields.Named("_itemNo")).Where(f=>f.Present && f.Scalar(raw,"ItemNo",8) is >0 and <long.MaxValue)
            .Take(2).ToArray();
        if (numbers.Length < 2) return;
        ulong tag = 0xFFFFFFFF000002A6UL;
        while (original.Main.Items.Any(i=>i.Number==tag)) tag++;
        ulong floor = Math.Max(1UL << 54, original.Main.GeneratedNumber()!.Value + 1);
        Check(floor < long.MaxValue - 3, "input already exceeds supported serial range");
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(numbers[0].StartOffset), tag);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(numbers[1].StartOffset), floor);
        File.WriteAllBytes(main, SaveContainer.Encode(mainBytes,raw));
        File.WriteAllBytes(lobby,lobbyBytes);
        var slot = new Slot(main,root);
        Check(slot.Main.GeneratedNumber()==floor && slot.Main.NewNumbers(2).SequenceEqual([floor+1,floor+2]),
            "special IDs excluded, large positive IDs retained");
        var export = slot.Export(root);
        Check(ReadCounter(export)==floor && SaveContainer.Check(Path.Combine(export,"save.save")).Blob.AsSpan().SequenceEqual(raw),
            "export advances only the counter and leaves item data intact");
        var exported = SaveDocument.Open(Path.Combine(export,"save.save"));
        Check(exported.Items.Any(i=>i.Number==tag), "special ID lost in export");
        var single = Path.Combine(root,"standalone.save");
        File.Copy(main,single);
        var detached = SaveDocument.Open(single);
        ulong free = detached.NewNumbers(1).Single();
        Check(detached.GeneratedNumber()==null && free>0 && free<floor && raw.AsSpan().IndexOf(BitConverter.GetBytes(free))<0,
            "standalone fallback must count down from a normal ID");
        slot.Commit(null,out var reopened);
        Check(ReadCounter(folder)==floor && reopened.Main.blob.AsSpan().SequenceEqual(raw),
            "commit with special IDs");
        SetCounter((ulong)long.MaxValue-2);
        slot = new Slot(main,root);
        Check(slot.Main.NewNumbers(1).Single()==(ulong)long.MaxValue-1,"last permitted number");
        Exhausted(slot.Main,2);
        SetCounter(ulong.MaxValue);
        slot = new Slot(main,root);
        Exhausted(slot.Main,1);
        try { slot.Commit(null,out _); throw new InvalidOperationException("Invalid lobby counter accepted."); }
        catch (InvalidDataException) { }
        Check(ReadCounter(folder)==ulong.MaxValue,"invalid lobby counter was silently rewritten");
        Console.WriteLine("PASS mixed object IDs, signed serial boundary, export, commit and standalone allocation");
    }
}
