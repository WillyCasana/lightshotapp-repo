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
using SnapMark.src.Annotations;
using SnapMark.src.Core;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using AnnotationPen = SnapMark.src.Annotations.Pen;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfCursors = System.Windows.Input.Cursors;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace SnapMark.src.UI;

public partial class AnnotationWindow : Window
{
    private readonly AppSettings _settings;
    private readonly UndoManager _history = new();

    // Items removed during one eraser drag, recorded as a single undo step on mouse up.
    private readonly List<IUndoableAction> _eraseGesture = new();

    private string _currentTool = "Pen";
    private bool _textToolActive;
    private WpfTextBox? _activeTextBox;
    private TextBlock? _editingLabel;

    // Original screenshot, used as the source for pixelation.
    private readonly BitmapSource _screenshot;

    // Step (numbered marker) tool state
    private bool _stepToolActive;
    private FrameworkElement? _draggingStep;
    private System.Windows.Point _stepDragOffset;
    private System.Windows.Point _stepDragOrigin;

    // Pixelate tool state
    private bool _pixelateToolActive;
    private System.Windows.Point _pixelateStart;
    private System.Windows.Shapes.Rectangle? _pixelatePreview;

    private AnnotationStyle CurrentStyle => Toolbar.CurrentStyle;

    // Drag state for text labels
    private TextBlock? _draggingLabel;
    private System.Windows.Point _dragOffset;
    private System.Windows.Point _labelDragOrigin;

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
    private System.Windows.Point _rectangleDragOrigin;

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
        _screenshot = screenshot;
        InitializeComponent();
        CaptureImage.Source = screenshot;
        Ink.Width = screenshot.PixelWidth;
        Ink.Height = screenshot.PixelHeight;
        CaptureSurface.Width = screenshot.PixelWidth;
        CaptureSurface.Height = screenshot.PixelHeight;

        ApplyInkDrawingAttributes();
        Ink.StrokeCollected += (_, e) => RecordStrokeAdded(e.Stroke);
        Toolbar.ToolSelected += ToolbarOnToolSelected;
        Toolbar.StyleChanged += (_, _) => ApplyInkDrawingAttributes();
        _history.StateChanged += (_, _) => Toolbar.SetUndoRedoEnabled(_history.CanUndo, _history.CanRedo);
        Toolbar.SetUndoRedoEnabled(false, false);

