using System.Reflection;

namespace Pywel;

// The window title and all HTTP clients use the same version as the executable.
internal static class PywelBuild
{
    // AssemblyVersion is numeric and therefore loses the pre-release suffix.
    static readonly Assembly App = typeof(PywelBuild).Assembly;
    internal static readonly string Version =
        App.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? App.GetName().Version!.ToString(3);
    internal static readonly string UserAgent = "Pywel/" + Version;
    internal static readonly bool UnfinishedMods = Version.StartsWith("1.6.0-pre-release-", StringComparison.Ordinal);
}
