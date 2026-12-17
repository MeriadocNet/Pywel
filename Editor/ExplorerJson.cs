using System.Text.Encodings.Web;
using System.Text.Json;
using CDSE.Core.Saves;

namespace Pywel;

internal static partial class Explorer
{
    private const int MaxJson = 8 * 1024 * 1024;
    private static InvalidDataException TooLarge() => new(Lang.Pick("所选数据超过 8 MiB，请进入较小的列表或对象后再编辑。", "The selection exceeds 8 MiB. Open a smaller list or object."));
    private static InvalidDataException LockedIndex() => new(Lang.Pick("索引列表的编号、顺序和条数必须保持不变。", "Keep the same IDs, order and number of entries in the indexed list."));
    private static readonly JsonDocumentOptions JsonOptions = new() { MaxDepth = 160, AllowDuplicateProperties = false };

    // A PARC row stores an ID just before its absolute payload address. Ordinary
    // objects always have the sentinel value. Neither is a user-editable key.
    private static string? Identity(byte[] raw, SaveField field)
    {
        if (field.ChildPayloadOffset == 0) return null;
        ulong id = BitConverter.ToUInt64(raw, field.ChildPayloadOffset - 12);
        return id == ulong.MaxValue ? null : id.ToString(Invariant);
    }

    private static bool HasIndex(SaveField f) => f.Present &&
        (f.MetaKind == 7 || f.ListElements.Any(HasIndex) || f.ChildFields.Any(HasIndex));

    private static Row ScalarRow(byte[] raw, SaveField f)
    {
        var row = Describe(raw, new Node("", f.Name, f, WholeArray: true));
        if (!row.editable) throw new InvalidDataException(Lang.Pick($"无法无损读写字段 {f.Name}。", $"Cannot round-trip field {f.Name} without data loss."));
        return row;
    }

