using HomeControl.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace HomeControl;

public static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        HomeControl.Core.AppInfo.Demo = args.Contains("--demo");
        if (args.Contains("--quit")) return QuitSignal.QuitRunningCopy();

        WinRT.ComWrappersSupport.InitializeComWrappers();

        if (Array.IndexOf(args, "--devices") is >= 0 and var at && at + 1 < args.Length) HomeControl.Core.AppInfo.DemoDevices = args[at + 1];
        if (!HomeControl.Core.AppInfo.Demo) HomeControl.Core.AppInfo.MoveOldSettings();

        // One copy per user: a second launch just brings the running window forward.
        // (Screenshot mode renders off-screen and exits, and the demo touches nothing real,
        // so both may run beside the real app.)
        if (!args.Contains("--screenshots") && !HomeControl.Core.AppInfo.Demo)
        {
            var instance = AppInstance.FindOrRegisterForKey("HomeControl-" + Environment.UserName);
            if (!instance.IsCurrent)
            {
                WinIntegration.AllowSetForegroundWindow((uint)instance.ProcessId);
                var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
                Task.Run(() => instance.RedirectActivationToAsync(activation).AsTask()).Wait(5000);
                return 0;
            }
            instance.Activated += (_, _) => App.Instance?.OnRedirectedActivation();
        }
        QuitSignal.Listen(() => App.Instance?.UI?.TryEnqueue(() => App.Instance.Quit()));

        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App(args);
        });
        return 0;
    }
}
