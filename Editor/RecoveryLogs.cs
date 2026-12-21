using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pywel;

// Local, read-only evidence. An acknowledgement describes an inventory event,
// not necessarily a loss. Do not infer keys from opcodes, sizes or positions.
internal static class RecoveryLogs
{
    internal sealed record Hit(uint Key, uint? Quantity, string File, int Line, string Event);
    internal sealed record ScanResult(int Files, int Unresolved, bool Truncated, Hit[] Hits);

    const int MaxFiles = 64, MaxFile = 2 << 20, MaxBytes = 12 << 20;
    const int MaxLines = 120000, MaxChars = 8192, MaxKeys = 512;
    static readonly UTF8Encoding Utf8 = new(false, true);
    static readonly Regex FileName = new(
        @"^(?:(?:cd|crimson[ _-]?desert)[ _.-]*)?(?:camptrace|game|client|inventory|items?|item[ _-]?(?:loss|change|recovery)|lost[ _-]?items?|loot|cd|crimson[ _-]?desert)(?:[ _-]?(?:log|history|events?|trace|tracker|audit))?[ ._-]*[0-9._-]*\.(?:csv|log|txt|jsonl|ndjson)(?:\.\d+)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    static bool Plain(DirectoryInfo dir) => dir.Exists && !dir.Attributes.HasFlag(FileAttributes.ReparsePoint);
    static bool FileError(Exception ex) => ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    internal static ScanResult Scan(string? game, string? local = null)
    {
        local ??= Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var files = new List<FileInfo>();
        bool cut = false;
        void Find(string? root, params string[] folders)
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) return;
            try
            {
                var dir = new DirectoryInfo(root);
                for (var parent = dir; parent != null; parent = parent.Parent)
                    if (!Plain(parent)) return;
                foreach (var part in folders)
                {
                    dir = new DirectoryInfo(Path.Combine(dir.FullName, part));
                    if (!Plain(dir)) return;
                }
                int seen = 0;
                foreach (var f in dir.EnumerateFiles())
                {
                    if (++seen > 4096) { cut = true; break; }
                    if (f.Name.Length <= 96 && FileName.IsMatch(f.Name) &&
                        !f.Attributes.HasFlag(FileAttributes.ReparsePoint) && f.Length > 0) files.Add(f);
                }
            }
            catch (Exception e) when (FileError(e)) { cut = true; }
        }
        Find(local, "Pearl Abyss", "log");
        Find(game, "bin64");
        int scanned = 0, attempts = 0, unresolved = 0, budget = MaxBytes, lines = MaxLines;
        var hits = new Dictionary<uint, Hit>();
        // Newest file first, last accepted occurrence within that file.
        // Rotated logs frequently repeat events. Never sum their quantities.
        foreach (var file in files.OrderByDescending(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal))
        {
            if (++attempts > MaxFiles || lines <= 0) { cut = true; break; }
            if (file.Length > MaxFile || file.Length > budget) { cut = true; continue; }
            string text;
            try
            {
                using var input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                var length = input.Length;
                if (length > MaxFile || length > budget) { cut = true; continue; }
                budget -= (int)length;
                var bytes = new byte[(int)length];
                input.ReadExactly(bytes);
                text = Decode(bytes);
                if (text.Contains('\0')) { cut = true; continue; }
            }
            catch (Exception e) when (FileError(e)) { cut = true; continue; }

            scanned++;
            string[]? columns = null;
            int lineNo = 0;
            bool moving = false;
            var recent = new Dictionary<uint, Hit>();
            (string Ms, Hit Candidate)? pending = null;
            void Accept(Hit h)
            {
                if (hits.ContainsKey(h.Key)) return;
                if (hits.Count + recent.Count >= MaxKeys && !recent.ContainsKey(h.Key)) { cut = true; return; }
                recent[h.Key] = h;
            }
            foreach (var raw in text.AsSpan().EnumerateLines())
            {
                lineNo++;
                if (--lines < 0) { cut = true; break; }
                if (raw.Length > MaxChars) { cut = true; continue; }
                var value = raw.Trim();
                if (value.IsEmpty || value[0] == '#') continue;
                var row = new Entry();
                var line = value.ToString();
                if (lineNo == 1 && line.Contains(',') && !line.StartsWith('{') &&
                    Csv(line) is { } header && header.Any(h => Normalize(h) is "event" or "action" or "operation" or "eventtype" or "事件" or "动作"))
                {
                    columns = header.Select(Normalize).ToArray();
                    continue;
                }
                if (columns != null)
                {
                    if (Csv(line, columns[^1] == "fields" ? columns.Length : 0) is not { } cells || cells.Length != columns.Length) continue;
                    for (int i = 0; i < columns.Length; i++) row.Field(columns[i], cells[i]);
                }
                else row.Parse(line);

                // CampTrace reports an inventory move as a request followed by
                // a RemoveItemToInventoryAck and an AddItemToInventoryAck.
                if (pending is { } prev)
                {
                    if (!row.Add || row.Ms != prev.Ms) Accept(prev.Candidate);
                    pending = null;
                }
                if (row.Move) { moving = true; continue; }
                if (row.Add) { moving = false; continue; }
                if (row.Loss == null) continue;
                bool transfer = moving && row.Ack;
                moving = false;
                if (row.Key == null || row.Invalid) { unresolved++; continue; }
                if (transfer) continue;
                var h = new Hit(row.Key.Value, row.Qty, file.Name, lineNo, row.Loss);
                if (row.Ack && row.Ms != "") pending = (row.Ms, h);
                else Accept(h);
            }
            if (pending is { } last && lines >= 0) Accept(last.Candidate);
            foreach (var h in recent.Values.OrderByDescending(h => h.Line)) hits.Add(h.Key, h);
        }
        return new(scanned, unresolved, cut, hits.Values.ToArray());
    }

    static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(Encoding.Unicode.Preamble)) return new UnicodeEncoding(false, false, true).GetString(bytes[2..]);
        if (bytes.StartsWith(Encoding.BigEndianUnicode.Preamble)) return new UnicodeEncoding(true, false, true).GetString(bytes[2..]);
        return Utf8.GetString(bytes.StartsWith(Encoding.UTF8.Preamble) ? bytes[3..] : bytes);
    }

    // Single-line CSV only. Some tracers write an unquoted JSON object as
    // their final fields column. Preserve that object, including its commas.
    static string[]? Csv(string line, int payloadColumn = 0)
    {
        var cells = new List<string>();
        int pos = 0;
        while (cells.Count < 48)
        {
            if (pos < line.Length && line[pos] == '"')
            {
                var sb = new StringBuilder();
                pos++;
                while (true)
                {
                    if (pos == line.Length) return null;
                    if (line[pos++] != '"') { sb.Append(line[pos - 1]); continue; }
                    if (pos == line.Length || line[pos] != '"') break;
                    sb.Append('"');
                    pos++;
                }
                cells.Add(sb.ToString().Trim());
            }
            else
            {
                int end = cells.Count + 1 == payloadColumn ? -1 : line.IndexOf(',', pos);
                if (end < 0) end = line.Length;
                cells.Add(line[pos..end].Trim());
                pos = end;
            }
            if (pos == line.Length) return cells.ToArray();
            if (line[pos++] != ',') return null;
        }
        return null;
    }

    static string Normalize(string s) => s.Trim().Replace("_", "").Replace("-", "").ToLowerInvariant();

    sealed class Entry
    {
        public bool Invalid, Move, Add, Ack;
        public string Ms = "";
        public uint? Key, Qty;
        public string? Loss;

        static string? LossType(string s) => s switch
        {
            "lost" or "itemlost" or "lostitem" or "itemloss" or "丢失" or "遗失" or "物品丢失" => "lost",
            "delete" or "deleted" or "itemdeleted" or "deleteitem" or "deleteitemack" or "删除" or "物品删除" => "deleted",
            "discard" or "discarded" or "itemdiscarded" or "discarditem" or "丢弃" or "物品丢弃" => "discarded",
            "remove" or "removed" or "removeitem" or "itemremoved" or "removeitemtoinventoryack" or "移除" or "物品移除" => "removed",
            _ => null
        };

        void Number(ref uint? target, string value, uint max)
        {
            if (!uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ||
                n == 0 || n > max || target != null && target != n) Invalid = true;
            else target = n;
        }

        public void Field(string name, string value, bool nested = false)
        {
            var s = Normalize(value);
            switch (name)
            {
                case "ms": Ms = value; break;
                case "event": case "action": case "operation": case "eventtype": case "动作": case "事件":
                case "name":
                    if (name == "name" && s is not ("removeitemtoinventoryack" or "moveiteminventorytootherinventoryreq" or "additemtoinventoryack")) break;
                    if (s == "in") break;
                    if (s == "moveiteminventorytootherinventoryreq") Move = true;
                    if (s == "additemtoinventoryack") Add = true;
                    if (s == "removeitemtoinventoryack") Ack = true;
                    string? kind = LossType(s);
                    if (kind == null || Loss != null && Loss != kind) Invalid = true;
                    else Loss = kind;
                    break;
                case "itemkey": case "itemid": case "物品编号": case "物品id":
                    Number(ref Key, value, uint.MaxValue); break;
                case "count": case "quantity": case "qty": case "itemcount": case "itemquantity": case "数量":
                    if (value.Length > 0) Number(ref Qty, value, 999999999);
                    break;
                case "status": case "result": Invalid |= s is not ("success" or "ok" or "0" or "成功"); break;
                case "success": Invalid |= s is not ("true" or "1" or "yes"); break;
                case "reason": case "cause": case "context":
                    Invalid |= value.Length > 0 && LossType(s) == null; break;
                case "sourcebag": case "targetbag": case "toinventory": case "targetinventory":
                    Invalid |= value.Length > 0; break;
                case "fields": case "payload":
                    if (nested) Invalid = true;
                    else Parse(value, true);
                    break;
            }
        }

        public void Parse(string text, bool nested = false)
        {
            text = text.Trim();
            if (text.StartsWith('{'))
            {
                try
                {
                    using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 4 });
                    foreach (var p in doc.RootElement.EnumerateObject())
                        Field(Normalize(p.Name), p.Value.ToString(), nested);
                }
                // Accessing an escaped property name/value can also reject
                // an incomplete UTF-16 surrogate in otherwise valid JSON.
                catch (Exception e) when (e is JsonException or InvalidOperationException) { Invalid = true; }
                return;
            }
            text = Regex.Replace(text, @"\s*[:=]\s*", "=", RegexOptions.NonBacktracking);
            foreach (string token in text.Split([' ', '\t', ';', ','], StringSplitOptions.RemoveEmptyEntries))
            {
                int at = token.IndexOf('=');
                if (at > 0 && !char.IsDigit(token[0]) && token[0] != '[')
                {
                    Field(Normalize(token[..at]), token[(at + 1)..].Trim('"'), nested);
                    continue;
                }
                var word = Normalize(token.Trim('[', ']'));
                if (LossType(word) != null) Field("action", word);
                else if (word is not ("info" or "warn" or "warning" or "inventory" or "item" or "items" or "log")
                    && !word.All(c => char.IsAsciiDigit(c) || c is ':' or '=' or '.' or '/')) Invalid = true;
            }
        }
    }
}
