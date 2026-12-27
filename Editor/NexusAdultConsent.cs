using static CDSE.Core.Saves.Lang;

namespace Pywel;

// This preference only suppresses Pywel's own warning. It never grants access on Nexus.
internal sealed class NexusAdultConsent(string local)
{
    internal const string FileName = "nexus-adult-warning.txt";
    static ReadOnlySpan<byte> Remember => "Pywel.NexusAdultWarning.v1=remember"u8;
    static ReadOnlySpan<byte> Prompt => "Pywel.NexusAdultWarning.v1=prompt"u8;
    enum Preference { Missing, Prompt, Remember }
    static readonly object Gate = new();

    static IOException Unavailable() => new(Pick(
        "无法安全读写本机的成人内容提示设置。请检查 PywelEditor 目录、文件内容和写入权限。",
        "Could not safely access the local adult warning preference. Check the PywelEditor folder, file contents and permissions."));
    static bool FileError(Exception e) => e is IOException or UnauthorizedAccessException or ArgumentException
        or NotSupportedException or System.Security.SecurityException;

    string Folder()
    {
        if (string.IsNullOrWhiteSpace(local) || !Path.IsPathFullyQualified(local)) throw Unavailable();
        string path = Path.Combine(Path.GetFullPath(local), "PywelEditor");
        // Refuse redirection through directory junctions, including dangling links.
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            if (dir.LinkTarget != null || File.Exists(dir.FullName) ||
                dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw Unavailable();
        return path;
    }

    Preference Read()
    {
        var file = new FileInfo(Path.Combine(Folder(), FileName));
        if (file.LinkTarget != null || Directory.Exists(file.FullName)) throw Unavailable();
        if (!file.Exists) return Preference.Missing;
        if (file.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw Unavailable();
        using var input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (input.Length != Remember.Length && input.Length != Prompt.Length) throw Unavailable();
        Span<byte> marker = stackalloc byte[(int)input.Length];
        input.ReadExactly(marker);
        if (marker.SequenceEqual(Remember)) return Preference.Remember;
        if (marker.SequenceEqual(Prompt)) return Preference.Prompt;
        throw Unavailable();
    }

    public bool Remembered
    {
        get
        {
            lock (Gate)
            {
                try { return Read() == Preference.Remember; }
                catch (Exception ex) when (FileError(ex)) { return false; }
            }
        }
    }

    public void SetRemembered(bool enabled)
    {
        lock (Gate)
        {
            try
            {
                Preference before = Read();
                if ((before == Preference.Remember) == enabled) return;
                string folder = Folder();
                Directory.CreateDirectory(folder);
                string file = Path.Combine(Folder(), FileName);
                string temp = Path.Combine(folder, ".nexus-warning-" + Guid.NewGuid().ToString("N") + ".tmp");
                bool staged = false;
                try
                {
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        staged = true;
                        output.Write(enabled ? Remember : Prompt);
                        output.Flush(true);
                    }
                    // Do not replace an unknown file, or a preference changed by another process.
                    if (Read() != before) throw Unavailable();
                    File.Move(temp, file, overwrite: before != Preference.Missing);
                    staged = false;
                }
                finally
                {
                    if (staged) File.Delete(temp);
                }
            }
            catch (Exception ex) when (FileError(ex)) { throw Unavailable(); }
        }
    }
}
