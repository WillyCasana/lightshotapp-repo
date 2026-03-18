using System.IO;
using System.Text.Json.Serialization;

namespace LigthShotApp.src.Core;

public sealed class AppSettings
{
    public uint HotkeyModifiers { get; set; } = 0;
    public uint HotkeyVirtualKey { get; set; } = 0x2C; // PrintScreen
    public string DefaultSaveDirectory { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);

    [JsonIgnore]
    public string SettingsDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LigthShotApp");
}
