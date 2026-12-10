using System.Windows.Ink;
using System.Windows.Media;

namespace SnapMark.src.Annotations;

public sealed class Highlighter : Annotation
{
    public override DrawingAttributes CreateDrawingAttributes()
    {
        return new DrawingAttributes
        {
            Color = System.Windows.Media.Color.FromArgb(120, Color.R, Color.G, Color.B),
            Width = Math.Max(8, Thickness * 4),
            Height = Math.Max(8, Thickness * 4),
            IsHighlighter = true,
            FitToCurve = true
        };
    }
}
