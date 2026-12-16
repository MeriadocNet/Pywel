using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using CDSE.Core.Saves;

namespace Pywel;

/// <summary>
/// Schema-driven view of the current PARC document. Paths address block and child
/// indices, never byte ranges supplied by the UI. All byte ranges come from a
/// fresh parse of the selected block, including after a size-changing edit.
/// </summary>
internal static partial class Explorer
{
    private const int PageSize = 60;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Dictionary<string, string> Titles = new()
    {
        ["CharacterStatusSaveData"] = "角色状态", ["CustomizationSaveData"] = "外观定制",
        ["SubLevelSaveData"] = "等级与经验", ["EquipmentSaveData"] = "装备",
        ["GameEventSaveData"] = "游戏事件", ["NPCScheduleStageManagerSaveData"] = "人物日程",
        ["FactionSpawnStageManagerSaveData"] = "势力生成", ["InventoryItemContentsSaveData"] = "背包与银行",
        ["InventorySaveData"] = "背包", ["StoreSaveData"] = "商店",
        ["SkillUnlockMarkSaveData"] = "技能解锁标记", ["QuestDialogSaveData"] = "任务对话",
        ["MercenaryClanSaveData"] = "佣兵团", ["QuestSaveData"] = "任务进度",
        ["FriendlySaveData"] = "好感度", ["KnowledgeSaveData"] = "知识与技能",
        ["ContentsMiscSaveData"] = "其他进度", ["FogSaveData"] = "地图迷雾",
        ["GameData_GimmickPointData"] = "场景交互点", ["FieldSaveData"] = "场景状态",
        ["RoyalSupplySaveData"] = "王室补给", ["DiscoveredLevelGimmickSceneObjectSaveData"] = "已发现场景物件",
        ["PlayGuideSaveData"] = "教学记录", ["GamePlayVariableSaveData"] = "游戏变量",
        ["FieldNPCSaveData"] = "场景人物", ["FactionSaveData"] = "势力",
        ["TransformSaveData"] = "位置与朝向"
    };

    // Wire contract uses strings even for numbers so that uint64 values survive JavaScript.
    private sealed record Row(string path, string name, string type, string kind, string value,
        bool editable, bool open, bool present, int count, int offset, int size, string hint);
    private sealed record Crumb(string path, string name);
    private sealed record Node(string Path, string Name, SaveField Field, int Mask = -1, bool WholeArray = false)
    {
        public int Bytes => Field.EndOffset - Field.StartOffset;
        public int Length => !Field.Present ? 0 : Field.ChildType is not null ? Field.ChildFields.Length :
            Field.MetaKind switch
            {
                6 or 7 => Field.ListElements.Length,
                3 when Field.MetaSize > 0 => (Bytes - 5) / Field.MetaSize,
                _ => 0
            };
        // Large arrays still provide indexed editing, without sending megabytes of hex to the UI.
        public bool Bulk => Field.MetaKind == 3 && !WholeArray && Bytes <= 131077;
        public bool Array => Field.MetaKind == 3 && !WholeArray && Field.Present && Field.MetaSize > 0;
        public int Children => Length + (Array && Bulk ? 1 : 0);
    }

    public static object Browse(SaveDocument doc, string path, string query, int page)
    {
        path ??= "";
        query = query?.Trim() ?? "";
        var crumbs = new List<Crumb> { new("", "全部数据") };
        var raw = doc.blob;
        var layout = doc.Layout;
        Func<int, Row> at;
        int total;
        if (path == "" || path.StartsWith('g'))
        {
            var rows = Blocks(raw, layout, path, query, crumbs).ToList();
            total = rows.Count;
            at = i => rows[i];
        }
        else
        {
            var node = Resolve(raw, layout, path, crumbs);
            total = node.Children;
            at = i => Describe(raw, Child(node, i));
            if (query.Length > 0)
            {
                var matches = new List<int>();
                for (int i = 0; i < total; i++)
                {
                    var child = Child(node, i);
                    var row = Describe(raw, child);
                    if (Match(row.name, query) || Match(row.type, query) || Match(row.value, query) ||
                        (row.open && Contains(child.Field, query))) matches.Add(i);
                }
                total = matches.Count;
                at = i => Describe(raw, Child(node, matches[i]));
            }
        }
        int pages = Math.Max(1, (total + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 0, pages - 1);
        int first = page * PageSize;
        return new
        {
            path, crumbs, total, page, pageSize = PageSize, pages,
            rows = Enumerable.Range(first, Math.Min(total - first, PageSize)).Select(at).ToArray()
        };
    }

