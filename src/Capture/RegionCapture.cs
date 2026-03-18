using System.Windows;
using System.Windows.Media.Imaging;

namespace LigthShotApp.src.Capture;

public static class RegionCapture
{
    public static BitmapSource Capture(Rect region) => ScreenCapture.CaptureRegion(region);
}
