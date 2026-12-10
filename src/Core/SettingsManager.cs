using System.IO;
using System.Text.Json;

namespace SnapMark.src.Core;

public static class SettingsManager
{
    private const string SettingsFileName = "settings.json";

    public static AppSettings Load()
    {
        var defaults = new AppSettings();
        var path = GetSettingsPath(defaults);
        MigrateLegacySettings(defaults, path);
        if (!File.Exists(path))
        {
            TrySave(defaults);
            return defaults;
        }

        try
        {
            var json = File.ReadAllText(path);
            var settings = JsonSerializer.Deserialize<AppSettings>(json) ?? defaults;
            if (string.IsNullOrWhiteSpace(settings.DefaultSaveDirectory))
                settings.DefaultSaveDirectory = defaults.DefaultSaveDirectory;
            return settings;
        }
        catch (JsonException ex)
        {
            // Keep the broken file for inspection instead of silently overwriting it later.
            var backup = $"{path}.corrupt-{DateTime.Now:yyyyMMddHHmmss}";
            AppLog.Error($"Settings file is invalid; using defaults. Backup: {backup}", ex);
            try { File.Move(path, backup); } catch (IOException) { }
            TrySave(defaults);
            return defaults;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error("Could not read settings file; using defaults.", ex);
            return defaults;
        }
    }

    /// <summary>Writes the settings file. Throws on I/O errors so callers can tell the user.</summary>
    public static void Save(AppSettings settings)
    {
        var path = GetSettingsPath(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });

        // Write to a temp file first so a crash mid-write can't leave a half-written settings file.
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    private static void TrySave(AppSettings settings)
    {
        try
        {
            Save(settings);
        }
        catch (Exception ex)
        {
            AppLog.Error("Could not write settings file.", ex);
        }
    }

    /// <summary>
    /// One-time copy of settings from the pre-rename folder (%LOCALAPPDATA%\LigthShotApp), so the
    /// user keeps their shortcut and save folder. The old file is left in place.
    /// </summary>
    private static void MigrateLegacySettings(AppSettings settings, string path)
    {
        if (File.Exists(path)) return;

        var legacy = Path.Combine(settings.LegacySettingsDirectory, SettingsFileName);
        if (!File.Exists(legacy)) return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(legacy, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("Could not migrate settings from LigthShotApp.", ex);
        }
    }

    private static string GetSettingsPath(AppSettings settings) =>
        Path.Combine(settings.SettingsDirectory, SettingsFileName);
}