    private static bool Match(string text, string query) => text.Contains(query, StringComparison.OrdinalIgnoreCase);

    private static bool Contains(SaveField field, string query)
    {
        if (Match(field.Name, query) || Match(field.TypeName, query) || Match(field.ChildTypeName, query)) return true;
        foreach (var child in field.ChildFields) if (Contains(child, query)) return true;
        foreach (var child in field.ListElements) if (Contains(child, query)) return true;
        return false;
    }

    private static IEnumerable<Row> Blocks(byte[] raw, ParcLayout layout, string path, string query, List<Crumb> crumbs)
    {
        // Hundreds of independent blocks can share a class. Keep their real block indices.
        foreach (var group in layout.Blocks.GroupBy(b => b.Name))
        {
            var b = group.First();
            string title = Titles.GetValueOrDefault(b.Name, b.Name);
            bool many = group.Count() > 1;
            if (path != "")
            {
                if (!many || path != $"g{b.Index}") continue;
                crumbs.Add(new(path, title));
                foreach (var item in group)
                {
                    var fields = ParcReader.Read(raw, layout, item).Fields;
                    string name = $"#{item.Index}  {Summary(raw, fields)}";
                    if (!Match(name, query) && !Match(item.Name, query) && !fields.Any(f => Contains(f, query))) continue;
                    yield return new($"b{item.Index}", name, item.Name, "block", $"{fields.Length} 个字段",
                        false, true, true, fields.Length, item.Offset, item.Size, title);
                }
                yield break;
            }
            var type = layout.Types[b.TypeIndex];
            if (!Match(title, query) && !Match(b.Name, query) &&
                !type.Fields.Any(f => Match(f.Name, query) || Match(f.TypeName, query)) &&
                !group.Any(x => ParcReader.Read(raw, layout, x).Fields.Any(f => Contains(f, query)))) continue;
            int count = many ? group.Count() : type.Fields.Count;
            yield return new(many ? $"g{b.Index}" : $"b{b.Index}", title, b.Name, many ? "list" : "block",
                many ? $"{count} 个区块" : $"{count} 个字段", false, true, true, count,
                b.Offset, group.Sum(x => x.Size), b.Name);
        }
        if (path != "") throw BadPath();
    }

    private static InvalidDataException BadPath() => new("数据路径已失效，请重新打开区块。");

    private static int Index(string text, int length) =>
        int.TryParse(text, NumberStyles.None, Invariant, out int i) && i >= 0 && i < length ? i : throw BadPath();

