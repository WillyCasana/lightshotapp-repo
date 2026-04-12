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
    private TextBlock? _editingLabel;
    private WpfColor _textColor = Colors.Red;
    private double _textFontSize = 18;

    // Drag state for text labels
    private TextBlock? _draggingLabel;
    private System.Windows.Point _dragOffset;

    // Arrow tool state
    private bool _arrowToolActive;
    private System.Windows.Point _arrowStart;
    private System.Windows.Shapes.Path? _previewArrow;
    private System.Windows.Shapes.Path? _draggingArrow;
    private System.Windows.Point _arrowDragStart;
    private System.Windows.Point _arrowOriginalStart;
    private System.Windows.Point _arrowOriginalEnd;

    // Line tool state
    private bool _lineToolActive;
    private System.Windows.Point _lineStart;
    private System.Windows.Shapes.Line? _previewLine;
    private System.Windows.Shapes.Line? _draggingLine;
    private System.Windows.Point _lineDragStart;
    private double _lineDragX1;
    private double _lineDragY1;
    private double _lineDragX2;
    private double _lineDragY2;
    
    // Rectangle tool state
    private bool _rectangleToolActive;
    private System.Windows.Point _rectangleStart;
    private System.Windows.Shapes.Rectangle? _previewRectangle;
    private System.Windows.Shapes.Rectangle? _draggingRectangle;
    private System.Windows.Point _rectangleDragOffset;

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
        DeactivateLineTool();
        DeactivateRectangleTool();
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
            case "Line":
                _currentTool = "Line";
                ActivateLineTool();
                break;
            case "Rectangle":
                _currentTool = "Rectangle";
                ActivateRectangleTool();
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
            if (_editingLabel is not null)
            {
                _editingLabel.Visibility = Visibility.Visible;
                _editingLabel = null;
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

        if (_editingLabel is not null)
        {
            var editingLabel = _editingLabel;
            _editingLabel = null;

            if (string.IsNullOrWhiteSpace(text))
            {
                Ink.Children.Remove(editingLabel);
                return;
            }

            editingLabel.Text = text;
            InkCanvas.SetLeft(editingLabel, left);
            InkCanvas.SetTop(editingLabel, top);
            editingLabel.Visibility = Visibility.Visible;
            return;
        }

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

    private void BeginEditLabel(TextBlock label)
    {
        CommitActiveTextBox();

        _editingLabel = label;
        var left = InkCanvas.GetLeft(label);
        var top = InkCanvas.GetTop(label);

        _activeTextBox = new WpfTextBox
        {
            Text = label.Text,
            FontSize = label.FontSize,
            FontFamily = label.FontFamily,
            Foreground = label.Foreground,
            Background = new SolidColorBrush(WpfColor.FromArgb(40, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(WpfColor.FromArgb(180, 80, 160, 255)),
            BorderThickness = new Thickness(1),
            CaretBrush = label.Foreground,
            MinWidth = 60,
            Padding = new Thickness(2),
            AcceptsReturn = false,
            Width = Math.Max(60, label.ActualWidth + 24),
        };

        InkCanvas.SetLeft(_activeTextBox, left);
        InkCanvas.SetTop(_activeTextBox, top);
        Ink.Children.Add(_activeTextBox);
        label.Visibility = Visibility.Collapsed;

        _activeTextBox.KeyDown += TextBox_KeyDown;
        _activeTextBox.LostFocus += (_, _) => CommitActiveTextBox();
        _activeTextBox.Focus();
        _activeTextBox.SelectAll();
    }

    private void Label_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBlock label) return;

        if (_currentTool == "Text")
        {
            if (e.ClickCount == 2)
            {
                BeginEditLabel(label);
                e.Handled = true;
                return;
            }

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
        Ink.Cursor = ToolCursors.GetArrow();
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
        AttachArrowHandlers(_previewArrow);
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
        path.Tag = new ArrowPoints(start, end);
    }

    private void AttachArrowHandlers(System.Windows.Shapes.Path arrow)
    {
        arrow.Cursor = WpfCursors.SizeAll;
        arrow.MouseLeftButtonDown += DrawnArrow_MouseDown;
        arrow.MouseMove += DrawnArrow_MouseMove;
        arrow.MouseLeftButtonUp += DrawnArrow_MouseUp;
    }

    private void DrawnArrow_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_currentTool != "Arrow") return;
        if (sender is not System.Windows.Shapes.Path arrow) return;
        if (arrow.Tag is not ArrowPoints points) return;

        _draggingArrow = arrow;
        _arrowDragStart = e.GetPosition(Ink);
        _arrowOriginalStart = points.Start;
        _arrowOriginalEnd = points.End;
        arrow.CaptureMouse();
        e.Handled = true;
    }

    private void DrawnArrow_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_draggingArrow is null || sender != _draggingArrow) return;
        if (e.LeftButton != MouseButtonState.Pressed) return;

        var pos = e.GetPosition(Ink);
        var dx = pos.X - _arrowDragStart.X;
        var dy = pos.Y - _arrowDragStart.Y;
        UpdateArrowGeometry(
            _draggingArrow,
            new System.Windows.Point(_arrowOriginalStart.X + dx, _arrowOriginalStart.Y + dy),
            new System.Windows.Point(_arrowOriginalEnd.X + dx, _arrowOriginalEnd.Y + dy));
        e.Handled = true;
    }

    private void DrawnArrow_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggingArrow is null || sender != _draggingArrow) return;
        _draggingArrow.ReleaseMouseCapture();
        _draggingArrow = null;
        e.Handled = true;
    }

    private readonly record struct ArrowPoints(System.Windows.Point Start, System.Windows.Point End);

    // ── Line tool ─────────────────────────────────────────────────────────────

    private void ActivateLineTool()
    {
        if (_lineToolActive) return;
        _lineToolActive = true;
        Ink.EditingMode = InkCanvasEditingMode.None;
        Ink.Cursor = ToolCursors.GetLine();
        Ink.MouseLeftButtonDown += Line_MouseDown;
        Ink.MouseMove += Line_MouseMove;
        Ink.MouseLeftButtonUp += Line_MouseUp;
    }

    private void DeactivateLineTool()
    {
        if (!_lineToolActive) return;
        _lineToolActive = false;
        Ink.MouseLeftButtonDown -= Line_MouseDown;
        Ink.MouseMove -= Line_MouseMove;
        Ink.MouseLeftButtonUp -= Line_MouseUp;
        if (_previewLine is not null)
        {
            Ink.Children.Remove(_previewLine);
            _previewLine = null;
        }
    }

    private void Line_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _lineStart = e.GetPosition(Ink);
        _previewLine = new System.Windows.Shapes.Line
        {
            Stroke = new SolidColorBrush(Colors.Red),
            StrokeThickness = 2.5,
            X1 = _lineStart.X,
            Y1 = _lineStart.Y,
            X2 = _lineStart.X,
            Y2 = _lineStart.Y
        };
        Ink.Children.Add(_previewLine);
        Mouse.Capture(Ink);
        e.Handled = true;
    }

    private void Line_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_previewLine is null || e.LeftButton != MouseButtonState.Pressed) return;
        var end = e.GetPosition(Ink);
        _previewLine.X2 = end.X;
        _previewLine.Y2 = end.Y;
    }

    private void Line_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_previewLine is null) return;
        var end = e.GetPosition(Ink);
        _previewLine.X2 = end.X;
        _previewLine.Y2 = end.Y;
        AttachLineHandlers(_previewLine);
        Mouse.Capture(null);
        _previewLine = null;
    }

    private void AttachLineHandlers(System.Windows.Shapes.Line line)
    {
        line.Cursor = WpfCursors.SizeAll;
        line.MouseLeftButtonDown += DrawnLine_MouseDown;
        line.MouseMove += DrawnLine_MouseMove;
        line.MouseLeftButtonUp += DrawnLine_MouseUp;
    }

    private void DrawnLine_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_currentTool != "Line") return;
        if (sender is not System.Windows.Shapes.Line line) return;

        _draggingLine = line;
        _lineDragStart = e.GetPosition(Ink);
        _lineDragX1 = line.X1;
        _lineDragY1 = line.Y1;
        _lineDragX2 = line.X2;
        _lineDragY2 = line.Y2;
        line.CaptureMouse();
        e.Handled = true;
    }

    private void DrawnLine_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_draggingLine is null || sender != _draggingLine) return;
        if (e.LeftButton != MouseButtonState.Pressed) return;

        var pos = e.GetPosition(Ink);
        var dx = pos.X - _lineDragStart.X;
        var dy = pos.Y - _lineDragStart.Y;
        _draggingLine.X1 = _lineDragX1 + dx;
        _draggingLine.Y1 = _lineDragY1 + dy;
        _draggingLine.X2 = _lineDragX2 + dx;
        _draggingLine.Y2 = _lineDragY2 + dy;
        e.Handled = true;
    }

    private void DrawnLine_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggingLine is null || sender != _draggingLine) return;
        _draggingLine.ReleaseMouseCapture();
        _draggingLine = null;
        e.Handled = true;
    }
    
    // ── Rectangle tool ────────────────────────────────────────────────────────
    
    private void ActivateRectangleTool()
    {
        if (_rectangleToolActive) return;
        _rectangleToolActive = true;
        Ink.EditingMode = InkCanvasEditingMode.None;
        Ink.Cursor = ToolCursors.GetRectangle();
        Ink.MouseLeftButtonDown += Rectangle_MouseDown;
        Ink.MouseMove += Rectangle_MouseMove;
        Ink.MouseLeftButtonUp += Rectangle_MouseUp;
    }
    
    private void DeactivateRectangleTool()
    {
        if (!_rectangleToolActive) return;
        _rectangleToolActive = false;
        Ink.MouseLeftButtonDown -= Rectangle_MouseDown;
        Ink.MouseMove -= Rectangle_MouseMove;
        Ink.MouseLeftButtonUp -= Rectangle_MouseUp;
        if (_previewRectangle is not null)
        {
            Ink.Children.Remove(_previewRectangle);
            _previewRectangle = null;
        }
    }
    
    private void Rectangle_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _rectangleStart = e.GetPosition(Ink);
        _previewRectangle = new System.Windows.Shapes.Rectangle
        {
            Stroke = new SolidColorBrush(Colors.Red),
            StrokeThickness = 2.5,
            Fill = WpfBrushes.Transparent
        };
        InkCanvas.SetLeft(_previewRectangle, _rectangleStart.X);
        InkCanvas.SetTop(_previewRectangle, _rectangleStart.Y);
        Ink.Children.Add(_previewRectangle);
        Mouse.Capture(Ink);
        e.Handled = true;
    }
    
    private void Rectangle_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_previewRectangle is null || e.LeftButton != MouseButtonState.Pressed) return;
        UpdateRectangleGeometry(_previewRectangle, _rectangleStart, e.GetPosition(Ink));
    }
    
    private void Rectangle_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_previewRectangle is null) return;
        UpdateRectangleGeometry(_previewRectangle, _rectangleStart, e.GetPosition(Ink));
        AttachRectangleHandlers(_previewRectangle);
        Mouse.Capture(null);
        _previewRectangle = null;
    }
    
    private static void UpdateRectangleGeometry(
        System.Windows.Shapes.Rectangle rectangle,
        System.Windows.Point start,
        System.Windows.Point end)
    {
        var left = Math.Min(start.X, end.X);
        var top = Math.Min(start.Y, end.Y);
        var width = Math.Max(1, Math.Abs(end.X - start.X));
        var height = Math.Max(1, Math.Abs(end.Y - start.Y));
        InkCanvas.SetLeft(rectangle, left);
        InkCanvas.SetTop(rectangle, top);
        rectangle.Width = width;
        rectangle.Height = height;
    }

    private void AttachRectangleHandlers(System.Windows.Shapes.Rectangle rectangle)
    {
        rectangle.Cursor = WpfCursors.SizeAll;
        rectangle.MouseLeftButtonDown += DrawnRectangle_MouseDown;
        rectangle.MouseMove += DrawnRectangle_MouseMove;
        rectangle.MouseLeftButtonUp += DrawnRectangle_MouseUp;
    }

    private void DrawnRectangle_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_currentTool != "Rectangle") return;
        if (sender is not System.Windows.Shapes.Rectangle rectangle) return;

        _draggingRectangle = rectangle;
        var pos = e.GetPosition(Ink);
        _rectangleDragOffset = new System.Windows.Point(
            pos.X - InkCanvas.GetLeft(rectangle),
            pos.Y - InkCanvas.GetTop(rectangle));
        rectangle.CaptureMouse();
        e.Handled = true;
    }

    private void DrawnRectangle_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_draggingRectangle is null || sender != _draggingRectangle) return;
        if (e.LeftButton != MouseButtonState.Pressed) return;

        var pos = e.GetPosition(Ink);
        InkCanvas.SetLeft(_draggingRectangle, pos.X - _rectangleDragOffset.X);
        InkCanvas.SetTop(_draggingRectangle, pos.Y - _rectangleDragOffset.Y);
        e.Handled = true;
    }

    private void DrawnRectangle_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggingRectangle is null || sender != _draggingRectangle) return;
        _draggingRectangle.ReleaseMouseCapture();
        _draggingRectangle = null;
        e.Handled = true;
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
        
        foreach (var rectangle in Ink.Children.OfType<System.Windows.Shapes.Rectangle>().ToList())
        {
            var bounds = new Rect(
                InkCanvas.GetLeft(rectangle), InkCanvas.GetTop(rectangle),
                rectangle.Width, rectangle.Height);
            if (bounds.Contains(pos))
                Ink.Children.Remove(rectangle);
        }

        foreach (var line in Ink.Children.OfType<System.Windows.Shapes.Line>().ToList())
        {
            var distance = DistanceToSegment(pos, new System.Windows.Point(line.X1, line.Y1), new System.Windows.Point(line.X2, line.Y2));
            if (distance <= radius)
                Ink.Children.Remove(line);
        }
    }

    private static double DistanceToSegment(System.Windows.Point p, System.Windows.Point a, System.Windows.Point b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lenSq = dx * dx + dy * dy;
        if (lenSq <= 0.0001)
            return (p - a).Length;

        var t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq;
        t = Math.Max(0, Math.Min(1, t));
        var closest = new System.Windows.Point(a.X + t * dx, a.Y + t * dy);
        return (p - closest).Length;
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
    
    private static class ToolCursors
    {
        private static System.Windows.Input.Cursor? _line;
        private static System.Windows.Input.Cursor? _arrow;
        private static System.Windows.Input.Cursor? _rectangle;
    
        public static System.Windows.Input.Cursor GetLine() => _line ??= BuildLine();
        public static System.Windows.Input.Cursor GetArrow() => _arrow ??= BuildArrow();
        public static System.Windows.Input.Cursor GetRectangle() => _rectangle ??= BuildRectangle();
    
        private static System.Windows.Input.Cursor BuildLine()
        {
            using var bmp = new System.Drawing.Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(230, 225, 40, 40), 2.6f);
                g.DrawLine(pen, 4, 28, 28, 4);
                g.FillEllipse(System.Drawing.Brushes.White, 25, 1, 6, 6);
                g.DrawEllipse(System.Drawing.Pens.DimGray, 25, 1, 6, 6);
            }
            return BuildFromBitmap(bmp, 4, 28);
        }
    
        private static System.Windows.Input.Cursor BuildArrow()
        {
            using var bmp = new System.Drawing.Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(230, 225, 40, 40), 2.2f);
                g.DrawLine(pen, 5, 26, 25, 6);
                g.FillPolygon(
                    new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(230, 225, 40, 40)),
                    new[]
                    {
                        new System.Drawing.Point(25, 6),
                        new System.Drawing.Point(18, 8),
                        new System.Drawing.Point(23, 13)
                    });
            }
            return BuildFromBitmap(bmp, 5, 26);
        }
    
        private static System.Windows.Input.Cursor BuildRectangle()
        {
            using var bmp = new System.Drawing.Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(230, 225, 40, 40), 2.2f);
                g.DrawRectangle(pen, 6, 8, 18, 14);
            }
            return BuildFromBitmap(bmp, 6, 22);
        }
    
        private static System.Windows.Input.Cursor BuildFromBitmap(System.Drawing.Bitmap bmp, int hotspotX, int hotspotY)
        {
            var hIcon = bmp.GetHicon();
            GetIconInfo(hIcon, out var info);
            DestroyIcon(hIcon);
    
            info.fIcon = false;
            info.xHotspot = hotspotX;
            info.yHotspot = hotspotY;
    
            var hCursor = CreateIconIndirect(ref info);
            DeleteObject(info.hbmColor);
            DeleteObject(info.hbmMask);
    
            return CursorInteropHelper.Create(new SafeFileHandle(hCursor, true));
        }
    
        [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref ICONINFO i);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out ICONINFO i);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    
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
