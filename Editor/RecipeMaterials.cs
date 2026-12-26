using System.Globalization;
using System.Text.Json;
using CDSE.Core.Saves;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class Session
{
    void FillRecipeMaterials(SaveDocument d, JsonElement a)
    {
        static uint Positive(JsonElement value) =>
            value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out uint n) && n > 0 ? n : throw InvalidProgress();
        uint Argument(string name) => a.TryGetProperty(name, out var value) ? Positive(value) : throw InvalidProgress();
        uint key = Argument("key"), recipe = Argument("recipeId"), copies = Argument("copies");
        if (copies > 100 || !a.TryGetProperty("choices", out var choices) ||
            choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0) throw InvalidProgress();
        DlcContent.Refuse(DlcContent.Shared.Knowledge.Contains(key));

        // Replay resolves the manual in the active catalog too. Never accept
        // quantities, item lists or a destination bag supplied by the client.
        using var catalog = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(home, "catalog", "craft-manuals.json")));
        if (!catalog.RootElement.TryGetProperty(key.ToString(CultureInfo.InvariantCulture), out var manual) ||
            !manual.TryGetProperty("options", out var options) || options.ValueKind != JsonValueKind.Array)
            throw InvalidProgress();
        var matches = options.EnumerateArray().Where(o => Positive(o.GetProperty("recipeId")) == recipe).Take(2).ToArray();
        if (matches is not [var option] || !option.TryGetProperty("inputs", out var inputs) ||
            inputs.ValueKind != JsonValueKind.Array || inputs.GetArrayLength() != choices.GetArrayLength()) throw InvalidProgress();

        var access = ItemsForMode();
        var required = new Dictionary<uint, ulong>();
        int index = 0;
        foreach (var input in inputs.EnumerateArray())
        {
            uint item = Positive(choices[index++]);
            if (!access.ContainsKey(item) || !input.TryGetProperty("choices", out var allowed) ||
                allowed.ValueKind != JsonValueKind.Array || !allowed.EnumerateArray().Any(v => Positive(v) == item))
                throw InvalidProgress();
            DlcContent.Refuse(DlcContent.Shared.Items.Contains(item));
            ulong previous = required.GetValueOrDefault(item);
            if (!input.TryGetProperty("quantity", out var amount) || amount.ValueKind != JsonValueKind.Number ||
                !amount.TryGetUInt64(out ulong quantity) || quantity == 0 || quantity > (SaveDocument.MaxQuantity - previous) / copies)
                throw new InvalidDataException(Pick("配方材料数量无效或超出上限。", "Invalid or excessive recipe quantity."));
            required[item] = previous + quantity * copies;
        }
        d.FillRecipeMaterials(required, item => access[item] == "normal" && !storyItemKeys.Contains(item));
    }
}
