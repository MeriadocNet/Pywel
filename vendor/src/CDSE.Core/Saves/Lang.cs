namespace CDSE.Core.Saves;

// The desktop process has one editor window. This setting only affects user-facing text.
internal static class Lang
{
    internal static bool English { get; set; }
    internal static string Pick(string zh, string en) => English ? en : zh;
}
