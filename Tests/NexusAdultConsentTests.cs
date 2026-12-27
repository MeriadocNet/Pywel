using Pywel;

internal static class NexusAdultConsentTests
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException("Nexus warning preference · " + label);
    }

    static void Reject(Action operation, string label)
    {
        try { operation(); }
        catch (IOException) { return; }
        throw new InvalidOperationException("Unexpected preference write · " + label);
    }

    public static void Run(string temp)
    {
        string root = Directory.CreateDirectory(Path.Combine(temp, "nexus-warning-" + Guid.NewGuid().ToString("N"))).FullName;
        string Local(string name) => Path.Combine(root, name);
        string Settings(string name) => Path.Combine(Local(name), "PywelEditor");
        string Marker(string name) => Path.Combine(Settings(name), NexusAdultConsent.FileName);

        var consent = new NexusAdultConsent(Local("active"));
        Check(!consent.Remembered, "fresh installation warns");
        consent.SetRemembered(false);
        Check(!Directory.Exists(Local("active")), "reading or declining needs no settings file");
        consent.SetRemembered(true);
        byte[] valid = File.ReadAllBytes(Marker("active"));
        var reopened = new NexusAdultConsent(Local("active"));
        Check(consent.Remembered && reopened.Remembered && valid.Length > 0, "choice survives reopening");
        Check(!new NexusAdultConsent(Local("other")).Remembered, "local roots are independent");
        consent.SetRemembered(true);
        Check(Directory.GetFiles(Settings("active")).Length == 1, "idempotent save");
        reopened.SetRemembered(false);
        Check(!consent.Remembered && !new NexusAdultConsent(Local("active")).Remembered, "reset persists without stale state");

        // Windows permits reading but forbids replacing this open file. The failed write
        // must not switch off future warnings or leave a partly written marker.
        byte[] prior = File.ReadAllBytes(Marker("active"));
        using (File.Open(Marker("active"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Reject(() => consent.SetRemembered(true), "replacement denied");
        Check(!consent.Remembered && File.ReadAllBytes(Marker("active")).AsSpan().SequenceEqual(prior) &&
            Directory.GetFiles(Settings("active")).Length == 1, "failed publication preserves previous state");
        consent.SetRemembered(true);
        using (File.Open(Marker("active"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Check(!consent.Remembered, "unreadable file cannot grant consent");
            Reject(() => consent.SetRemembered(true), "blocked marker");
        }
        Check(consent.Remembered, "valid state readable again after unlock");

        int n = 0;
        byte[] altered = valid.ToArray();
        altered[0] ^= 1;
        foreach (byte[] unknown in new byte[][] { [], "true"u8.ToArray(), altered, valid[..^1], [..valid, 10], new byte[2048] })
        {
            string label = "unknown" + n++;
            Directory.CreateDirectory(Settings(label));
            File.WriteAllBytes(Marker(label), unknown);
            var test = new NexusAdultConsent(Local(label));
            Check(!test.Remembered, "missing or unrecognized marker");
            Reject(() => test.SetRemembered(true), "unrecognized existing file");
            Check(File.ReadAllBytes(Marker(label)).AsSpan().SequenceEqual(unknown), "foreign content left intact");
        }

        Directory.CreateDirectory(Local("conflict"));
        File.WriteAllText(Settings("conflict"), "reserved");
        var conflict = new NexusAdultConsent(Local("conflict"));
        Check(!conflict.Remembered, "blocked folder");
        Reject(() => conflict.SetRemembered(true), "folder occupied by a file");
        Check(File.ReadAllText(Settings("conflict")) == "reserved", "unrelated file retained");
        Directory.CreateDirectory(Marker("directory"));
        var occupied = new NexusAdultConsent(Local("directory"));
        Check(!occupied.Remembered, "directory instead of marker");
        Reject(() => occupied.SetRemembered(true), "marker occupied by a directory");

        // Some Windows setups require developer mode to create links. Test only when available.
        Directory.CreateDirectory(Settings("linked"));
        try { File.CreateSymbolicLink(Marker("linked"), Marker("active")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) { return; }
        var linked = new NexusAdultConsent(Local("linked"));
        Check(!linked.Remembered, "linked preference rejected");
        Reject(() => linked.SetRemembered(false), "linked preference");
        Check(consent.Remembered, "link target remains unchanged");
    }
}
