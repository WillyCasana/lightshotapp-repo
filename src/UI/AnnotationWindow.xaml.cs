using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LigthShotApp.src.Annotations;
using LigthShotApp.src.Core;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using AnnotationPen = LigthShotApp.src.Annotations.Pen;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfCursors = System.Windows.Input.Cursors;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace LigthShotApp.src.UI;

public partial class AnnotationWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Stack<StrokeCollection> _undoStack = new();
    private readonly Stack<StrokeCollection> _redoStack = new();

    private string _currentTool = "Pen";
    private bool _textToolActive;
    private WpfTextBox? _activeTextBox;
    private WpfColor _textColor = Colors.Red;
    private double _textFontSize = 18;

    // Drag state for text labels
    private TextBlock? _draggingLabel;
    private System.Windows.Point _dragOffset;

    // Arrow tool state
    private bool _arrowToolActive;
    private System.Windows.Point _arrowStart;
    private System.Windows.Shapes.Path? _previewArrow;

    // Eraser state
    private bool _eraserActive;
    private bool _eraserDragging;

    // Hand (pan) tool state
    private bool _handToolActive;
    private System.Windows.Point _handDragOrigin;
    private double _handScrollH;
    private double _handScrollV;

    public AnnotationWindow(BitmapSource screenshot)
    {
        _settings = SettingsManager.Load();
        InitializeComponent();
        CaptureImage.Source = screenshot;
        Ink.Width = screenshot.PixelWidth;
        Ink.Height = screenshot.PixelHeight;
        CaptureSurface.Width = screenshot.PixelWidth;
        CaptureSurface.Height = screenshot.PixelHeight;

        var pen = new AnnotationPen { Color = Colors.Red, Thickness = 2 };
        Ink.DefaultDrawingAttributes = pen.CreateDrawingAttributes();
        Ink.StrokeCollected += (_, _) => PushUndoState();
        Toolbar.ToolSelected += ToolbarOnToolSelected;
        PushUndoState();
    }

    private void ToolbarOnToolSelected(object? sender, string action)
    {
        DeactivateTextTool();
        DeactivateEraser();
        DeactivateArrowTool();
        DeactivateHandTool();

        switch (action)
        {
            case "Hand":
                _currentTool = "Hand";
                ActivateHandTool();
                break;
            case "Pen":
                _currentTool = "Pen";
                Ink.EditingMode = InkCanvasEditingMode.Ink;
                Ink.Cursor = WpfCursors.Pen;
                Ink.DefaultDrawingAttributes = new AnnotationPen { Color = Colors.Red, Thickness = 2 }.CreateDrawingAttributes();
                break;
            case "Arrow":
                _currentTool = "Arrow";
                ActivateArrowTool();
                break;
            case "Highlighter":
                _currentTool = "Highlighter";
                Ink.EditingMode = InkCanvasEditingMode.Ink;
                Ink.Cursor = WpfCursors.Pen;
                Ink.DefaultDrawingAttributes = new Highlighter { Color = Colors.Yellow, Thickness = 4 }.CreateDrawingAttributes();
                break;
            case "Text":
                _currentTool = "Text";
                ActivateTextTool();
                break;
            case "Eraser":
                _currentTool = "Eraser";
                ActivateEraser();
                break;
            case "Undo":
                Undo();
                break;
            case "Redo":
                Redo();
                break;
            case "Save":
                CommitActiveTextBox();
                SaveCaptureToFile();
                break;
            case "Copy":
                CommitActiveTextBox();
                System.Windows.Clipboard.SetImage(RenderCapture());
                break;
        }
    }

    // ── Text tool ─────────────────────────────────────────────────────────────

    private void ActivateTextTool()
    {
        if (_textToolActive) return;
        _textToolActive = true;
        Ink.EditingMode = InkCanvasEditingMode.None;
        Ink.Cursor = WpfCursors.IBeam;
        Ink.MouseLeftButtonDown += Ink_PlaceText;
    }

    private void DeactivateTextTool()
    {
        if (!_textToolActive) return;
        _textToolActive = false;
        Ink.MouseLeftButtonDown -= Ink_PlaceText;
        Ink.Cursor = WpfCursors.Arrow;
        CommitActiveTextBox();
    }

    private void Ink_PlaceText(object sender, MouseButtonEventArgs e)
    {
        // Commit any previous text box before placing a new one
        CommitActiveTextBox();

        var pos = e.GetPosition(Ink);

        _activeTextBox = new WpfTextBox
        {
            FontSize = _textFontSize,
            FontFamily = new WpfFontFamily("Segoe UI"),
            Foreground = new SolidColorBrush(_textColor),
            Background = new SolidColorBrush(WpfColor.FromArgb(40, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(WpfColor.FromArgb(180, 80, 160, 255)),
            BorderThickness = new Thickness(1),
            CaretBrush = new SolidColorBrush(_textColor),
            MinWidth = 60,
            Padding = new Thickness(2),
            AcceptsReturn = false,
        };

        InkCanvas.SetLeft(_activeTextBox, pos.X);
        InkCanvas.SetTop(_activeTextBox, pos.Y);
        Ink.Children.Add(_activeTextBox);

        _activeTextBox.KeyDown += TextBox_KeyDown;
        _activeTextBox.LostFocus += (_, _) => CommitActiveTextBox();
        _activeTextBox.Focus();

        e.Handled = true;
    }

    private void TextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Return)
        {
            CommitActiveTextBox();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            // Discard without committing
            if (_activeTextBox is not null)
            {
                Ink.Children.Remove(_activeTextBox);
                _activeTextBox = null;
            }
            e.Handled = true;
        }
    }

    private void CommitActiveTextBox()
    {
        if (_activeTextBox is null) return;

        var text = _activeTextBox.Text;
        var left = InkCanvas.GetLeft(_activeTextBox);
        var top = InkCanvas.GetTop(_activeTextBox);
        Ink.Children.Remove(_activeTextBox);
        _activeTextBox = null;

        if (string.IsNullOrWhiteSpace(text)) return;

        var label = new TextBlock
        {
            Text = text,
            FontSize = _textFontSize,
            FontFamily = new WpfFontFamily("Segoe UI"),
            Foreground = new SolidColorBrush(_textColor),
            Background = WpfBrushes.Transparent,
        };

        InkCanvas.SetLeft(label, left);
        InkCanvas.SetTop(label, top);
        AttachLabelHandlers(label);
        Ink.Children.Add(label);
    }

    // ── Text label interaction (erase + drag) ─────────────────────────────────

    private void AttachLabelHandlers(TextBlock label)
    {
        label.Cursor = WpfCursors.SizeAll;
        label.MouseLeftButtonDown += Label_MouseDown;
        label.MouseMove += Label_MouseMove;
        label.MouseLeftButtonUp += Label_MouseUp;
    }

    private void Label_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBlock label) return;

        if (_currentTool == "Text")
        {
            // Commit any active input box before starting to drag
            CommitActiveTextBox();

            _draggingLabel = label;
            var pos = e.GetPosition(Ink);
            _dragOffset = new System.Windows.Point(
                pos.X - InkCanvas.GetLeft(label),
                pos.Y - InkCanvas.GetTop(label));
            label.CaptureMouse();
            e.Handled = true;  // prevent Ink_PlaceText from firing
        }
    }

    private void Label_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_draggingLabel is null || sender != _draggingLabel) return;

        var pos = e.GetPosition(Ink);
        InkCanvas.SetLeft(_draggingLabel, pos.X - _dragOffset.X);
        InkCanvas.SetTop(_draggingLabel, pos.Y - _dragOffset.Y);
        e.Handled = true;
    }

    private void Label_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggingLabel is null) return;
        _draggingLabel.ReleaseMouseCapture();
        _draggingLabel = null;
        e.Handled = true;
    }

    // ── Arrow tool ────────────────────────────────────────────────────────────

    private void ActivateArrowTool()
    {
        if (_arrowToolActive) return;
        _arrowToolActive = true;
        Ink.EditingMode = InkCanvasEditingMode.None;
        Ink.Cursor = WpfCursors.Cross;
        Ink.MouseLeftButtonDown += Arrow_MouseDown;
        Ink.MouseMove += Arrow_MouseMove;
        Ink.MouseLeftButtonUp += Arrow_MouseUp;
    }

    private void DeactivateArrowTool()
    {
        if (!_arrowToolActive) return;
        _arrowToolActive = false;
        Ink.MouseLeftButtonDown -= Arrow_MouseDown;
        Ink.MouseMove -= Arrow_MouseMove;
        Ink.MouseLeftButtonUp -= Arrow_MouseUp;
        if (_previewArrow is not null)
        {
            Ink.Children.Remove(_previewArrow);
            _previewArrow = null;
        }
    }

    private void Arrow_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _arrowStart = e.GetPosition(Ink);
        _previewArrow = BuildArrowPath(_arrowStart, _arrowStart);
        Ink.Children.Add(_previewArrow);
        Mouse.Capture(Ink);
        e.Handled = true;
    }

    private void Arrow_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_previewArrow is null || e.LeftButton != MouseButtonState.Pressed) return;
        UpdateArrowGeometry(_previewArrow, _arrowStart, e.GetPosition(Ink));
    }

    private void Arrow_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_previewArrow is null) return;
        UpdateArrowGeometry(_previewArrow, _arrowStart, e.GetPosition(Ink));
        Mouse.Capture(null);
        _previewArrow = null;
    }

    private static System.Windows.Shapes.Path BuildArrowPath(
        System.Windows.Point start, System.Windows.Point end)
    {
        var path = new System.Windows.Shapes.Path
        {
            Stroke = new SolidColorBrush(Colors.Red),
            StrokeThickness = 2.5,
            Fill = new SolidColorBrush(Colors.Red),
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        UpdateArrowGeometry(path, start, end);
        return path;
    }

    private static void UpdateArrowGeometry(
        System.Windows.Shapes.Path path,
        System.Windows.Point start,
        System.Windows.Point end)
    {
        const double headLength = 16;
        const double headWidth = 7;

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            // Shaft
            ctx.BeginFigure(start, false, false);
            ctx.LineTo(end, true, false);

            var dx = end.X - start.X;
            var dy = end.Y - start.Y;
            var len = Math.Sqrt(dx * dx + dy * dy);
            if (len > 1)
            {
                // Unit vector along the arrow and its perpendicular
                var ux = dx / len;
                var uy = dy / len;

                // Two wing points of the arrowhead
                var wing1 = new System.Windows.Point(
                    end.X - headLength * ux - headWidth * uy,
                    end.Y - headLength * uy + headWidth * ux);
                var wing2 = new System.Windows.Point(
                    end.X - headLength * ux + headWidth * uy,
                    end.Y - headLength * uy - headWidth * ux);

                // Filled triangle arrowhead
                ctx.BeginFigure(end, true, true);
                ctx.LineTo(wing1, true, false);
                ctx.LineTo(wing2, true, false);
            }
        }
        geo.Freeze();
        path.Data = geo;
    }

    // ── Eraser (InkCanvasEditingMode.None + manual hit-test for strokes & text) ──

    private void ActivateEraser()
    {
        if (_eraserActive) return;
        _eraserActive = true;
        Ink.EditingMode = InkCanvasEditingMode.None;
        Ink.ForceCursor = true;
        Ink.Cursor = EraserCursor.Get();
        Ink.MouseLeftButtonDown += Eraser_MouseDown;
        Ink.MouseMove += Eraser_MouseMove;
        Ink.MouseLeftButtonUp += Eraser_MouseUp;
    }

    private void DeactivateEraser()
    {
        if (!_eraserActive) return;
        _eraserActive = false;
        _eraserDragging = false;
        Ink.ForceCursor = false;
        Ink.MouseLeftButtonDown -= Eraser_MouseDown;
        Ink.MouseMove -= Eraser_MouseMove;
        Ink.MouseLeftButtonUp -= Eraser_MouseUp;
    }

    private void Eraser_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _eraserDragging = true;
        EraseAt(e.GetPosition(Ink));
        Mouse.Capture(Ink);
    }

    private void Eraser_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_eraserDragging || e.LeftButton != MouseButtonState.Pressed) return;
        EraseAt(e.GetPosition(Ink));
    }

    private void Eraser_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _eraserDragging = false;
        Mouse.Capture(null);
    }

    private void EraseAt(System.Windows.Point pos)
    {
        const double radius = 10;

        foreach (var stroke in Ink.Strokes.HitTest(pos, radius).ToList())
            Ink.Strokes.Remove(stroke);

        foreach (var label in Ink.Children.OfType<TextBlock>().ToList())
        {
            var bounds = new Rect(
                InkCanvas.GetLeft(label), InkCanvas.GetTop(label),
                label.ActualWidth, label.ActualHeight);
            if (bounds.Contains(pos))
                Ink.Children.Remove(label);
        }

        // Erase arrow paths — use WPF geometry hit-test for accuracy
        var hitPen = new System.Windows.Media.Pen(WpfBrushes.Black, radius * 2);
        foreach (var arrow in Ink.Children.OfType<System.Windows.Shapes.Path>().ToList())
        {
            if (arrow.Data is not null &&
                (arrow.Data.FillContains(pos) || arrow.Data.StrokeContains(hitPen, pos)))
            {
                Ink.Children.Remove(arrow);
            }
        }
    }

    // ── Custom eraser cursor (rectangle shape matching the InkCanvas built-in) ──

    private static class EraserCursor
    {
        private static System.Windows.Input.Cursor? _cache;

        public static System.Windows.Input.Cursor Get() => _cache ??= Build();

        private static System.Windows.Input.Cursor Build()
        {
            using var bmp = new System.Drawing.Bitmap(24, 16,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.Clear(System.Drawing.Color.Transparent);
                g.FillRectangle(
                    new System.Drawing.SolidBrush(System.Drawing.Color.WhiteSmoke),
                    1, 1, 22, 13);
                g.FillRectangle(
                    new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 255, 182, 193)),
                    1, 8, 22, 6);
                g.DrawRectangle(System.Drawing.Pens.DimGray, 1, 1, 22, 13);
                g.DrawLine(System.Drawing.Pens.DimGray, 1, 8, 23, 8);
            }

            var hIcon = bmp.GetHicon();
            GetIconInfo(hIcon, out var info);
            DestroyIcon(hIcon);

            info.fIcon = false;
            info.xHotspot = 0;
            info.yHotspot = 7;

            var hCursor = CreateIconIndirect(ref info);
            DeleteObject(info.hbmColor);
            DeleteObject(info.hbmMask);

            return CursorInteropHelper.Create(new SafeFileHandle(hCursor, true));
        }

        [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref ICONINFO i);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out ICONINFO i);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("gdi32.dll")]  static extern bool DeleteObject(IntPtr h);

        [StructLayout(LayoutKind.Sequential)]
        struct ICONINFO
        {
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }
    }

    // ── Hand / pan tool ───────────────────────────────────────────────────────

    private void ActivateHandTool()
    {
        if (_handToolActive) return;
        _handToolActive = true;
        Ink.EditingMode = InkCanvasEditingMode.None;
        Ink.ForceCursor = true;
        Ink.Cursor = WpfCursors.Hand;
        Ink.MouseLeftButtonDown += Hand_MouseDown;
        Ink.MouseMove           += Hand_MouseMove;
        Ink.MouseLeftButtonUp   += Hand_MouseUp;
    }

    private void DeactivateHandTool()
    {
        if (!_handToolActive) return;
        _handToolActive = false;
        Ink.ForceCursor = false;
        Ink.MouseLeftButtonDown -= Hand_MouseDown;
        Ink.MouseMove           -= Hand_MouseMove;
        Ink.MouseLeftButtonUp   -= Hand_MouseUp;
    }

    private void Hand_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _handDragOrigin = e.GetPosition(this);
        _handScrollH    = Scroller.HorizontalOffset;
        _handScrollV    = Scroller.VerticalOffset;
        Mouse.Capture(Ink);
        Ink.Cursor = WpfCursors.SizeAll;   // closed-hand while dragging
        e.Handled = true;
    }

    private void Hand_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        var current = e.GetPosition(this);
        Scroller.ScrollToHorizontalOffset(_handScrollH - (current.X - _handDragOrigin.X));
        Scroller.ScrollToVerticalOffset  (_handScrollV - (current.Y - _handDragOrigin.Y));
    }

    private void Hand_MouseUp(object sender, MouseButtonEventArgs e)
    {
        Mouse.Capture(null);
        Ink.Cursor = WpfCursors.Hand;
    }

    private void PushUndoState()
    {
        _undoStack.Push(Ink.Strokes.Clone());
        _redoStack.Clear();
    }

    private void Undo()
    {
        if (_undoStack.Count <= 1)
        {
            return;
        }

        var current = _undoStack.Pop();
        _redoStack.Push(current);
        Ink.Strokes = _undoStack.Peek().Clone();
    }

    private void Redo()
    {
        if (_redoStack.Count == 0)
        {
            return;
        }

        var next = _redoStack.Pop();
        _undoStack.Push(next.Clone());
        Ink.Strokes = next.Clone();
    }

    private BitmapSource RenderCapture()
    {
        CaptureSurface.Measure(new System.Windows.Size(CaptureSurface.Width, CaptureSurface.Height));
        CaptureSurface.Arrange(new Rect(new System.Windows.Size(CaptureSurface.Width, CaptureSurface.Height)));
        CaptureSurface.UpdateLayout();

        var target = new RenderTargetBitmap(
            (int)CaptureSurface.Width,
            (int)CaptureSurface.Height,
            96,
            96,
            PixelFormats.Pbgra32);
        target.Render(CaptureSurface);
        return target;
    }

    private void SaveCaptureToFile()
    {
        Directory.CreateDirectory(_settings.DefaultSaveDirectory);
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            InitialDirectory = _settings.DefaultSaveDirectory,
            FileName = $"capture_{DateTime.Now:yyyyMMdd_HHmmss}",
            Filter = "PNG|*.png|JPEG|*.jpg|BMP|*.bmp"
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var image = RenderCapture();
        BitmapEncoder encoder = Path.GetExtension(dialog.FileName).ToLowerInvariant() switch
        {
            ".jpg" => new JpegBitmapEncoder(),
            ".bmp" => new BmpBitmapEncoder(),
            _ => new PngBitmapEncoder()
        };
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(dialog.FileName);
        encoder.Save(stream);
    }

    private void AnnotationWindow_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            // If a text box is active, cancel just the text entry; otherwise close the window
            if (_activeTextBox is not null)
            {
                Ink.Children.Remove(_activeTextBox);
                _activeTextBox = null;
                return;
            }
            DeactivateTextTool();
            Close();
        }
        else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            Undo();
        }
        else if (e.Key == Key.Y && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            Redo();
        }
        else if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            SaveCaptureToFile();
        }
        else if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) != 0 && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            System.Windows.Clipboard.SetImage(RenderCapture());
        }
    }

}
