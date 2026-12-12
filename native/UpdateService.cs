using System.ComponentModel;
using System.Diagnostics;
using HomeControl.Core;
using Microsoft.UI.Dispatching;

namespace HomeControl;

public enum UpdateStage { Idle, Checking, Current, Available, Downloading, Installing, Failed }

/// <summary>
/// Updates as the screens see them: looks for a newer release once a day, and when the user says so downloads it,
/// runs its installer and lets that restart the app. Use it from the UI thread only.
/// </summary>
public sealed class UpdateService
{
    static readonly TimeSpan FirstCheck = TimeSpan.FromSeconds(15), Every = TimeSpan.FromHours(24);

    readonly IUpdateSource source;
    readonly AppConfig config;
    readonly DispatcherQueueTimer timer;
    CancellationTokenSource? work;

    public UpdateStage Stage { get; private set; }
    /// <summary>The newer release, once one was found.</summary>
    public Release? Release { get; private set; }
    /// <summary>0-1 while downloading.</summary>
    public double Progress { get; private set; }
    public string Problem { get; private set; } = "";
    public DateTime? Checked { get; private set; }

    /// <summary>The version the app was updated from since it last ran, or "".</summary>
    public string UpdatedFrom { get; private set; } = "";

    public bool Busy => Stage is UpdateStage.Checking or UpdateStage.Downloading or UpdateStage.Installing;

    /// <summary>The user closed the notice about this release.</summary>
    public bool Dismissed => Release != null && config.Updates.Dismissed == Release.Version.ToString();

    /// <summary>A portable copy has no installer to update it, so it only points to the download.</summary>
    public bool CanInstall { get; } = AppInfo.Demo || File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    /// <summary>Something changed (UI thread).</summary>
    public event Action? Changed;

    public UpdateService(AppConfig config, IUpdateSource source, DispatcherQueue ui)
    {
        this.config = config;
        this.source = source;
        timer = ui.CreateTimer();
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            timer.Interval = Every;
            timer.Start();
            if (config.Updates.Auto && !Busy && Stage != UpdateStage.Available) _ = CheckAsync(quiet: true);
        };
    }

    /// <summary>At start-up: clears away the last update's download, and starts looking for new releases.</summary>
    public void Start()
    {
        if (AppInfo.Demo) return; // only when asked, so the demo always looks the same
        _ = Task.Run(source.CleanUpAsync);
        if (config.LoadedFromFile && config.Updates.LastVersion != AppInfo.Version)
        {
            if (Version.TryParse(config.Updates.LastVersion, out var last) && last < Version.Parse(AppInfo.Version)) UpdatedFrom = config.Updates.LastVersion;
            config.Updates.LastVersion = AppInfo.Version;
            Save();
        }
        timer.Interval = FirstCheck;
        timer.Start();
    }

    void Save()
    {
        try { config.Save(); }
        catch (Exception e) { App.Log("Saving settings failed: " + e.Message); }
    }

    void Set(UpdateStage stage, string problem = "")
    {
        Stage = stage;
        Problem = problem;
        Changed?.Invoke();
    }

    /// <param name="quiet">A check the user didn't ask for: a failure isn't shown, only tried again tomorrow.</param>
    public async Task CheckAsync(bool quiet = false)
    {
        if (Busy) return;
        var before = Stage;
        Set(UpdateStage.Checking);
        try
        {
            var latest = await Task.Run(() => source.LatestAsync(CancellationToken.None));
            Checked = DateTime.Now;
            Release = latest != null && latest.Version > Version.Parse(AppInfo.Version) ? latest : null;
            Set(Release != null ? UpdateStage.Available : UpdateStage.Current);
        }
        catch (Exception e)
        {
            if (quiet)
            {
                App.Log("Checking for updates failed: " + e.Message);
                Set(before);
            }
            else Set(UpdateStage.Failed, LedException.Friendly(e));
        }
    }

    /// <summary>Downloads the new release, checks it and starts its installer, which closes this copy and opens the new one.</summary>
    /// <param name="toTray">Start the new version next to the clock, without its window.</param>
    public async Task UpdateAsync(bool toTray = false)
    {
        if (Busy || Release is not { } release) return;
        if (!CanInstall)
        {
            OpenPage();
            return;
        }
        work = new CancellationTokenSource();
        Progress = 0;
        Set(UpdateStage.Downloading);
        try
        {
            int shown = -1;
            var progress = new Progress<double>(p =>
            {
                Progress = p;
                if ((int)(p * 100) == shown || Stage != UpdateStage.Downloading) return;
                shown = (int)(p * 100);
                Changed?.Invoke();
            });
            var ct = work.Token;
            string setup = await Task.Run(() => source.DownloadAsync(release, progress, ct));
            Set(UpdateStage.Installing);
            if (AppInfo.Demo)
            {
                await Task.Delay(1200);
                Set(UpdateStage.Failed, "This is the demo, so nothing was downloaded or installed.");
                return;
            }
            await RunAsync(setup, toTray);
        }
        catch (OperationCanceledException)
        {
            Set(UpdateStage.Available);
        }
        catch (Exception e)
        {
            App.Log("Updating failed: " + e.Message);
            Set(UpdateStage.Failed, LedException.Friendly(e));
        }
    }

    public void Cancel() => work?.Cancel();

    async Task RunAsync(string setup, bool toTray)
    {
        // Install over this copy, for the same people as before: for everyone needs an administrator.
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        bool everyone = AppContext.BaseDirectory.StartsWith(programs + "\\", StringComparison.OrdinalIgnoreCase);
        var start = new ProcessStartInfo(setup)
        {
            UseShellExecute = true,
            Arguments = $"/SILENT /SUPPRESSMSGBOXES /NORESTART {(everyone ? "/ALLUSERS" : "/CURRENTUSER")} /relaunch={(toTray ? "tray" : "window")}",
        };
        Process? running;
        try
        {
            running = Process.Start(start);
        }
        catch (Win32Exception e)
        {
            await source.CleanUpAsync();
            throw new LedException(e.NativeErrorCode == 1223 // the user said no to Windows' question
                ? "The update needs an administrator's permission, because Home Control is installed for everyone on this PC."
                : "Windows couldn't start the installer: " + e.Message);
        }
        if (running == null) return;
        // It asks this copy to quit, so this only goes on when it stopped before that.
        await running.WaitForExitAsync();
        await source.CleanUpAsync();
        throw new LedException($"The installer stopped before it was done (code {running.ExitCode}). Nothing was changed.");
    }

    /// <summary>Hides the notice about this release. Settings still offers it.</summary>
    public void Dismiss()
    {
        if (Release == null || Dismissed) return;
        config.Updates.Dismissed = Release.Version.ToString();
        Save();
        Changed?.Invoke();
    }

    public void DismissUpdated()
    {
        UpdatedFrom = "";
        Changed?.Invoke();
    }

    /// <summary>The release's page on GitHub, with its notes: the newer release, or this version's when there's none.</summary>
    public void OpenPage()
    {
        string page = Release?.Page ?? $"https://github.com/{GitHubReleases.Repo}/releases/tag/v{AppInfo.Version}";
        Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
    }
}
