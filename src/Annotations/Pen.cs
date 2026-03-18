using System.Windows.Ink;
using System.Windows.Media;

namespace LigthShotApp.src.Annotations;

public sealed class Pen : Annotation
{
    public override DrawingAttributes CreateDrawingAttributes()
    {
        return new DrawingAttributes
        {
            Color = Color,
            Width = Thickness,
            Height = Thickness,
            FitToCurve = true,
            IgnorePressure = true
        };
    }
}
