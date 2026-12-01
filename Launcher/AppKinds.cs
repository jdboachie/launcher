using System.Security;
using Microsoft.Win32;

namespace Launcher;

/// <summary>
/// The kinds of app Windows knows programs as, from the registrations behind Settings' Default apps
/// (<c>Software\Clients</c>, the machine's and yours): which are browsers, mail apps, media players, spreadsheets….
/// See <see cref="AppWords"/>, which turns them into words to find the apps by.
/// </summary>
internal static class AppKinds
{
    public static List<AppKind> Read()
    {
        var kinds = new List<AppKind>();
        foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            try
            {
                using var clients = root.OpenSubKey(@"Software\Clients");
                if (clients is null) continue;
                foreach (var kind in clients.GetSubKeyNames())
                {
                    using var ofKind = clients.OpenSubKey(kind);
                    if (ofKind is null) continue;
                    foreach (var app in ofKind.GetSubKeyNames())
                    {
                        using var key = ofKind.OpenSubKey(app);
                        if (key is not null && ProgramOf(key) is { } program) kinds.Add(new AppKind(kind, program));
                    }
                }
            }
            catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
            {
                // Not readable: no kinds from here.
            }
        }
        return kinds;
    }

    /// <summary>
    /// The program an app registered as a kind runs: its own open command, as a browser has; else, as Office's apps
    /// and VLC register, the command that opens the file types or links it says it opens (its Capabilities).
    /// </summary>
    private static string? ProgramOf(RegistryKey app)
    {
        if (Program(app, @"shell\open\command") is { } own) return own;
        // Capabilities is on the app's key, or a version's under it ("Microsoft OneNote\16.0").
        foreach (var at in (string[])["", .. app.GetSubKeyNames()])
        {
            using var capabilities = app.OpenSubKey(at.Length == 0 ? "Capabilities" : $@"{at}\Capabilities");
            if (capabilities is null) continue;
            foreach (var list in new[] { "FileAssociations", "URLAssociations" })
            {
                using var associations = capabilities.OpenSubKey(list);
                if (associations is null) continue;
                foreach (var name in associations.GetValueNames().Take(5))
                    if (associations.GetValue(name) is string progId && OpenedBy(progId) is { } program) return program;
            }
        }
        return null;
    }

    /// <summary>The program a file type or link (its ProgID: "Excel.Sheet.12") opens in: its open verb, or its first.</summary>
    private static string? OpenedBy(string progId)
    {
        using var shell = Registry.ClassesRoot.OpenSubKey($@"{progId}\shell");
        if (shell is null) return null;
        var verbs = shell.GetSubKeyNames();
        var verb = verbs.FirstOrDefault(v => v.Equals("open", StringComparison.OrdinalIgnoreCase)) ?? verbs.FirstOrDefault();
        return verb is null ? null : Program(shell, $@"{verb}\command");
    }

    private static string? Program(RegistryKey key, string command)
    {
        using var at = key.OpenSubKey(command);
        return at?.GetValue(null) is string line && AppWords.ProgramOf(line) is { } program
            ? Environment.ExpandEnvironmentVariables(program)
            : null;
    }
}
