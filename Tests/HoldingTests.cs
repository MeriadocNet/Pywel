using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

internal static class HoldingTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + message);
    }

    // Tests/Program supplies a private slot copy. Exercise the session API so
    // selective replay has to find all rows again after a structural change.
    public static void Run(Session s)
    {
        SaveDocument Main() => s.Active!.Main;
        JsonElement Read(string op) => JsonSerializer.SerializeToElement(s.Read(op, JsonSerializer.SerializeToElement(new { })));
        JsonElement History() => JsonSerializer.SerializeToElement(s.Summary()).GetProperty("history");
        int Enabled() => History().EnumerateArray().Count(e => e.GetProperty("enabled").GetBoolean());
        void Apply(string op, object? args = null)
        {
            var input = JsonSerializer.SerializeToNode(args ?? new { })!.AsObject();
            input["revision"] = s.Revision;
            s.Change(op, JsonSerializer.SerializeToElement(input));
        }
        void Reject(string op, object args)
        {
            var before = (s.Revision, Main().BlobSha256, History().GetRawText());
            try { Apply(op, args); }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException)
            {
                Check(before == (s.Revision, Main().BlobSha256, History().GetRawText()), op + " rejects atomically");
                return;
            }
            throw new InvalidOperationException("Unexpectedly accepted invalid " + op);
        }
        int edits = 0;
        void Edit(string op, object request)
        {
            int n = Enabled();
            Apply(op, request);
            Check(Enabled() == n + 1, op + " creates one operation");
            edits++;
        }
        string original = Main().BlobSha256;
        string? lobby = s.Active!.Lobby?.BlobSha256;
        string journal = JsonSerializer.Serialize(Journal.Read(Main()));

        var camp = Read("camp");
        var resources = camp.GetProperty("resources").EnumerateArray().Where(r => r.GetProperty("editable").GetBoolean())
            .Select(r => new
            {
                key = r.GetProperty("key").GetUInt32(),
                value = r.GetProperty("value").GetUInt64() == 125 ? 126 : 125
            }).ToArray();
        var facilities = camp.GetProperty("facilities").EnumerateArray().ToDictionary(r => r.GetProperty("key").GetString()!);
        Check(facilities.Count == 5 && camp.GetProperty("resources").GetArrayLength() == 5, "camp fields");
        bool established = facilities["camp"].GetProperty("editable").GetBoolean();
        var builds = new[]
        {
            new { key = "camp", value = facilities["camp"].GetProperty("value").GetInt32() == 2 ? 3 : 2 },
            new { key = "farm", value = 1 - facilities["farm"].GetProperty("value").GetInt32() }
        };
        Reject("editCamp", new { resources, facilities = new[] { new { key = "camp", value = 1 }, new { key = "pond", value = 1 } } });
        Reject("editCamp", new { resources = new[] { new { key = 1, value = 125 } } });
        if (resources.Length > 0)
            Reject("editCamp", new { resources = new[] { resources[0], resources[0] } });
        int? campIndex = null;
        if (resources.Length > 0 || established)
        {
            var request = new { resources, facilities = established ? builds : [] };
            Edit("editCamp", request);
            campIndex = History().GetArrayLength() - 1;
            Apply("editCamp", request);
            Check(History().GetArrayLength() == campIndex + 1, "no duplicate camp operation");
            foreach (var r in resources)
                Check(Main().Items.Single(i => i.Source == ItemSource.Inventory && i.Bag == 1 && i.Key == r.key).Quantity == (ulong)r.value,
                    "camp stack matches requested amount");
            var after = Read("camp").GetProperty("facilities").EnumerateArray().ToDictionary(r => r.GetProperty("key").GetString()!);
            foreach (var b in request.facilities)
                Check(after[b.key].GetProperty("value").GetInt32() == b.value, "camp expansion or build flag");
        }

        var posts = Read("royalTrading").EnumerateArray().ToArray();
        var post = posts.FirstOrDefault(p => p.GetProperty("editable").GetBoolean() &&
            p.GetProperty("quest").GetUInt32() == 0 && p.GetProperty("mission").GetUInt32() == 0);
        Reject("editRoyal", new { key = 0, item = 1, open = true, count = 1 });
        if (post.ValueKind == JsonValueKind.Object)
        {
            uint key = post.GetProperty("key").GetUInt32();
            var good = post.GetProperty("goods").EnumerateArray()
                .First(g => g.GetProperty("key").GetUInt32() != post.GetProperty("item").GetUInt32());
            uint item = good.GetProperty("key").GetUInt32(), max = good.GetProperty("max").GetUInt32();
            Reject("editRoyal", new { key, item, open = true, count = max + 1 });
            Reject("editRoyal", new { key, item = 1, open = true, count = 1 });
            Edit("editRoyal", new { key, item, open = true, count = max - 1 });
            foreach (var row in Read("royalTrading").EnumerateArray())
            {
                uint id = row.GetProperty("key").GetUInt32();
                if (id == key)
                    Check(row.GetProperty("open").GetBoolean() && row.GetProperty("item").GetUInt32() == item &&
                        row.GetProperty("count").GetUInt32() == max - 1, "royal goods and remaining quota");
                else Check(posts.Single(p => p.GetProperty("key").GetUInt32() == id).GetRawText() == row.GetRawText(),
                    "other royal posts unchanged");
            }
        }

        Estates.Row[] Properties() => ((Estates.View)s.Read("estates", JsonSerializer.SerializeToElement(new { })))
            .groups.SelectMany(g => g.rows).ToArray();
        Reject("editEstate", new { kind = "house", key = 0, value = 16967 });
        foreach (var r in Properties().Where(r => r.kind is "ranch" or "house" or "customers").DistinctBy(r => r.kind))
        {
            Reject("editEstate", new { r.key, r.kind, value = r.max + 1 });
            long value = r.options.Length != 0 ? r.options.First(o => o.value != r.value).value :
                r.value == r.max ? r.value - 1 : r.value + 1;
            Edit("editEstate", new { r.key, r.kind, value });
            Check(Properties().Single(p => p.key == r.key && p.kind == r.kind).value == value, "estate " + r.kind);
        }

        string edited = Main().BlobSha256;
        if (campIndex is int index && edits > 1)
        {
            string other = Read("royalTrading").GetRawText() + Read("estates").GetRawText();
            Apply("historyToggle", new { index, enabled = false });
            Check(Read("camp").GetRawText() == camp.GetRawText() &&
                other == Read("royalTrading").GetRawText() + Read("estates").GetRawText(), "selective camp undo");
            Apply("historyToggle", new { index, enabled = true });
            Check(Main().BlobSha256 == edited, "replayed holdings are byte-identical");
        }
        Check(JsonSerializer.Serialize(Journal.Read(Main())) == journal && s.Active!.Lobby?.BlobSha256 == lobby,
            "holdings preserve quests and lobby");
        // Round-trip through the same compressed container used by the game.
        var encoded = SaveContainer.Encode(File.ReadAllBytes(Main().SourcePath), Main().blob);
        var reopened = new SaveDocument(Main().SourcePath, encoded, SaveContainer.Decode(encoded).Blob);
        Check(reopened.BlobSha256 == edited && JsonSerializer.Serialize(Camp.Read(reopened)) == Read("camp").GetRawText() &&
            JsonSerializer.Serialize(Estates.Read(reopened)) == Read("estates").GetRawText(), "holdings persist");
        if (post.ValueKind == JsonValueKind.Object)
        {
            var saved = Read("royalTrading").EnumerateArray().Single(p => p.GetProperty("key").GetUInt32() == post.GetProperty("key").GetUInt32());
            var fields = SaveRecords.Read(reopened.blob, reopened.Layout, "RoyalSupplySaveData").Fields;
            var row = fields.Named("_royalSupplyElementSaveDataList").Elements("RoyalSupplyElementSaveData")
                .Single(r => r.ChildFields.Named("_royalSupplyKey").Scalar(reopened.blob, "RoyalSupplyKey", 2) == saved.GetProperty("key").GetUInt32());
            Check(row.ChildFields.Named("_isOpen").Scalar(reopened.blob, "bool", 1) == 1 &&
                row.ChildFields.Named("_supplyItemKey").Scalar(reopened.blob, "ItemKey", 4) == saved.GetProperty("item").GetUInt32() &&
                row.ChildFields.Named("_remainSupplyCount").Scalar(reopened.blob, "TStackCount", 8) == saved.GetProperty("count").GetUInt64(),
                "royal trading fields persist");
        }
        for (int i = 0; i < edits; i++) Apply("undo");
        Check(Main().BlobSha256 == original && s.Active!.Lobby?.BlobSha256 == lobby, "undo all holdings");
        Console.WriteLine($"PASS camp, royal trading and estates ({edits} edits, selective undo and persistence)");
    }
}
