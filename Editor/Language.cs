global using Lang = CDSE.Core.Saves.Lang;
using System.Globalization;

namespace Pywel;

internal static class Language
{
    private static readonly string Preference = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PywelEditor", "language.txt");

    public static string Current => Lang.Pick("zh-CN", "en-US");
    public static string Title => Lang.Pick("红色沙漠  ·  存档编辑器", "Crimson Desert  ·  Save Editor") + "     /     PYWEL " + PywelBuild.Version;

    public static void Load()
    {
        Lang.English = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
        try
        {
            if (!File.Exists(Preference)) return;
            var value = File.ReadAllText(Preference).Trim();
            if (value is "en-US" or "zh-CN") Lang.English = value == "en-US";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static void Select(string value)
    {
        if (value is not ("en-US" or "zh-CN")) throw new ArgumentOutOfRangeException(nameof(value));
        Directory.CreateDirectory(Path.GetDirectoryName(Preference)!);
        File.WriteAllText(Preference, value);
        Lang.English = value == "en-US";
    }
}
