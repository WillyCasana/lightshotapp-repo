using System.IO;
using System.Text.Json;

namespace LigthShotApp.src.Core;

public static class SettingsManager
{
    private const string SettingsFileName = "settings.json";

    public static AppSettings Load()
    {
        var settings = new AppSettings();
        var path = GetSettingsPath(settings);
        if (!File.Exists(path))
        {
            Save(settings);
            return settings;
        }

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? settings;
        }
        catch
        {
            return settings;
        }
    }

    public static void Save(AppSettings settings)
    {
        var path = GetSettingsPath(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    private static string GetSettingsPath(AppSettings settings) =>
        Path.Combine(settings.SettingsDirectory, SettingsFileName);
}
