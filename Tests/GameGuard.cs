namespace Pywel;

// Linked only by the test project. Never allow it to commit to a game profile.
internal static class GameGuard
{
    public static string TestDirectory { get; set; } = "";

    public static bool Running(string fileName)
    {
        if (TestDirectory.Length == 0 || !Path.GetFullPath(fileName).StartsWith(
            TestDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Tests cannot write outside their temporary directory.");
        return false;
    }
}
