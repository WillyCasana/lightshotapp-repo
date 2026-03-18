using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LigthShotApp.src.UI;

public partial class CaptureOverlayWindow : Window
{
    private System.Windows.Point _startPoint;
    private bool _isSelecting;

    public event EventHandler<Rect>? CaptureCompleted;

    public CaptureOverlayWindow()
    {
        InitializeComponent();
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        KeyDown += OnKeyDown;
        Loaded += (_, _) => Focus();
    }

    private void OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_isSelecting)
            {
                _isSelecting = false;
                Mouse.Capture(null);
                SelectionRectangle.Visibility = Visibility.Collapsed;
            }
            else
            {
                Close();
            }
        }
    }

    private void RootCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isSelecting = true;
        _startPoint = e.GetPosition(this);
        SelectionRectangle.Visibility = Visibility.Visible;
        UpdateSelection(_startPoint, _startPoint);
        Mouse.Capture(RootCanvas);
    }

    private void RootCanvas_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isSelecting)
        {
            return;
        }

        UpdateSelection(_startPoint, e.GetPosition(this));
    }

    private void RootCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSelecting)
        {
            return;
        }

        _isSelecting = false;
        Mouse.Capture(null);
        var endPoint = e.GetPosition(this);
        var rect = GetRect(_startPoint, endPoint);

        // Resolve DPI scale before the window closes (needed for correct physical pixel coords)
        var dpi = VisualTreeHelper.GetDpi(this);
        var scaleX = dpi.DpiScaleX;
        var scaleY = dpi.DpiScaleY;

        Close();

        if (rect.Width > 4 && rect.Height > 4)
        {
            // Convert WPF logical units → physical pixels for CopyFromScreen
            var physicalRect = new Rect(
                (rect.X + Left) * scaleX,
                (rect.Y + Top) * scaleY,
                rect.Width * scaleX,
                rect.Height * scaleY);

            CaptureCompleted?.Invoke(this, physicalRect);
        }
    }

    private void UpdateSelection(System.Windows.Point a, System.Windows.Point b)
    {
        var rect = GetRect(a, b);
        Canvas.SetLeft(SelectionRectangle, rect.X);
        Canvas.SetTop(SelectionRectangle, rect.Y);
        SelectionRectangle.Width = rect.Width;
        SelectionRectangle.Height = rect.Height;
    }

    private static Rect GetRect(System.Windows.Point a, System.Windows.Point b)
    {
        var x = Math.Min(a.X, b.X);
        var y = Math.Min(a.Y, b.Y);
        var width = Math.Abs(a.X - b.X);
        var height = Math.Abs(a.Y - b.Y);
        return new Rect(x, y, width, height);
    }
}
