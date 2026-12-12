namespace HomeControl.Shell;

/// <summary>
/// "HomeControl.exe --quit": asks the running copy to quit the way its own Quit does, so music sync stops and the
/// light is put back. The installer uses it before it replaces or removes the app.
/// </summary>
static class QuitSignal
{
    // Only this Windows session: another user's copy is theirs.
    // The demo has its own: "--demo --quit" ends the demo and leaves the real app alone.
    static string Name => @"Local\HomeControl-Quit-" + Environment.UserName + (HomeControl.Core.AppInfo.Demo ? "-demo" : "");
    static EventWaitHandle? signal;

    /// <summary>Calls <paramref name="quit"/> (on any thread) when another copy asks for it.</summary>
    public static void Listen(Action quit)
    {
        signal = new EventWaitHandle(false, EventResetMode.AutoReset, Name);
        ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => quit(), null, Timeout.Infinite, executeOnlyOnce: true);
    }

    /// <summary>Asks the running copy to quit and waits until it has. Returns 0 when none is running any more.</summary>
    public static int QuitRunningCopy()
    {
        if (!EventWaitHandle.TryOpenExisting(Name, out var running)) return 0;
        using (running) running.Set();
        // The event goes away with the copy that made it. Putting the light back can take a few seconds.
        for (int i = 0; i < 100; i++)
        {
            Thread.Sleep(100);
            if (!EventWaitHandle.TryOpenExisting(Name, out var still)) return 0;
            still.Dispose();
        }
        return 1;
    }
}
