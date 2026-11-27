using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Launcher;

public static class Program
{
    internal static bool StartedInBackground { get; private set; }

    [STAThread]
    private static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        StartedInBackground = Startup.IsBackground(args);

        var main = AppInstance.FindOrRegisterForKey("Launcher.SingleInstance");
        if (!main.IsCurrent)
        {
            if (StartedInBackground) return 0;
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            AllowSetForegroundWindow(main.ProcessId);
            Task.Run(() => main.RedirectActivationToAsync(activation).AsTask()).Wait();
            return 0;
        }
        main.Activated += (_, _) => App.OnRedirected();

        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
        return 0;
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
