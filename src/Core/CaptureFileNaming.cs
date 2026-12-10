using System.IO;

namespace SnapMark.src.Core;

/// <summary>
/// Naming convention for saved captures. The history window lists only files with this prefix,
/// so a save folder shared with other pictures (e.g. the Pictures library) stays uncluttered.
/// </summary>
public static class CaptureFileNaming
{
    public const string Prefix = "capture_";

    public static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp"];

    public static bool IsCaptureFile(string path) =>
        Path.GetFileName(path).StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) &&
        ImageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());
}
