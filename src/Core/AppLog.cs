using System.IO;

namespace SnapMark.src.Core;

/// <summary>
/// Minimal error log at %LOCALAPPDATA%\SnapMark\log.txt. Logging never throws:
/// a failure to write the log must not turn into a second error.
/// </summary>
public static class AppLog
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly object Gate = new();

    public static string LogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SnapMark", "log.txt");

    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    public static void Warn(string message, Exception? ex = null) => Write("WARN", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);

                // Keep one previous log so the file never grows without bound.
                var info = new FileInfo(LogPath);
                if (info.Exists && info.Length > MaxBytes)
                    File.Move(LogPath, LogPath + ".old", overwrite: true);

                var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}";
                if (ex is not null) line += Environment.NewLine + ex;
                File.AppendAllText(LogPath, line + Environment.NewLine);
            }
        }
        catch
        {
            // Nothing sensible to do if the log itself can't be written.
        }
    }
}
