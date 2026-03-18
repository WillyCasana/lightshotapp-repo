using System.Windows.Ink;
using System.Windows.Media;

namespace LigthShotApp.src.Annotations;

public abstract class Annotation
{
    public System.Windows.Media.Color Color { get; set; } = Colors.Red;
    public double Thickness { get; set; } = 2;

    public abstract DrawingAttributes CreateDrawingAttributes();
}
