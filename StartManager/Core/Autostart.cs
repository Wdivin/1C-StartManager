using Microsoft.Win32;

namespace StartManager.Core;

public enum AutostartMode { Off, Window, Tray }

/// <summary>
/// "Запуск вместе с Windows": a value in HKCU\...\Run (current user only, no admin rights needed).
/// Window — the program opens as usual; Tray — started with --tray, it stays in the tray.
/// </summary>
public static class Autostart
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "1C StartManager";

    public static string Command(string exe, AutostartMode mode) => $"\"{exe}\"" + (mode == AutostartMode.Tray ? " --tray" : "");

    static string ThisExe => Environment.ProcessPath ?? Application.ExecutablePath;

    /// <summary>The command registered now, or null.</summary>
    public static string? Current(string key = RunKey)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue(ValueName) as string;
    }

    /// <summary>Mode registered for this very exe (an entry for a copy elsewhere counts as Off).</summary>
    public static AutostartMode GetMode(string key = RunKey, string? exe = null)
    {
        if (Current(key) is not { } cmd || !cmd.Contains(exe ?? ThisExe, StringComparison.OrdinalIgnoreCase)) return AutostartMode.Off;
        return cmd.Contains("--tray", StringComparison.OrdinalIgnoreCase) ? AutostartMode.Tray : AutostartMode.Window;
    }

    public static void Set(AutostartMode mode, string key = RunKey, string? exe = null)
    {
        using var k = Registry.CurrentUser.CreateSubKey(key, writable: true);
        if (mode != AutostartMode.Off) k.SetValue(ValueName, Command(exe ?? ThisExe, mode), RegistryValueKind.String);
        else if (k.GetValue(ValueName) != null) k.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
