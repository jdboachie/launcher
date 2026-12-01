using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.UI.Shell;

namespace Launcher;

/// <summary>
/// File Explorer's places (see <see cref="SystemPlaces"/>) as this PC has them: those its Windows has (Gallery came in
/// Windows 11 23H2), named as the shell names them in the user's language.
/// </summary>
internal static class ShellPlaces
{
    private static readonly ShellThread Reader = new("Places", ThreadPriority.BelowNormal);

    public static Task<List<SystemPlace>> Load() => Reader.Run(() =>
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var place in SystemPlaces.Known)
            if (NameOf(place.Target) is { } name) names[place.Target] = name;
        return SystemPlaces.Named(SystemPlaces.Known.Where(p => names.ContainsKey(p.Target)), names.GetValueOrDefault);
    });

    /// <summary>The place's name, as File Explorer shows it; null if this Windows has no such place.</summary>
    private static string? NameOf(string target)
    {
        IShellItem? item = null;
        try
        {
            PInvoke.SHCreateItemFromParsingName(target, null, out item).ThrowOnFailure();
            item.GetDisplayName(SIGDN.SIGDN_NORMALDISPLAY, out var name);
            return AppIndex.Take(name) is { Length: > 0 } text ? text : null;
        }
        catch (Exception e) when (e is COMException or ArgumentException or FileNotFoundException)
        {
            return null;
        }
        finally
        {
            if (item is not null) Marshal.ReleaseComObject(item);
        }
    }
}
