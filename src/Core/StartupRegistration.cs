using Microsoft.Win32;

namespace SnapMark.src.Core;

/// <summary>
/// "Start with Windows" via the per-user Run key (no admin rights needed).
/// The registry is the source of truth, so the setting stays correct even if the user
/// turns startup off in Task Manager or Windows Settings.
/// </summary>
public static class StartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SnapMark";
    private const string LegacyValueName = "LigthShotApp"; // name before the rename

    /// <summary>
    /// Replaces a pre-rename "LigthShotApp" entry (which points at the old exe) with a "SnapMark" entry
    /// for the current exe, so users who had "Start with Windows" on keep it.
    /// </summary>
    public static void MigrateLegacyEntry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key?.GetValue(LegacyValueName) is null) return;

            key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
                key.SetValue(ValueName, $"\"{exe}\"");
        }
        catch (Exception ex)
        {
            AppLog.Warn("Could not migrate the LigthShotApp startup entry.", ex);
        }
    }

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(ValueName) is string;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Could not read startup registration.", ex);
            return false;
        }
    }

    /// <summary>Adds or removes the Run entry. Returns false if the registry could not be updated.</summary>
    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (enabled)
            {
                var exe = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exe)) return false;
                key.SetValue(ValueName, $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("Could not update startup registration.", ex);
            return false;
        }
    }
}
