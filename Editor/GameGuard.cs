namespace Pywel;

internal static class GameGuard
{
    public static bool Running(string fileName)
    {
        var processes = System.Diagnostics.Process.GetProcessesByName("CrimsonDesert");
        foreach (var process in processes) process.Dispose();
        return processes.Length != 0;
    }
}