    private static Node Resolve(byte[] raw, ParcLayout layout, string path, List<Crumb>? crumbs = null)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 2048 || path[0] != 'b') throw BadPath();
        var parts = path.Split('/');
        var block = layout.Blocks[Index(parts[0][1..], layout.Blocks.Count)];
        var fields = ParcReader.Read(raw, layout, block).Fields;
        string title = Titles.GetValueOrDefault(block.Name, block.Name);
        if (crumbs != null && layout.Blocks.Count(b => b.Name == block.Name) > 1)
        {
            crumbs.Add(new($"g{layout.Blocks.First(b => b.Name == block.Name).Index}", title));
            title = $"#{block.Index}";
        }
        Node node = new(parts[0], title, new SaveField
        {
            Present = true, StartOffset = block.Offset, EndOffset = block.Offset + block.Size,
            ChildType = layout.Types[block.TypeIndex], ChildFields = fields
        });
        crumbs?.Add(new(node.Path, node.Name));
        foreach (string part in parts.Skip(1))
        {
            node = Child(node, Index(part, node.Children));
            crumbs?.Add(new(node.Path, node.Name));
        }
        return node;
    }

    private static Node Child(Node parent, int i)
    {
        var f = parent.Field;
        string path = $"{parent.Path}/{i}";
        if (f.ChildType != null)
        {
            // Block masks follow a u16 length. Object masks precede a 15-byte header.
            int mask = f.ChildPayloadOffset == 0 ? f.StartOffset + 2 : f.ChildPayloadOffset - 15 - f.ChildMaskByteCount;
            return new(path, f.ChildFields[i].Name, f.ChildFields[i], mask);
        }
        if (f.MetaKind is 6 or 7) return new(path, $"[{i}]", f.ListElements[i]);
        if (!parent.Array) throw BadPath();
        if (parent.Bulk && i == 0) return new(path, "整组数据", f, WholeArray: true);
        int index = i - (parent.Bulk ? 1 : 0);
        int start = checked(f.StartOffset + 5 + index * f.MetaSize);
        return new(path, $"[{index}]", new SaveField
        {
            Definition = f.Definition with { Kind = 0 }, Present = true,
            StartOffset = start, EndOffset = start + f.MetaSize
        });
    }

    private static string Summary(byte[] raw, SaveField[] fields)
    {
        var key = fields.FirstOrDefault(f => f.Present && f.Name == "_name") ??
                  fields.FirstOrDefault(f => f.Present && f.MetaKind == 0 && f.Name.EndsWith("Key", StringComparison.OrdinalIgnoreCase));
        if (key is null || key.MetaKind is not (0 or 1 or 2)) return $"{fields.Length} 个字段";
        var val = Describe(raw, new("", key.Name, key)).value;
        return $"{key.Name} = {(val.Length <= 80 ? val : val[..80] + "…")}";
    }

    private static Row Describe(byte[] raw, Node node)
    {
        var f = node.Field;
        int bytes = node.Bytes, size = f.MetaSize;
        string type = f.ChildType?.Name ?? f.TypeName;
        Row Result(string kind, string value, string hint, bool editable = true, bool open = false, int count = 0) =>
            new(node.Path, node.Name, type, kind, value, editable, open, f.Present, count, f.StartOffset, bytes,
                !f.Present ? (editable ? "未写入，填写后将新增此字段。" + hint : "此字段在本存档中不存在。") : hint);

        if (f.ChildType != null || f.MetaKind is 4 or 5)
            return Result("object", f.Present ? Summary(raw, f.ChildFields) : "", "展开查看字段", false, f.Present, node.Length);
        if (f.MetaKind is 6 or 7)
            return Result("list", $"{node.Length} 条记录", "展开查看记录", false, f.Present, node.Length);
        if (node.Array)
            return Result("array", $"{node.Length} 个元素", "展开后可编辑单个元素", false, true, node.Length);
        if (size <= 0 || (f.Present && bytes < (f.MetaKind switch { 3 => 5, 1 => 4, _ => size })))
            return Result("hex", "", "无法确认字段边界，已禁用写入。", false);

        var span = raw.AsSpan(f.StartOffset, bytes);
        if (f.MetaKind == 3)
            return Result("hex", f.Present ? Convert.ToHexString(span[5..]) : "", $"输入十六进制，每 {size} 字节一个元素，不含长度头。");
        if (f.MetaKind == 1)
        {
            if (size == 1 && f.TypeName.Contains("string", StringComparison.OrdinalIgnoreCase))
                try
                {
                    string text = f.Present ? Utf8.GetString(span[4..]) : "";
                    if (!text.Any(char.IsControl)) return Result("text", text, "UTF-8 文本，按实际字节数自动调整长度。");
                }
                catch (DecoderFallbackException) { /* Preserve undecodable strings byte for byte. */ }
            return Result("hex", f.Present ? Convert.ToHexString(span[4..]) : "", $"十六进制字节，每组 {size} 字节，不含长度头。");
        }
        if (type == "bool" && size == 1 && (!f.Present || span[0] <= 1))
            return Result("bool", !f.Present ? "" : span[0] == 1 ? "true" : "false", "可填 true 或 false。");
        if ((type == "float" && size == 4) || (type == "double" && size == 8))
        {
            if (!f.Present) return Result("float", "", "有限浮点数");
            if (size == 4 && float.IsFinite(BitConverter.ToSingle(span)))
                return Result("float", BitConverter.ToSingle(span).ToString("R", Invariant), "32 位浮点数");
            if (size == 8 && double.IsFinite(BitConverter.ToDouble(span)))
                return Result("float", BitConverter.ToDouble(span).ToString("R", Invariant), "64 位浮点数");
        }
        else if (size == VectorSize(type))
        {
            var values = new string[size / 4];
            if (f.Present)
                for (int i = 0; i < values.Length; i++)
                {
                    var part = span[(i * 4)..];
                    if (type.StartsWith("int", StringComparison.Ordinal)) values[i] = BitConverter.ToInt32(part).ToString(Invariant);
                    else if (float.IsFinite(BitConverter.ToSingle(part))) values[i] = BitConverter.ToSingle(part).ToString("R", Invariant);
                    else return Result("hex", Convert.ToHexString(span), $"原始十六进制，共 {size} 字节。");
                }
            return Result("vector", f.Present ? string.Join(", ", values) : "", $"依次填写 {values.Length} 个数值，用逗号分隔。");
        }
        else if (size is 1 or 2 or 4 or 8 && type is not "SkillKeyAndLevel" and not "bool")
        {
            bool signed = type.StartsWith("int", StringComparison.Ordinal);
            string value = "";
            if (f.Present)
            {
                ulong n = size switch { 1 => span[0], 2 => BitConverter.ToUInt16(span), 4 => BitConverter.ToUInt32(span), _ => BitConverter.ToUInt64(span) };
                int shift = (8 - size) * 8;
                value = signed ? (unchecked((long)(n << shift)) >> shift).ToString(Invariant) : n.ToString(Invariant);
            }
            return Result(signed ? "int" : "uint", value, $"{size * 8} 位{(signed ? "有" : "无")}符号整数，请输入十进制。");
        }
        return Result("hex", f.Present ? Convert.ToHexString(span) : "", $"原始十六进制，共 {size} 字节。");
    }

    private static int VectorSize(string type) => type switch
    {
        "float2" or "int2" => 8, "float3" or "int3" => 12, "float4" or "int4" or "quaternion" => 16,
        "Transform" => 40, _ => 0
    };

    private static float Float32(string text)
    {
        float value = float.Parse(text, NumberStyles.Float, Invariant);
        return float.IsFinite(value) ? value : throw new FormatException();
    }

    private static byte[] Encode(Row row, SaveField field, string value)
    {
        int size = field.MetaSize;
        byte[] data;
        try
        {
            switch (row.kind)
            {
                case "text":
                    if (value.Any(char.IsControl)) throw new FormatException();
                    data = Utf8.GetBytes(value);
                    break;
                case "hex":
                    data = Convert.FromHexString(string.Concat(value.Where(c => !char.IsWhiteSpace(c))));
                    break;
                case "bool":
                    return [value.Trim().ToLowerInvariant() switch { "true" or "1" => (byte)1, "false" or "0" => (byte)0, _ => throw new FormatException() }];
                case "float":
                    if (size == 4) return BitConverter.GetBytes(Float32(value));
                    double d = double.Parse(value, NumberStyles.Float, Invariant);
                    if (!double.IsFinite(d)) throw new FormatException();
                    return BitConverter.GetBytes(d);
                case "vector":
                    string[] components = value.Split([',', '，'], StringSplitOptions.TrimEntries);
                    if (components.Length != size / 4) throw new FormatException();
                    data = new byte[size];
                    for (int i = 0; i < components.Length; i++)
                    {
                        var dest = data.AsSpan(i * 4);
                        if (row.type.StartsWith("int", StringComparison.Ordinal)) BinaryPrimitives.WriteInt32LittleEndian(dest, int.Parse(components[i], Invariant));
                        else BinaryPrimitives.WriteSingleLittleEndian(dest, Float32(components[i]));
                    }
                    return data;
                case "int":
                    long n = long.Parse(value, Invariant);
                    int shift = (8 - size) * 8;
                    if ((n << shift >> shift) != n) throw new OverflowException();
                    return BitConverter.GetBytes(n)[..size];
                case "uint":
                    ulong u = ulong.Parse(value, Invariant);
                    if (size < 8 && u >= 1UL << (size * 8)) throw new OverflowException();
                    return BitConverter.GetBytes(u)[..size];
                default: throw BadPath();
            }
            if (field.MetaKind is 1 or 3)
            {
                if (data.Length % size != 0) throw new FormatException();
                int prefix = field.MetaKind == 3 ? 5 : 4;
                byte[] packed = new byte[prefix + data.Length];
                BinaryPrimitives.WriteInt32LittleEndian(packed.AsSpan(prefix - 4), data.Length / size);
                data.CopyTo(packed, prefix);
                return packed;
            }
            return data.Length == size ? data : throw new FormatException();
        }
        catch (Exception error) when (error is FormatException or OverflowException or EncoderFallbackException)
        {
            throw new InvalidDataException($"数值格式或范围错误。{row.hint}", error);
        }
    }

    public static void Set(SaveDocument doc, string path, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var raw = doc.blob;
        var node = Resolve(raw, doc.Layout, path);
        var row = Describe(raw, node);
        if (!row.editable) throw new InvalidDataException("请展开记录并选择一个可写字段。");
        var f = node.Field;
        var data = Encode(row, f, value);
        if (raw.Length - node.Bytes + (long)data.Length > SaveContainer.MaxExpanded)
            throw new InvalidDataException("修改后的存档超过容量限制。");
        byte[] candidate;
        if (data.Length == node.Bytes)
        {
            if (f.Present && raw.AsSpan(f.StartOffset, node.Bytes).SequenceEqual(data)) return;
            candidate = (byte[])raw.Clone();
            data.CopyTo(candidate, f.StartOffset);
        }
        else
        {
            // Relocation adjusts enclosing payload sizes, nested absolute addresses and the TOC.
            candidate = RecordLists.Relocate(raw, [(f.StartOffset, f.EndOffset, data)], n => new byte[n]);
        }
        if (!f.Present)
        {
            if (node.Mask < 0 || node.Mask + f.FieldIndex / 8 >= f.StartOffset) throw BadPath();
            candidate[node.Mask + f.FieldIndex / 8] |= (byte)(1 << (f.FieldIndex % 8));
        }
        string block = doc.Layout.Blocks[int.Parse(path.AsSpan(1, path.IndexOf('/') - 1), Invariant)].Name;
        doc.Transact(candidate, [block], (layout, _) =>
        {
            var check = Resolve(candidate, layout, path);
            if (!check.Field.Present || check.Field.Name != f.Name || check.Field.TypeName != f.TypeName ||
                !candidate.AsSpan(check.Field.StartOffset, check.Bytes).SequenceEqual(data))
                throw new InvalidDataException("修改后未能读回相同字段，改动已取消。");
        });
    }
}