    // Every integer is quoted. In particular 64-bit item IDs never pass through a JS number.
    private static byte[] ExportTree(byte[] raw, SaveField root)
    {
        if (!root.Present || root.ChildType == null && root.MetaKind is not (6 or 7))
            throw new InvalidDataException(Lang.Pick("请选择已存储的区块、对象或对象列表。", "Select a stored block, object or object list."));
        if (root.EndOffset - root.StartOffset > MaxJson) throw TooLarge();
        using var output = new MemoryStream();
        using var writer = new Utf8JsonWriter(output, new JsonWriterOptions
        {
            Indented = true, MaxDepth = JsonOptions.MaxDepth,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        void Write(SaveField f)
        {
            if (writer.BytesCommitted + writer.BytesPending > MaxJson) throw TooLarge();
            if (f.ChildType is { } type)
            {
                writer.WriteStartObject();
                writer.WriteString("$type", type.Name);
                if (Identity(raw, f) is { } id) writer.WriteString("$id", id);
                foreach (var child in f.ChildFields)
                    if (child.Present)
                    {
                        writer.WritePropertyName(child.Name);
                        Write(child);
                    }
                writer.WriteEndObject();
            }
            else if (f.MetaKind is 6 or 7)
            {
                writer.WriteStartArray();
                foreach (var element in f.ListElements) Write(element);
                writer.WriteEndArray();
            }
            else
            {
                var scalar = ScalarRow(raw, f);
                if (scalar.kind == "hex")
                {
                    writer.WriteStartObject();
                    writer.WriteString("$hex", scalar.value);
                    writer.WriteEndObject();
                }
                else writer.WriteStringValue(scalar.value);
            }
        }
        Write(root);
        writer.Flush();
        if (output.Length > MaxJson) throw TooLarge();
        return output.ToArray();
    }

    private static byte[] PackTree(byte[] raw, SaveField root, JsonElement json)
    {
        using var output = new MemoryStream();
        using var binary = new BinaryWriter(output, Utf8, leaveOpen: true);
        static string Text(JsonElement value) => value.ValueKind == JsonValueKind.String
            ? value.GetString()! : throw new InvalidDataException(Lang.Pick("字段值必须使用双引号，包括数字、布尔值及向量。", "Enclose field values in double quotes, including numbers, booleans and vectors."));
        static string TypeOf(JsonElement value) =>
            value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$type", out var type)
                ? Text(type) : throw new InvalidDataException(Lang.Pick("对象缺少 $type。", "The object is missing $type."));

        // Removing a list row moves later rows to earlier indices. An earlier
        // row may lack a nested object that a surviving row still contains.
        // Match such objects by the declaring type, field and runtime type.
        Dictionary<(string Owner, string Field, string Type), SaveField>? templates = null;
        void Collect(SaveField parent)
        {
            foreach (var field in parent.ChildFields)
            {
                if (!field.Present) continue;
                if (field.MetaKind == 6)
                {
                    foreach (var row in field.ListElements)
                        templates!.TryAdd((parent.ChildTypeName, field.Name, row.ChildTypeName), row);
                }
                else if (field.ChildType != null)
                    templates!.TryAdd((parent.ChildTypeName, field.Name, field.ChildTypeName), field);
                if (field.ChildType != null || field.ListElements.Length > 0) Collect(field);
            }
            foreach (var row in parent.ListElements) Collect(row);
        }
        SaveField Template(string owner, SaveField field, string type)
        {
            if (templates == null)
            {
                templates = new();
                Collect(root);
                foreach (var row in root.ListElements)
                    templates.TryAdd(("", root.Name, row.ChildTypeName), row);
            }
            if (!templates.TryGetValue((owner, field.Name, type), out var found))
                throw new InvalidDataException(Lang.Pick($"{field.Name} 中没有类型为 {type} 的参考记录，请从本列表复制。", $"No template of type {type} in {field.Name}. Copy a record from this list."));
            if (HasIndex(found)) throw LockedIndex();
            return found;
        }

        void WriteObject(SaveField f, JsonElement value)
        {
            var type = f.ChildType ?? throw new InvalidDataException(Lang.Pick($"没有可参考的 {f.Name} 对象，请复制已有记录。", $"No template for {f.Name}. Copy an existing record."));
            if (TypeOf(value) != type.Name) throw new InvalidDataException(Lang.Pick($"对象类型必须为 {type.Name}。", $"The object type must be {type.Name}."));
            string? id = Identity(raw, f);
            if ((value.TryGetProperty("$id", out var typedId) ? Text(typedId) : null) != id) throw LockedIndex();
            foreach (var p in value.EnumerateObject())
                if (p.Name is not ("$type" or "$id") && !type.Fields.Any(c => c.Name == p.Name))
                    throw new InvalidDataException(Lang.Pick($"{type.Name} 中不存在字段 {p.Name}。", $"{type.Name} has no field named {p.Name}."));

            long payload = 0;
            if (f.ChildPayloadOffset == 0)
            {
                // Blocks do not carry the object type, identity, pointer or trailing size.
                var mask = new byte[type.MaskSize];
                foreach (var c in type.Fields)
                    if (value.TryGetProperty(c.Name, out _)) mask[c.Index / 8] |= (byte)(1 << (c.Index % 8));
                binary.Write(checked((ushort)mask.Length));
                output.Write(mask);
                binary.Write(0u);
            }
            else
            {
                if (f.MetaKind == 5) output.WriteByte(1);
                ushort index = BitConverter.ToUInt16(raw, f.ChildPayloadOffset - 15);
                payload = RecordLists.WriteObjectHeader(output, root.StartOffset, type, index, value,
                    static (v, name) => v.TryGetProperty(name, out _));
                if (id != null) raw.AsSpan(f.ChildPayloadOffset - 12, 8).CopyTo(output.GetBuffer().AsSpan((int)payload - 12));
            }
            foreach (var child in f.ChildFields)
            {
                if (!value.TryGetProperty(child.Name, out var next))
                {
                    if (HasIndex(child)) throw LockedIndex();
                    if (child.MetaKind is 3 or 6 or 7) output.WriteByte(1);
                }
                else if (!child.Present && child.MetaKind is 4 or 5)
                    Write(Template(type.Name, child, TypeOf(next)), next);
                else Write(child, next, type.Name);
            }
            if (payload != 0) binary.Write(checked((uint)(output.Position - payload)));
        }

        void WriteList(SaveField f, JsonElement value, string owner)
        {
            if (value.ValueKind != JsonValueKind.Array) throw new InvalidDataException(Lang.Pick($"{f.Name} 必须是对象数组。", $"{f.Name} must be an array of objects."));
            int count = value.GetArrayLength();
            var original = f.ListElements;
            if (f.MetaKind == 7)
            {
                if (!f.Present || count != original.Length) throw LockedIndex();
                // The original header also carries the next ID and reserved bytes.
                output.Write(raw.AsSpan(f.StartOffset, ParcReader.ListHeaderSize));
            }
            else
            {
                if (count != original.Length && HasIndex(f)) throw LockedIndex();
                RecordLists.WriteListHeader(output, count);
            }
            int i = 0;
            foreach (var child in value.EnumerateArray())
            {
                string type = TypeOf(child);
                var template = i < original.Length ? original[i] : null;
                if (template?.ChildTypeName != type)
                {
                    if (f.MetaKind == 7 || template != null && HasIndex(template)) throw LockedIndex();
                    template = Template(owner, f, type);
                }
                Write(template, child);
                i++;
            }
        }

        void Write(SaveField f, JsonElement value, string owner = "")
        {
            if (output.Length > MaxJson) throw TooLarge();
            if (f.ChildType != null || f.MetaKind is 4 or 5) WriteObject(f, value);
            else if (f.MetaKind is 6 or 7) WriteList(f, value, owner);
            else
            {
                var scalar = ScalarRow(raw, f);
                if (scalar.kind == "hex")
                {
                    if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("$hex", out var hex) ||
                        value.EnumerateObject().Count() != 1)
                        throw new InvalidDataException(Lang.Pick($"{f.Name} 需要带有 $hex 属性的十六进制数据。", $"{f.Name} requires hexadecimal data with a $hex property."));
                    value = hex;
                }
                output.Write(Encode(scalar, f, Text(value)));
            }
        }
        Write(root, json);
        if (output.Length > MaxJson) throw TooLarge();
        return output.ToArray();
    }

    private static byte[] RoundTrip(byte[] raw, SaveField root)
    {
        var text = ExportTree(raw, root);
        using var original = JsonDocument.Parse(text, JsonOptions);
        if (!raw.AsSpan(root.StartOffset, root.EndOffset - root.StartOffset).SequenceEqual(PackTree(raw, root, original.RootElement)))
            throw new InvalidDataException(Lang.Pick("当前结构无法逐字节无损重建，已禁止整体写入。", "Bulk editing is disabled because this structure cannot be rebuilt byte for byte."));
        return text;
    }

    public static string JsonText(SaveDocument doc, string path) =>
        Utf8.GetString(RoundTrip(doc.blob, Resolve(doc.blob, doc.Layout, path).Field));

    public static void SetJson(SaveDocument doc, string path, string value)
    {
        if (value.Length > MaxJson || Utf8.GetByteCount(value) > MaxJson) throw TooLarge();
        var raw = doc.blob;
        var node = Resolve(raw, doc.Layout, path);
        var f = node.Field;
        RoundTrip(raw, f);
        byte[] data;
        try
        {
            using var input = JsonDocument.Parse(value, JsonOptions);
            data = PackTree(raw, f, input.RootElement);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException(Lang.Pick($"JSON 在第 {(error.LineNumber ?? 0) + 1} 行附近有误，请检查括号、逗号及重复字段。", $"Invalid JSON near line {(error.LineNumber ?? 0) + 1}. Check brackets, commas and duplicate fields."), error);
        }
        if (raw.AsSpan(f.StartOffset, node.Bytes).SequenceEqual(data)) return;
        if (raw.Length - node.Bytes + (long)data.Length > SaveContainer.MaxExpanded) throw TooLarge();
        var candidate = RecordLists.Relocate(raw, [(f.StartOffset, f.EndOffset, data)], n => new byte[n]);
        var block = doc.Layout.Blocks.Single(b => f.StartOffset >= b.Offset && f.StartOffset < b.Offset + b.Size);
        doc.Transact(candidate, [block.Name], (layout, _) =>
        {
            var check = Resolve(candidate, layout, path);
            if (!candidate.AsSpan(check.Field.StartOffset, check.Bytes).SequenceEqual(data))
                throw new InvalidDataException(Lang.Pick("结构编辑未通过回读校验，改动已取消。", "The edited structure failed verification. The edit was canceled."));
            RoundTrip(candidate, check.Field);
        });
    }
}
