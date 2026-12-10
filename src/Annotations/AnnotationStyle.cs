using System.Windows.Media;

namespace SnapMark.src.Annotations;

public enum StrokeSize
{
    Small,
    Medium,
    Large
}

/// <summary>
/// The color and size currently selected in the toolbar. Every tool reads it when it creates
/// a new annotation; existing annotations keep the style they were created with.
/// </summary>
public sealed class AnnotationStyle
{
    public System.Windows.Media.Color Color { get; set; } = Colors.Red;
    public StrokeSize Size { get; set; } = StrokeSize.Medium;

    /// <summary>Line width for pen strokes and shapes.</summary>
    public double StrokeThickness => Size switch
    {
        StrokeSize.Small => 2,
        StrokeSize.Large => 6,
        _ => 3.5
    };

    public double FontSize => Size switch
    {
        StrokeSize.Small => 14,
        StrokeSize.Large => 28,
        _ => 18
    };

    public double StepDiameter => Size switch
    {
        StrokeSize.Small => 22,
        StrokeSize.Large => 40,
        _ => 30
    };

    /// <summary>Pixel block size for the pixelate (redaction) tool.</summary>
    public int PixelBlockSize => Size switch
    {
        StrokeSize.Small => 8,
        StrokeSize.Large => 20,
        _ => 12
    };
}
