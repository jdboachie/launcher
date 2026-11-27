using Microsoft.Win32;

namespace Launcher;

/// <summary>The launcher's line in the user's startup apps (the registry's Run key), pointing at wherever it runs from.</summary>
internal static class StartWithWindows
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Launcher";

    public static void Apply(bool enabled)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled && Environment.ProcessPath is { } exe)
            {
                var command = Startup.Command(exe);
                if (run.GetValue(ValueName) as string != command) run.SetValue(ValueName, command);
            }
            else if (!enabled)
            {
                run.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception e)
        {
            App.Log(e);
        }
    }
}
