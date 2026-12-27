using System.Diagnostics;
using System.Runtime.InteropServices;
using HomeControl.Core;
using Microsoft.Win32;

namespace HomeControl.Shell;

/// <summary>Start with Windows, and the few Win32 calls WinUI doesn't cover.</summary>
public static partial class WinIntegration
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValue = AppInfo.Name;

    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, AppInfo.ExeName);

    static string StartupCommand => $"\"{ExePath}\" --minimized";

    public static bool StartupEnabled
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(RunValue) is string v && v.Contains(ExePath, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void SetStartup(bool enabled)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) k.SetValue(RunValue, StartupCommand);
        else k.DeleteValue(RunValue, throwOnMissingValue: false);
    }

    public static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(uint processId);

    /// <summary>Keeps a window off the screen while it still draws, unlike hiding it.</summary>
    public static void SetInvisible(IntPtr hWnd, bool invisible)
    {
        int value = invisible ? 1 : 0;
        _ = DwmSetWindowAttribute(hWnd, 13, ref value, sizeof(int)); // DWMWA_CLOAK
    }

    /// <summary>Windows doesn't animate this window opening and closing.</summary>
    public static void TurnOffTransitions(IntPtr hWnd)
    {
        int value = 1;
        _ = DwmSetWindowAttribute(hWnd, 3, ref value, sizeof(int)); // DWMWA_TRANSITIONS_FORCEDISABLED
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);

    [LibraryImport("user32.dll")]
    public static partial uint GetDpiForWindow(IntPtr hWnd);

    /// <summary>The size Windows shows notification-area icons at. An icon loaded at this size stays sharp.</summary>
    public static int SmallIconSize => GetSystemMetricsForDpi(49, GetDpiForSystem()); // SM_CXSMICON

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetricsForDpi(int index, uint dpi);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForSystem();
}
