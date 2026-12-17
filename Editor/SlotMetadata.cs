using System.Globalization;
using System.Text;
using CDSE.Core.Saves;

namespace Pywel;

// The game lists a slot using the lobby record. Replacing save.save alone
// changes the file's modification time, not the date shown in Load Game.
internal sealed record SlotMetadata(
    string? GameDate = null, string? DatePath = null, string Title = "",
    uint Character = 0, uint Quest = 0, uint Mission = 0)
{
    const string Format = "yyyy-MM-dd HH:mm:ss";

    // Ctc64 stores local wall-clock components as seconds from 1970-01-01.
    // A timezone conversion here would shift the displayed time a second time.
    static string Display(long seconds) =>
        DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime.ToString(Format, CultureInfo.InvariantCulture);

    internal static long CurrentGameSeconds() =>
        (DateTime.Now.Ticks - DateTime.UnixEpoch.Ticks) / TimeSpan.TicksPerSecond;

    public object Stamp()
    {
        if (DatePath == null) throw new InvalidOperationException(Lang.Pick("当前存档没有可更新的读档时间。", "This save has no editable in-game date."));
        long seconds = CurrentGameSeconds();
        return new { path = DatePath, value = seconds.ToString(CultureInfo.InvariantCulture), gameDate = Display(seconds) };
    }

    public static SlotMetadata Read(SaveDocument? lobby) =>
        lobby == null ? new() : Parse(lobby.blob, lobby.Layout);

    public static SlotMetadata Beside(string path)
    {
        if (!Path.GetFileName(path).Equals("save.save", StringComparison.OrdinalIgnoreCase)) return new();
        string file = Path.Combine(Path.GetDirectoryName(path)!, "lobby.save");
        if (!File.Exists(file)) return new();
        try
        {
            var blob = SaveContainer.Decode(SaveContainer.ReadFile(file)).Blob;
            return Parse(blob, ParcLayout.Parse(blob));
        }
        // A missing, locked or damaged companion must not hide all other slots.
        // Opening the selected slot still performs the full file checks.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or OverflowException or InvalidOperationException)
        {
            return new();
        }
    }

    static SlotMetadata Parse(byte[] blob, ParcLayout layout)
    {
        if (layout.Blocks is not [{ Name: "LobbySaveData" }]) return new();
        var slot = SaveRecords.Read(blob, layout, "LobbySaveData").Fields.FirstOrDefault(f => f.Name == "_slotSaveData");
        if (slot is not { Present: true }) return new();
        var fields = slot.ChildFields;
        SaveField? Find(string name) => fields.FirstOrDefault(f => f.Name == name && f.Present);
        uint Number(string name) => Find(name) is { MetaSize: 4 } f ? (uint)f.Scalar(blob, f.TypeName, 4) : 0;
        string title = "";
        try { title = Find("_customDisplayName")?.Text(blob) ?? ""; }
        catch (DecoderFallbackException) { }
        string? date = null, path = null;
        if (Find("_generatedTime") is { TypeName: "Ctc64", MetaSize: 8, MetaKind: 0 } time &&
            time.Scalar(blob, "Ctc64", 8) is > 0 and <= 253402300799UL and var seconds)
        {
            date = Display((long)seconds);
            path = $"b0/{slot.FieldIndex}/{time.FieldIndex}";
        }
        return new(date, path, title, Number("_characterKey"), Number("_slotDisplayNameMainQuestKey"),
            Number("_slotDisplayNameMissionKey"));
    }
}
