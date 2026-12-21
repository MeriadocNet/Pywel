using System.Text;
using Pywel;

internal static class RecoveryLogTests
{
    static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Recovery logs: " + what);
    }

    public static void Run(string temp)
    {
        string home = Path.Combine(temp, "RecoveryLogs-" + Guid.NewGuid().ToString("N"));
        GameGuard.Running(home);
        string bin = Directory.CreateDirectory(Path.Combine(home, "bin64")).FullName;
        string dir = Directory.CreateDirectory(Path.Combine(home, "Pearl Abyss", "log")).FullName;
        RecoveryLogs.ScanResult Read() => RecoveryLogs.Scan(home, home);
        Check(Read() is { Files: 0, Hits.Length: 0, Truncated: false }, "empty scan");

        // Same header and empty fields as observed in local CampTrace CSV files.
        const string trace = """
            ms,event,group,opcode,name,size,fields
            116795,out,0,2945,MoveItemInventoryToOtherInventoryReq,30,
            116808,in,0,2968,RemoveItemToInventoryAck,30,
            116808,in,0,2374,AddItemToInventoryAck,405,
            120000,in,0,2968,RemoveItemToInventoryAck,30,0=555;1=321;
            120001,out,0,2945,MoveItemInventoryToOtherInventoryReq,30,
            120002,in,0,2968,RemoveItemToInventoryAck,30,itemKey=11;quantity=1
            120002,in,0,2374,AddItemToInventoryAck,405,itemKey=11;quantity=1
            120003,in,0,2968,RemoveItemToInventoryAck,30,itemKey=12;quantity=1
            120003,in,0,2374,AddItemToInventoryAck,405,
            120004,in,0,2968,RemoveItemToInventoryAck,30,"{""itemId"":101,""quantity"":3}"
            120005,in,0,2968,RemoveItemToInventoryAck,30,{"itemId":102,"count":2}
            120006,in,0,2968,RemoveItemToInventoryAck,30,itemKey=103;quantity=4;
            """;
        File.WriteAllText(Path.Combine(bin, "CampTrace-987-123.csv"), trace);
        var result = Read();
        Check(result is { Files: 1, Unresolved: 2, Truncated: false, Hits.Length: 3 }, "ambiguous ACKs and transfers");
        Check(result.Hits.Single(h => h.Key == 101) is { Quantity: 3, Line: 11, File: "CampTrace-987-123.csv", Event: "removed" },
            "quoted payload and location");
        Check(result.Hits.Single(h => h.Key == 102).Quantity == 2 && result.Hits.Single(h => h.Key == 103).Quantity == 4,
            "raw JSON and key-value payloads");

        File.WriteAllText(Path.Combine(dir, "Inventory_log.txt"), """
            [2026-01-01 12:30:00] [Info] ItemLost itemKey=201 qty=1
            action=lost itemID=201 quantity=6
            event=ItemDeleted itemKey = 202
            action=discarded item_key=203 item_count=7
            动作=丢失 物品编号=204 数量=8
            action=lost key=250
            ItemDeleted itemId=251 success=false
            ItemRemoved itemKey=252 reason=move
            ItemLost itemId=253 itemKey=999
            ItemLost itemId=254 quantity=-2
            ItemLost itemId=255 quantity=12.3
            ItemLost itemId=256 quantity=0
            ItemLost itemId=257 quantity=4294967296
            ItemLost itemId=0
            ItemLost itemId=4294967296
            ItemLost itemId=258 action=added
            RemoveItemReq itemId=259 quantity=5
            action=added itemId=260
            itemKey=261
            """, Encoding.Unicode);
        File.WriteAllText(Path.Combine(dir, "Inventory.jsonl"), """
            {"action":"lost","fields":{"itemKey":205,"quantity":"4"}}
            {"event":"deleted","payload":"itemId=206;count=5;"}
            {"event":"removed","itemId":262,"reason":"sale"}
            {"action":"lost","itemKey":263,"itemKey":264}
            {"action":"lost","itemKey":265
            {"action":"lost","itemKey":269,"comment":"\uD800"}
            """);
        File.WriteAllText(Path.Combine(dir, "Items.csv"), "action,itemId,count\nlost,207,9\nbuy,266,1\n");
        string old = Path.Combine(dir, "Inventory.1.log");
        File.WriteAllText(old, "event=lost itemKey=201 qty=99");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-1));
        foreach (var name in new[] { "Launcher_2026_01.log", "chat.log", "ItemChat.txt", "Inventory.private.log", "Inventory.save" })
            File.WriteAllText(Path.Combine(dir, name), "event=lost itemId=267");
        Directory.CreateDirectory(Path.Combine(bin, "nested"));
        File.WriteAllText(Path.Combine(bin, "nested", "Item.log"), "event=lost itemId=268");
        result = Read();
        Check(!result.Truncated && result.Files == 5 && result.Hits.Select(h => h.Key).Order()
            .SequenceEqual(new uint[] { 101, 102, 103, 201, 202, 203, 204, 205, 206, 207 }), "allowlist, ambiguity and supported formats");
        Check(result.Hits.Single(h => h.Key == 201) is { Quantity: 6, Line: 2, Event: "lost" } &&
            result.Hits.Single(h => h.Key == 202) is { Quantity: null, Event: "deleted" } &&
            result.Hits.Single(h => h.Key == 203) is { Quantity: 7, Event: "discarded" }, "no invented or accumulated quantity");

        File.WriteAllText(Path.Combine(bin, "Inventory.log"), "event=lost itemId=301 " + new string(' ', 10000) +
            "\nevent=lost itemId=302\n");
        using (var large = File.Create(Path.Combine(dir, "Inventory-2.log"))) large.SetLength(3 << 20);
        result = Read();
        Check(result.Truncated && result.Hits.All(h => h.Key != 301) && result.Hits.Any(h => h.Key == 302 && h.Line == 2),
            "line and file limits");
        Console.WriteLine("PASS recovery logs, transfer exclusion, bounded parsing, source location and deduplication");
    }
}
