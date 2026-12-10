using System.IO;
using System.Text.Json.Serialization;

namespace SnapMark.src.Core;

public sealed class AppSettings
{
    public uint HotkeyModifiers { get; set; } = 0;
    public uint HotkeyVirtualKey { get; set; } = 0x2C; // PrintScreen
    public string DefaultSaveDirectory { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);

    /// <summary>Copy every new capture to the clipboard as soon as the editor opens.</summary>
    public bool AutoCopyAfterCapture { get; set; }

    [JsonIgnore]
    public string SettingsDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SnapMark");

    /// <summary>Settings folder used before the app was renamed from LigthShotApp.</summary>
    [JsonIgnore]
    public string LegacySettingsDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LigthShotApp");
}
