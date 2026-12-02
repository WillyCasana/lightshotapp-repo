using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LigthShotApp.src.Capture;

namespace LigthShotApp.src.UI;

/// <summary>
/// Full-virtual-screen overlay that shows a frozen screenshot and lets the user select a region.
/// The selection is cropped from the frozen bitmap, so the result is exactly what was on screen
/// when the capture started (menus, tooltips and hover states included) and is independent of DPI.
/// </summary>
public partial class CaptureOverlayWindow : Window
{
    private const int MinSelectionPixels = 4;
    private const int WmDpiChanged = 0x02E0;

    private readonly BitmapSource _frozen;
    private System.Windows.Point _startPoint;
    private bool _isSelecting;

    /// <summary>Raised with the cropped bitmap when the user finishes a valid selection.</summary>
    public event EventHandler<BitmapSource>? CaptureCompleted;

    public CaptureOverlayWindow(BitmapSource frozenScreen)
    {
        _frozen = frozenScreen;
        InitializeComponent();
        FrozenImage.Source = frozenScreen;

        KeyDown += OnKeyDown;
        SourceInitialized += (_, _) => CoverVirtualScreen();
        Loaded += (_, _) =>
        {
            CoverVirtualScreen();
            Activate();
            Focus();
        };
        RootGrid.SizeChanged += (_, _) => UpdateDim(null);
    }

    // ── Window placement ─────────────────────────────────────────────────────

    /// <summary>
    /// Positions the HWND over the whole virtual screen in physical pixels.
    /// Because the frozen image fills the client area, every screen pixel maps to one bitmap pixel
    /// even when monitors use different DPI scales.
    /// </summary>
    private void CoverVirtualScreen()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero) return;

        if (HwndSource.FromHwnd(hwnd) is { } source)
        {
            source.RemoveHook(SuppressDpiResize);
            source.AddHook(SuppressDpiResize);
        }

        var b = ScreenCapture.GetVirtualScreenBounds();
        SetWindowPos(hwnd, HwndTopmost, b.X, b.Y, b.Width, b.Height, SwpShowWindow);
    }

    // Spanning monitors with different DPI triggers WM_DPICHANGED, whose default handling would
    // resize the window to the "suggested" rect. We always want to cover the full virtual screen.
    private static nint SuppressDpiResize(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmDpiChanged) handled = true;
        return nint.Zero;
    }

    // ── Input ────────────────────────────────────────────────────────────────

    private void OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;

        if (_isSelecting)
            CancelSelection();
        else
            Close();
    }

    private void Root_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isSelecting)
            CancelSelection();
        else
            Close();
    }

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isSelecting = true;
        _startPoint = e.GetPosition(RootGrid);
        SelectionRectangle.Visibility = Visibility.Visible;
        SizeLabel.Visibility = Visibility.Visible;
        UpdateSelection(_startPoint, _startPoint);
        Mouse.Capture(RootGrid);
    }

    private void Root_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isSelecting) return;
        UpdateSelection(_startPoint, e.GetPosition(RootGrid));
    }

    private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSelecting) return;

        _isSelecting = false;
        Mouse.Capture(null);

        var pixels = ToPixelRect(GetRect(_startPoint, e.GetPosition(RootGrid)));
        if (pixels.Width <= MinSelectionPixels || pixels.Height <= MinSelectionPixels)
        {
            CancelSelection();
            return;
        }

        var cropped = new CroppedBitmap(_frozen, pixels);
        cropped.Freeze();

        Close();
        CaptureCompleted?.Invoke(this, cropped);
    }

    private void CancelSelection()
    {
        _isSelecting = false;
        Mouse.Capture(null);
        SelectionRectangle.Visibility = Visibility.Collapsed;
        SizeLabel.Visibility = Visibility.Collapsed;
        UpdateDim(null);
    }

    // ── Rendering ────────────────────────────────────────────────────────────

    private void UpdateSelection(System.Windows.Point a, System.Windows.Point b)
    {
        var rect = GetRect(a, b);
        Canvas.SetLeft(SelectionRectangle, rect.X);
        Canvas.SetTop(SelectionRectangle, rect.Y);
        SelectionRectangle.Width = rect.Width;
        SelectionRectangle.Height = rect.Height;
        UpdateDim(rect);

        var pixels = ToPixelRect(rect);
        SizeText.Text = $"{pixels.Width} × {pixels.Height}";

        // Place the label above the selection, or inside it when there is no room above.
        var labelTop = rect.Y - 24;
        Canvas.SetLeft(SizeLabel, rect.X);
        Canvas.SetTop(SizeLabel, labelTop >= 0 ? labelTop : rect.Y + 4);
    }

    private void UpdateDim(Rect? selection)
    {
        var full = new RectangleGeometry(new Rect(0, 0, RootGrid.ActualWidth, RootGrid.ActualHeight));
        DimPath.Data = selection is { } s
            ? new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(s))
            : full;
    }

    // ── Coordinate mapping ───────────────────────────────────────────────────

    /// <summary>Maps a rect in overlay DIPs to a rect in frozen-bitmap pixels, clamped to the bitmap.</summary>
    private Int32Rect ToPixelRect(Rect rect)
    {
        if (RootGrid.ActualWidth <= 0 || RootGrid.ActualHeight <= 0)
            return Int32Rect.Empty;

        var sx = _frozen.PixelWidth / RootGrid.ActualWidth;
        var sy = _frozen.PixelHeight / RootGrid.ActualHeight;

        var left = Math.Clamp((int)Math.Round(rect.Left * sx), 0, _frozen.PixelWidth);
        var top = Math.Clamp((int)Math.Round(rect.Top * sy), 0, _frozen.PixelHeight);
        var right = Math.Clamp((int)Math.Round(rect.Right * sx), 0, _frozen.PixelWidth);
        var bottom = Math.Clamp((int)Math.Round(rect.Bottom * sy), 0, _frozen.PixelHeight);

        return new Int32Rect(left, top, right - left, bottom - top);
    }

    private static Rect GetRect(System.Windows.Point a, System.Windows.Point b)
    {
        var x = Math.Min(a.X, b.X);
        var y = Math.Min(a.Y, b.Y);
        return new Rect(x, y, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    // ── Win32 ────────────────────────────────────────────────────────────────

    private static readonly nint HwndTopmost = new(-1);
    private const uint SwpShowWindow = 0x0040;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
}