        if (_settings.AutoCopyAfterCapture)
        {
            Loaded += (_, _) =>
            {
                if (TrySetClipboardImage(screenshot))
                    ShowToast("Copied to clipboard");
            };
        }
    }

    /// <summary>Applies the toolbar color/size to freehand ink (pen or highlighter).</summary>
    private void ApplyInkDrawingAttributes()
    {
        Annotation brush = _currentTool == "Highlighter"
            ? new Highlighter { Color = CurrentStyle.Color, Thickness = CurrentStyle.StrokeThickness }
            : new AnnotationPen { Color = CurrentStyle.Color, Thickness = CurrentStyle.StrokeThickness };
        Ink.DefaultDrawingAttributes = brush.CreateDrawingAttributes();
    }

    private void ToolbarOnToolSelected(object? sender, string action)
    {
        // One-shot actions must not deactivate the current tool.
        switch (action)
        {
            case "Undo":
                Undo();
                return;
            case "Redo":
                Redo();
                return;
            case "Save":
                QuickSave();
                return;
            case "SaveAs":
                SaveAs();
                return;
            case "Copy":
                CopyCapture();
                return;
        }

        DeactivateTextTool();
        DeactivateEraser();
        DeactivateArrowTool();
        DeactivateLineTool();
        DeactivateRectangleTool();
        DeactivateHandTool();
        DeactivateStepTool();
        DeactivatePixelateTool();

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
                ApplyInkDrawingAttributes();
                break;
            case "Step":
                _currentTool = "Step";
                ActivateStepTool();
                break;
            case "Pixelate":
                _currentTool = "Pixelate";
                ActivatePixelateTool();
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
                ApplyInkDrawingAttributes();
                break;
            case "Text":
                _currentTool = "Text";
                ActivateTextTool();
                break;
            case "Eraser":
                _currentTool = "Eraser";
                ActivateEraser();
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
            FontSize = CurrentStyle.FontSize,
            FontFamily = new WpfFontFamily("Segoe UI"),
            Foreground = new SolidColorBrush(CurrentStyle.Color),
            Background = new SolidColorBrush(WpfColor.FromArgb(40, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(WpfColor.FromArgb(180, 80, 160, 255)),
            BorderThickness = new Thickness(1),
            CaretBrush = new SolidColorBrush(CurrentStyle.Color),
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
        var fontSize = _activeTextBox.FontSize;
        var foreground = _activeTextBox.Foreground;
        var left = InkCanvas.GetLeft(_activeTextBox);
        var top = InkCanvas.GetTop(_activeTextBox);
        Ink.Children.Remove(_activeTextBox);
        _activeTextBox = null;

        if (_editingLabel is not null)
        {
            var editingLabel = _editingLabel;
            _editingLabel = null;

            editingLabel.Visibility = Visibility.Visible;

            if (string.IsNullOrWhiteSpace(text))
            {
                // Clearing a label's text deletes it.
                _history.Record(RemoveElement(editingLabel));
                return;
            }

            var oldText = editingLabel.Text;
            var oldLeft = InkCanvas.GetLeft(editingLabel);
            var oldTop = InkCanvas.GetTop(editingLabel);
            if (oldText == text && oldLeft == left && oldTop == top) return;

            void Apply(string t, double l, double tp)
            {
                editingLabel.Text = t;
                InkCanvas.SetLeft(editingLabel, l);
                InkCanvas.SetTop(editingLabel, tp);
            }

            Apply(text, left, top);
            _history.Record(() => Apply(oldText, oldLeft, oldTop), () => Apply(text, left, top));
            return;
        }

        if (string.IsNullOrWhiteSpace(text)) return;

        var label = new TextBlock
        {
            Text = text,
            FontSize = fontSize,
            FontFamily = new WpfFontFamily("Segoe UI"),
            Foreground = foreground,
            Background = WpfBrushes.Transparent,
        };

        InkCanvas.SetLeft(label, left);
        InkCanvas.SetTop(label, top);
        AttachLabelHandlers(label);
        Ink.Children.Add(label);
        RecordElementAdded(label);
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
            _labelDragOrigin = new System.Windows.Point(InkCanvas.GetLeft(label), InkCanvas.GetTop(label));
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
        RecordCanvasMove(_draggingLabel, _labelDragOrigin);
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
        RecordElementAdded(_previewArrow);
        _previewArrow = null;
    }

    private System.Windows.Shapes.Path BuildArrowPath(
        System.Windows.Point start, System.Windows.Point end)
    {
        var path = new System.Windows.Shapes.Path
        {
            Stroke = new SolidColorBrush(CurrentStyle.Color),
            StrokeThickness = CurrentStyle.StrokeThickness,
            Fill = new SolidColorBrush(CurrentStyle.Color),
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
        // Scale the head with the line width so thick arrows keep a visible head.
        var headLength = 10 + path.StrokeThickness * 2.4;
        var headWidth = 4 + path.StrokeThickness * 1.2;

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

        var arrow = _draggingArrow;
        var before = new ArrowPoints(_arrowOriginalStart, _arrowOriginalEnd);
        if (arrow.Tag is ArrowPoints after && after != before)
        {
            _history.Record(
                () => UpdateArrowGeometry(arrow, before.Start, before.End),
                () => UpdateArrowGeometry(arrow, after.Start, after.End));
        }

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
            Stroke = new SolidColorBrush(CurrentStyle.Color),
            StrokeThickness = CurrentStyle.StrokeThickness,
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
        RecordElementAdded(_previewLine);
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

        var line = _draggingLine;
        var (ox1, oy1, ox2, oy2) = (_lineDragX1, _lineDragY1, _lineDragX2, _lineDragY2);
        var (nx1, ny1, nx2, ny2) = (line.X1, line.Y1, line.X2, line.Y2);
        if (ox1 != nx1 || oy1 != ny1)
        {
            void Apply(double x1, double y1, double x2, double y2)
            {
                line.X1 = x1; line.Y1 = y1; line.X2 = x2; line.Y2 = y2;
            }

            _history.Record(() => Apply(ox1, oy1, ox2, oy2), () => Apply(nx1, ny1, nx2, ny2));
        }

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
            Stroke = new SolidColorBrush(CurrentStyle.Color),
            StrokeThickness = CurrentStyle.StrokeThickness,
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
        RecordElementAdded(_previewRectangle);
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
        _rectangleDragOrigin = new System.Windows.Point(InkCanvas.GetLeft(rectangle), InkCanvas.GetTop(rectangle));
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
        RecordCanvasMove(_draggingRectangle, _rectangleDragOrigin);
        _draggingRectangle = null;
        e.Handled = true;
    }

    // ── Step tool (numbered markers) ──────────────────────────────────────────

    private sealed record StepTag(int Number);

    private void ActivateStepTool()
    {
        if (_stepToolActive) return;
        _stepToolActive = true;
        Ink.EditingMode = InkCanvasEditingMode.None;
        Ink.Cursor = WpfCursors.Cross;
        Ink.MouseLeftButtonDown += Step_Place;
    }

    private void DeactivateStepTool()
    {
        if (!_stepToolActive) return;
        _stepToolActive = false;
        Ink.MouseLeftButtonDown -= Step_Place;
        Ink.Cursor = WpfCursors.Arrow;
    }

    private void Step_Place(object sender, MouseButtonEventArgs e)
    {
        // Next number = highest existing + 1, so erasing or undoing a marker never duplicates numbers.
        var next = Ink.Children.OfType<FrameworkElement>()
            .Select(el => el.Tag).OfType<StepTag>()
            .Select(t => t.Number).DefaultIfEmpty(0).Max() + 1;

        var marker = BuildStepMarker(next, e.GetPosition(Ink));
        Ink.Children.Add(marker);
        RecordElementAdded(marker);
        e.Handled = true;
    }

    private Border BuildStepMarker(int number, System.Windows.Point center)
    {
        var diameter = CurrentStyle.StepDiameter;
        var color = CurrentStyle.Color;

        // Dark text on light colors (yellow, white), white text otherwise.
        var luminance = (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255;
        var textBrush = luminance > 0.6 ? WpfBrushes.Black : WpfBrushes.White;

        var marker = new Border
        {
            Width = diameter,
            Height = diameter,
            CornerRadius = new CornerRadius(diameter / 2),
            Background = new SolidColorBrush(color),
            BorderBrush = WpfBrushes.White,
            BorderThickness = new Thickness(2),
            Cursor = WpfCursors.SizeAll,
            Tag = new StepTag(number),
            Child = new TextBlock
            {
                Text = number.ToString(),
                Foreground = textBrush,
                FontFamily = new WpfFontFamily("Segoe UI"),
                FontWeight = FontWeights.Bold,
                FontSize = diameter * 0.5,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
            },
        };

        InkCanvas.SetLeft(marker, center.X - diameter / 2);
        InkCanvas.SetTop(marker, center.Y - diameter / 2);
        marker.MouseLeftButtonDown += StepMarker_MouseDown;
        marker.MouseMove += StepMarker_MouseMove;
        marker.MouseLeftButtonUp += StepMarker_MouseUp;
        return marker;
    }

    private void StepMarker_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_currentTool != "Step" || sender is not FrameworkElement marker) return;

        _draggingStep = marker;
        _stepDragOrigin = new System.Windows.Point(InkCanvas.GetLeft(marker), InkCanvas.GetTop(marker));
        var pos = e.GetPosition(Ink);
        _stepDragOffset = new System.Windows.Point(pos.X - _stepDragOrigin.X, pos.Y - _stepDragOrigin.Y);
        marker.CaptureMouse();
        e.Handled = true; // don't place a new marker
    }

    private void StepMarker_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_draggingStep is null || sender != _draggingStep) return;
        if (e.LeftButton != MouseButtonState.Pressed) return;

        var pos = e.GetPosition(Ink);
        InkCanvas.SetLeft(_draggingStep, pos.X - _stepDragOffset.X);
        InkCanvas.SetTop(_draggingStep, pos.Y - _stepDragOffset.Y);
        e.Handled = true;
    }

    private void StepMarker_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggingStep is null || sender != _draggingStep) return;
        _draggingStep.ReleaseMouseCapture();
        RecordCanvasMove(_draggingStep, _stepDragOrigin);
        _draggingStep = null;
        e.Handled = true;
    }

    // ── Pixelate tool (redaction) ─────────────────────────────────────────────

    private sealed record PixelateTag;

    private void ActivatePixelateTool()
    {
        if (_pixelateToolActive) return;
        _pixelateToolActive = true;
        Ink.EditingMode = InkCanvasEditingMode.None;
        Ink.Cursor = WpfCursors.Cross;
        Ink.MouseLeftButtonDown += Pixelate_MouseDown;
        Ink.MouseMove += Pixelate_MouseMove;
        Ink.MouseLeftButtonUp += Pixelate_MouseUp;
    }

    private void DeactivatePixelateTool()
    {
        if (!_pixelateToolActive) return;
        _pixelateToolActive = false;
        Ink.MouseLeftButtonDown -= Pixelate_MouseDown;
        Ink.MouseMove -= Pixelate_MouseMove;
        Ink.MouseLeftButtonUp -= Pixelate_MouseUp;
        Ink.Cursor = WpfCursors.Arrow;
        if (_pixelatePreview is not null)
        {
            Ink.Children.Remove(_pixelatePreview);
            _pixelatePreview = null;
        }
    }

    private void Pixelate_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _pixelateStart = e.GetPosition(Ink);
        _pixelatePreview = new System.Windows.Shapes.Rectangle
        {
            Stroke = WpfBrushes.DimGray,
            StrokeThickness = 1,
            StrokeDashArray = [4, 3],
            Fill = new SolidColorBrush(WpfColor.FromArgb(40, 128, 128, 128)),
        };
        UpdateRectangleGeometry(_pixelatePreview, _pixelateStart, _pixelateStart);
        Ink.Children.Add(_pixelatePreview);
        Mouse.Capture(Ink);
        e.Handled = true;
    }

    private void Pixelate_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_pixelatePreview is null || e.LeftButton != MouseButtonState.Pressed) return;
        UpdateRectangleGeometry(_pixelatePreview, _pixelateStart, e.GetPosition(Ink));
    }

    private void Pixelate_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_pixelatePreview is null) return;
        Ink.Children.Remove(_pixelatePreview);
        _pixelatePreview = null;
        Mouse.Capture(null);

        // Canvas units equal screenshot pixels (the screenshot is 96 DPI and drawn unscaled).
        var end = e.GetPosition(Ink);
        var left = (int)Math.Floor(Math.Clamp(Math.Min(_pixelateStart.X, end.X), 0, _screenshot.PixelWidth));
        var top = (int)Math.Floor(Math.Clamp(Math.Min(_pixelateStart.Y, end.Y), 0, _screenshot.PixelHeight));
        var right = (int)Math.Ceiling(Math.Clamp(Math.Max(_pixelateStart.X, end.X), 0, _screenshot.PixelWidth));
        var bottom = (int)Math.Ceiling(Math.Clamp(Math.Max(_pixelateStart.Y, end.Y), 0, _screenshot.PixelHeight));
        if (right - left < 3 || bottom - top < 3) return;

        var region = new Int32Rect(left, top, right - left, bottom - top);
        var image = new System.Windows.Controls.Image
        {
            Source = PixelateRegion(_screenshot, region, CurrentStyle.PixelBlockSize),
            Width = region.Width,
            Height = region.Height,
            Stretch = Stretch.Fill,
            Tag = new PixelateTag(),
        };
        InkCanvas.SetLeft(image, left);
        InkCanvas.SetTop(image, top);

        // Insert at the bottom so existing arrows/text stay visible above the redaction.
        Ink.Children.Insert(0, image);
        _history.Record(() => Ink.Children.Remove(image), () => Ink.Children.Insert(0, image));
    }

    /// <summary>
    /// Returns an opaque copy of <paramref name="region"/> where each block of pixels is replaced by
    /// its average color. The original pixels are not recoverable from the result.
    /// </summary>
    private static BitmapSource PixelateRegion(BitmapSource source, Int32Rect region, int block)
    {
        var converted = new FormatConvertedBitmap(new CroppedBitmap(source, region), PixelFormats.Bgra32, null, 0);
        int w = region.Width, h = region.Height, stride = w * 4;
        var pixels = new byte[stride * h];
        converted.CopyPixels(pixels, stride, 0);

        var output = new byte[pixels.Length];
        for (var by = 0; by < h; by += block)
        {
            for (var bx = 0; bx < w; bx += block)
            {
                int bw = Math.Min(block, w - bx), bh = Math.Min(block, h - by);
                long b = 0, g = 0, r = 0;
                for (var y = by; y < by + bh; y++)
                {
                    for (var x = bx; x < bx + bw; x++)
                    {
                        var i = y * stride + x * 4;
                        b += pixels[i];
                        g += pixels[i + 1];
                        r += pixels[i + 2];
                    }
                }

                var count = bw * bh;
                byte ab = (byte)(b / count), ag = (byte)(g / count), ar = (byte)(r / count);
                for (var y = by; y < by + bh; y++)
                {
                    for (var x = bx; x < bx + bw; x++)
                    {
                        var i = y * stride + x * 4;
                        output[i] = ab;
                        output[i + 1] = ag;
                        output[i + 2] = ar;
                        output[i + 3] = 255; // fully opaque so nothing underneath shows through
                    }
                }
            }
        }

        var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, output, stride);
        result.Freeze();
        return result;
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
        FlushEraseGesture();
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
        FlushEraseGesture();
    }

    /// <summary>Records everything erased during the current drag as one undo step.</summary>
    private void FlushEraseGesture()
    {
        if (_eraseGesture.Count == 0) return;
        _history.Record(new CompositeAction(_eraseGesture.ToList()));
        _eraseGesture.Clear();
    }

    private void EraseAt(System.Windows.Point pos)
    {
        const double radius = 10;

        foreach (var stroke in Ink.Strokes.HitTest(pos, radius).ToList())
            _eraseGesture.Add(RemoveStroke(stroke));

        foreach (var label in Ink.Children.OfType<TextBlock>().ToList())
        {
            var bounds = new Rect(
                InkCanvas.GetLeft(label), InkCanvas.GetTop(label),
                label.ActualWidth, label.ActualHeight);
            if (bounds.Contains(pos))
                _eraseGesture.Add(RemoveElement(label));
        }

        // Erase arrow paths — use WPF geometry hit-test for accuracy
        var hitPen = new System.Windows.Media.Pen(WpfBrushes.Black, radius * 2);
        foreach (var arrow in Ink.Children.OfType<System.Windows.Shapes.Path>().ToList())
        {
            if (arrow.Data is not null &&
                (arrow.Data.FillContains(pos) || arrow.Data.StrokeContains(hitPen, pos)))
            {
                _eraseGesture.Add(RemoveElement(arrow));
            }
        }
        
        foreach (var rectangle in Ink.Children.OfType<System.Windows.Shapes.Rectangle>().ToList())
        {
            var bounds = new Rect(
                InkCanvas.GetLeft(rectangle), InkCanvas.GetTop(rectangle),
                rectangle.Width, rectangle.Height);
            if (bounds.Contains(pos))
                _eraseGesture.Add(RemoveElement(rectangle));
        }

        foreach (var line in Ink.Children.OfType<System.Windows.Shapes.Line>().ToList())
        {
            var distance = DistanceToSegment(pos, new System.Windows.Point(line.X1, line.Y1), new System.Windows.Point(line.X2, line.Y2));
            if (distance <= radius)
                _eraseGesture.Add(RemoveElement(line));
        }

        // Step markers and pixelated regions
        foreach (var element in Ink.Children.OfType<FrameworkElement>()
                     .Where(el => el.Tag is StepTag or PixelateTag).ToList())
        {
            var bounds = new Rect(
                InkCanvas.GetLeft(element), InkCanvas.GetTop(element),
                element.ActualWidth, element.ActualHeight);
            if (bounds.Contains(pos))
                _eraseGesture.Add(RemoveElement(element));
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

    // ── Undo / redo ──────────────────────────────────────────────────────────

    private void Undo()
    {
        if (IsGestureInProgress()) return;
        CommitActiveTextBox();
        _history.Undo();
    }

    private void Redo()
    {
        if (IsGestureInProgress()) return;
        CommitActiveTextBox();
        _history.Redo();
    }

    // Undoing mid-drag would leave the dragged/preview element in an inconsistent state.
    private bool IsGestureInProgress() =>
        _draggingLabel is not null || _draggingArrow is not null || _draggingLine is not null ||
        _draggingRectangle is not null || _previewArrow is not null || _previewLine is not null ||
        _previewRectangle is not null || _eraserDragging || _draggingStep is not null ||
        _pixelatePreview is not null;

    private void RecordStrokeAdded(Stroke stroke) =>
        _history.Record(() => Ink.Strokes.Remove(stroke), () => Ink.Strokes.Add(stroke));

    /// <summary>Records that <paramref name="element"/> was just added to the canvas.</summary>
    private void RecordElementAdded(UIElement element) =>
        _history.Record(() => Ink.Children.Remove(element), () => Ink.Children.Add(element));

    /// <summary>Removes an element and returns the action that restores it at its original z-order.</summary>
    private IUndoableAction RemoveElement(UIElement element)
    {
        var index = Ink.Children.IndexOf(element);
        Ink.Children.Remove(element);
        return new DelegateAction(
            () => Ink.Children.Insert(Math.Clamp(index, 0, Ink.Children.Count), element),
            () => Ink.Children.Remove(element));
    }

    private IUndoableAction RemoveStroke(Stroke stroke)
    {
        Ink.Strokes.Remove(stroke);
        return new DelegateAction(() => Ink.Strokes.Add(stroke), () => Ink.Strokes.Remove(stroke));
    }

    /// <summary>Records a move of a canvas-positioned element (label, rectangle) if it actually moved.</summary>
    private void RecordCanvasMove(UIElement element, System.Windows.Point from)
    {
        var to = new System.Windows.Point(InkCanvas.GetLeft(element), InkCanvas.GetTop(element));
        if (to == from) return;

        void MoveTo(System.Windows.Point p)
        {
            InkCanvas.SetLeft(element, p.X);
            InkCanvas.SetTop(element, p.Y);
        }

        _history.Record(() => MoveTo(from), () => MoveTo(to));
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

    // ── Save / copy ──────────────────────────────────────────────────────────

    /// <summary>Saves a PNG to the default folder with a timestamped name, without a dialog.</summary>
    private void QuickSave()
    {
        CommitActiveTextBox();
        try
        {
            var folder = _settings.DefaultSaveDirectory;
            Directory.CreateDirectory(folder);
            var path = GetUniquePath(folder, $"{CaptureFileNaming.Prefix}{DateTime.Now:yyyyMMdd_HHmmss}", ".png");
            WriteImage(path, RenderCapture());
            ShowToast($"Saved {Path.GetFileName(path)}");
        }
        catch (Exception ex)
        {
            ShowToast($"Save failed: {ex.Message}", isError: true);
        }
    }

    /// <summary>Asks for a file name and format, then saves.</summary>
    private void SaveAs()
    {
        CommitActiveTextBox();
        var folder = _settings.DefaultSaveDirectory;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            InitialDirectory = Directory.Exists(folder) ? folder : null,
            FileName = $"{CaptureFileNaming.Prefix}{DateTime.Now:yyyyMMdd_HHmmss}",
            Filter = "PNG|*.png|JPEG|*.jpg|BMP|*.bmp"
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            WriteImage(dialog.FileName, RenderCapture());
            ShowToast($"Saved {Path.GetFileName(dialog.FileName)}");
        }
        catch (Exception ex)
        {
            ShowToast($"Save failed: {ex.Message}", isError: true);
        }
    }

    private void CopyCapture()
    {
        CommitActiveTextBox();
        if (TrySetClipboardImage(RenderCapture()))
            ShowToast("Copied to clipboard");
    }

    private static void WriteImage(string path, BitmapSource image)
    {
        BitmapEncoder encoder = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => new JpegBitmapEncoder { QualityLevel = 92 },
            ".bmp" => new BmpBitmapEncoder(),
            _ => new PngBitmapEncoder()
        };
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static string GetUniquePath(string folder, string baseName, string extension)
    {
        var path = Path.Combine(folder, baseName + extension);
        for (var i = 2; File.Exists(path); i++)
            path = Path.Combine(folder, $"{baseName}_{i}{extension}");
        return path;
    }

    /// <summary>
    /// Sets the clipboard image, retrying briefly because another app may hold the clipboard open.
    /// </summary>
    private bool TrySetClipboardImage(BitmapSource image)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                System.Windows.Clipboard.SetImage(image);
                return true;
            }
            catch (COMException) when (attempt < 4)
            {
                Thread.Sleep(50);
            }
            catch (Exception ex)
            {
                ShowToast($"Copy failed: {ex.Message}", isError: true);
                return false;
            }
        }
    }

    /// <summary>Shows a short, non-blocking message over the image.</summary>
    private void ShowToast(string message, bool isError = false)
    {
        ToastText.Text = message;
        Toast.Background = new SolidColorBrush(isError
            ? WpfColor.FromArgb(235, 198, 40, 40)
            : WpfColor.FromArgb(235, 32, 32, 32));

        var fade = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(150)));
        fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(isError ? 3500 : 1800)));
        fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(isError ? 3900 : 2200)));
        Toast.BeginAnimation(OpacityProperty, fade);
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
        else if (_activeTextBox is not null && e.Key is Key.Z or Key.Y or Key.C)
        {
            // Let the text box keep its own Ctrl+Z / Ctrl+Y / Ctrl+C while typing.
        }
        else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            // Ctrl+Shift+Z is the common alternative redo shortcut.
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) Redo();
            else Undo();
            e.Handled = true;
        }
        else if (e.Key == Key.Y && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            Redo();
            e.Handled = true;
        }
        else if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            // Ctrl+S saves instantly; Ctrl+Shift+S asks where to save.
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) SaveAs();
            else QuickSave();
            e.Handled = true;
        }
        else if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            // Ctrl+C (Ctrl+Shift+C kept for compatibility).
            CopyCapture();
            e.Handled = true;
        }
        else if (_activeTextBox is null && Keyboard.Modifiers == ModifierKeys.None && !IsGestureInProgress())
        {
            // Single-letter tool shortcuts (P, H, A, L, R, T, N, B, E, V).
            var key = e.Key.ToString();
            var tool = AnnotationToolbar.ToolShortcuts.FirstOrDefault(kv => kv.Value == key).Key;
            if (tool is not null)
            {
                Toolbar.SelectTool(tool);
                e.Handled = true;
            }
        }
    }

}
