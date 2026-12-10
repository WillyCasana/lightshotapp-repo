using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Shapes;
using SnapMark.src.Annotations;
using WpfBrush = System.Windows.Media.Brush;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using WpfButton = System.Windows.Controls.Button;
using WpfColor = System.Windows.Media.Color;
using WpfGeometry = System.Windows.Media.Geometry;
using WpfPenLineCap = System.Windows.Media.PenLineCap;
using WpfPenLineJoin = System.Windows.Media.PenLineJoin;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace SnapMark.src.UI;

/// <summary>
/// Editor command bar: icon tools grouped as navigation | annotation | history, with Save (split) and
/// Copy on the right, plus a row of properties for the selected tool. When the window is too narrow
/// for one line, lower-priority commands move into the "More" menu instead of wrapping.
/// Every command is raised through <see cref="ToolSelected"/> exactly as the old text buttons did.
/// </summary>
public partial class AnnotationToolbar : System.Windows.Controls.UserControl
{
    private static readonly (string Name, WpfColor Color)[] Palette =
    [
        ("Red",    WpfColor.FromRgb(229, 57, 53)),
        ("Orange", WpfColor.FromRgb(251, 140, 0)),
        ("Yellow", WpfColor.FromRgb(253, 216, 53)),
        ("Green",  WpfColor.FromRgb(67, 160, 71)),
        ("Blue",   WpfColor.FromRgb(30, 136, 229)),
        ("Purple", WpfColor.FromRgb(142, 36, 170)),
        ("Black",  WpfColor.FromRgb(33, 33, 33)),
        ("White",  WpfColor.FromRgb(255, 255, 255)),
    ];

    /// <summary>Tool tag → single-key shortcut (handled by the editor window).</summary>
    private static readonly Dictionary<string, string> Shortcuts = new()
    {
        ["Hand"] = "V", ["Pen"] = "P", ["Highlighter"] = "H", ["Arrow"] = "A", ["Line"] = "L",
        ["Rectangle"] = "R", ["Text"] = "T", ["Step"] = "N", ["Pixelate"] = "B", ["Eraser"] = "E",
    };

    /// <summary>A toolbar command. Group drives separators in the bar and in the overflow menu.</summary>
    private sealed record Command(string Tag, string Name, string Group, string Icon, string Gesture, string Description);

    // 24×24 outline icons, drawn with the button's foreground.
    private static class Icons
    {
        public const string Hand = "M8 13V5.5a1.5 1.5 0 0 1 3 0V11 M11 10.5V4a1.5 1.5 0 0 1 3 0v6.5 M14 10.5V5.5a1.5 1.5 0 0 1 3 0V11 M17 8.5a1.5 1.5 0 0 1 3 0V14a7 7 0 0 1 -7 7h-1.2a7 7 0 0 1 -5.4-2.6L3.3 14.6a1.6 1.6 0 0 1 2.4 -2.1L8 15";
        public const string Pen = "M12 20h9 M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z";
        public const string Highlighter = "M9 11l-6 6v3h9l3-3 M22 12l-4.6 4.6a2 2 0 0 1 -2.8 0l-5.2-5.2a2 2 0 0 1 0 -2.8L14 4";
        public const string Arrow = "M5 19L19 5 M9 5h10v10";
        public const string Line = "M5 19L19 5";
        public const string Rectangle = "M5 5h14a1 1 0 0 1 1 1v12a1 1 0 0 1 -1 1H5a1 1 0 0 1 -1 -1V6a1 1 0 0 1 1 -1z";
        public const string Text = "M5 7V4h14v3 M12 4v16 M9 20h6";
        public const string Step = "M3 12a9 9 0 1 0 18 0a9 9 0 1 0 -18 0z M10 9.5L12.5 7.5v9";
        public const string Pixelate = "M4 4h16v16H4z M4 9.33h16 M4 14.67h16 M9.33 4v16 M14.67 4v16";
        public const string Eraser = "M7 20H20 M4.7 14.3l9.6-9.6a1.5 1.5 0 0 1 2.1 0l3.9 3.9a1.5 1.5 0 0 1 0 2.1L12 19H9.4z M9.5 9.5l5 5";
        public const string Undo = "M9 14L4 9l5-5 M4 9h10.5a5.5 5.5 0 0 1 0 11H11";
        public const string Redo = "M15 14l5-5-5-5 M20 9H9.5a5.5 5.5 0 0 0 0 11H13";
        public const string Save = "M5 3h11l5 5v11a2 2 0 0 1 -2 2H5a2 2 0 0 1 -2 -2V5a2 2 0 0 1 2 -2z M7 3v5h8V3 M7 21v-7h10v7";
        public const string SaveAs = "M5 3h11l5 5v4 M12 21H5a2 2 0 0 1 -2 -2V5a2 2 0 0 1 2 -2 M7 3v5h8V3 M7 21v-7h5 M15 21l1-3 4.5-4.5a1.4 1.4 0 0 1 2 2L18 20z";
        public const string Copy = "M10 8h9a2 2 0 0 1 2 2v9a2 2 0 0 1 -2 2h-9a2 2 0 0 1 -2 -2v-9a2 2 0 0 1 2 -2z M4 16a2 2 0 0 1 -2 -2V5a2 2 0 0 1 2 -2h9a2 2 0 0 1 2 2";
        public const string More = "M5 12h0.01 M12 12h0.01 M19 12h0.01";
        public const string Chevron = "M6 9l6 6 6-6";
    }

    private static readonly Command[] Commands =
    [
        new("Hand",        "Hand",        "Navigate", Icons.Hand,        "V",            "Drag to pan the screenshot"),
        new("Pen",         "Pen",         "Annotate", Icons.Pen,         "P",            "Freehand drawing"),
        new("Highlighter", "Highlighter", "Annotate", Icons.Highlighter, "H",            "Translucent marker"),
        new("Arrow",       "Arrow",       "Annotate", Icons.Arrow,       "A",            "Drag to draw an arrow"),
        new("Line",        "Line",        "Annotate", Icons.Line,        "L",            "Drag to draw a straight line"),
        new("Rectangle",   "Rectangle",   "Annotate", Icons.Rectangle,   "R",            "Drag to draw a rectangle"),
        new("Text",        "Text",        "Annotate", Icons.Text,        "T",            "Click to add text"),
        new("Step",        "Step",        "Annotate", Icons.Step,        "N",            "Numbered step marker"),
        new("Pixelate",    "Pixelate",    "Annotate", Icons.Pixelate,    "B",            "Pixelate / redact a region"),
        new("Eraser",      "Eraser",      "Annotate", Icons.Eraser,      "E",            "Click or drag over annotations to remove them"),
        new("Undo",        "Undo",        "History",  Icons.Undo,        "Ctrl+Z",       "Undo the last change"),
        new("Redo",        "Redo",        "History",  Icons.Redo,        "Ctrl+Y",       "Redo (also Ctrl+Shift+Z)"),
        new("Save",        "Save",        "Output",   Icons.Save,        "Ctrl+S",       "Save PNG to the default folder"),
        new("SaveAs",      "Save As…",    "Output",   Icons.SaveAs,      "Ctrl+Shift+S", "Choose file name and format"),
        new("Copy",        "Copy",        "Output",   Icons.Copy,        "Ctrl+C",       "Copy to clipboard"),
    ];

    /// <summary>
    /// What the properties row shows per tool. Only settings the editor actually reads are listed:
    /// color and the shared S/M/L size (stroke width, font size, marker diameter or pixel block size).
    /// </summary>
    private static readonly Dictionary<string, (bool Color, string? Size)> ToolProperties = new()
    {
        ["Hand"] = (false, null),
        ["Pen"] = (true, "Width"),
        ["Highlighter"] = (true, "Width"),
        ["Arrow"] = (true, "Width"),
        ["Line"] = (true, "Width"),
        ["Rectangle"] = (true, "Width"),
        ["Text"] = (true, "Font size"),
        ["Step"] = (true, "Marker size"),
        ["Pixelate"] = (false, "Block size"),
        ["Eraser"] = (false, null),
    };

    /// <summary>
    /// Order in which entries leave the bar as it narrows. "CopyLabel" makes Copy icon-only.
    /// Copy itself never overflows. Visible commands keep their logical order.
    /// </summary>
    private static readonly string[] OverflowOrder =
    [
        "Hand", "Line", "Highlighter", "Pixelate", "Eraser", "Step", "Redo", "CopyLabel", "Save",
        "Undo", "Text", "Pen", "Rectangle", "Arrow",
    ];

    private readonly Dictionary<string, ButtonBase> _buttons = [];
    private readonly List<ToggleButton> _swatches = [];
    private readonly HashSet<string> _overflowed = [];
    private readonly WpfBrush _moreActiveBackground = new WpfSolidColorBrush(WpfColor.FromRgb(219, 234, 254));
    private readonly WpfBrush _moreActiveBorder = new WpfSolidColorBrush(WpfColor.FromRgb(91, 147, 240));
    private Border _navSeparator = null!;
    private Border _historySeparator = null!;
    private WpfButton _saveMenuButton = null!;
    private WpfButton _moreButton = null!;
    private TextBlock _copyLabel = null!;
    private string _activeTool = "Pen";

    public event EventHandler<string>? ToolSelected;

    /// <summary>Raised when the color or size changes.</summary>
    public event EventHandler? StyleChanged;

    /// <summary>The style new annotations are created with (shared by all tools).</summary>
    public AnnotationStyle CurrentStyle { get; } = new() { Color = Palette[0].Color };

    public AnnotationToolbar()
    {
        InitializeComponent();
        BuildBar();
        BuildPalette();
        ApplyToolSelection(_activeTool);
        ApplyStyleSelection();

        BarGrid.SizeChanged += (_, _) => UpdateOverflow();
        PropertiesRow.SizeChanged += (_, _) => FitProperties();
    }

    public static IReadOnlyDictionary<string, string> ToolShortcuts => Shortcuts;

    /// <summary>Selects a tool or runs a command as if its button had been clicked (also used by shortcuts).</summary>
    public void SelectTool(string tag)
    {
        if (IsPersistentTool(tag))
            ApplyToolSelection(tag);
        ToolSelected?.Invoke(this, tag);
    }

    public void SetUndoRedoEnabled(bool canUndo, bool canRedo)
    {
        _buttons["Undo"].IsEnabled = canUndo;
        _buttons["Redo"].IsEnabled = canRedo;
    }

    // ── Command bar ──────────────────────────────────────────────────────────

    private void BuildBar()
    {
        foreach (var command in Commands.Where(c => c.Group != "Output"))
        {
            if (command.Tag == "Pen") LeftPanel.Children.Add(_navSeparator = MakeSeparator());
            if (command.Tag == "Undo") LeftPanel.Children.Add(_historySeparator = MakeSeparator());

            var button = IsPersistentTool(command.Tag) ? (ButtonBase)new ToggleButton() : new WpfButton();
            button.Style = (Style)FindResource(button is ToggleButton ? "ToolButton" : "BarButton");
            button.Content = MakeIcon(command.Icon);
            Describe(button, command);
            button.Click += (_, _) => SelectTool(command.Tag);
            _buttons[command.Tag] = button;
            LeftPanel.Children.Add(button);
        }

        // Save split button: main part saves, chevron opens Save As…
        var save = Commands.First(c => c.Tag == "Save");
        var saveButton = new WpfButton { Style = (Style)FindResource("BarButton"), Content = MakeIcon(save.Icon) };
        Describe(saveButton, save);
        saveButton.Click += (_, _) => SelectTool("Save");
        _buttons["Save"] = saveButton;

        _saveMenuButton = new WpfButton
        {
            Style = (Style)FindResource("BarButton"),
            Width = 16,
            Margin = new Thickness(-1, 0, 1, 0),
            Content = MakeIcon(Icons.Chevron, 12),
            ToolTip = "More save options",
        };
        AutomationProperties.SetName(_saveMenuButton, "More save options");
        AutomationProperties.SetAutomationId(_saveMenuButton, "Command_SaveOptions");
        _saveMenuButton.Click += (_, _) => OpenMenu(_saveMenuButton, [Commands.First(c => c.Tag == "SaveAs")]);

        var copy = Commands.First(c => c.Tag == "Copy");
        _copyLabel = new TextBlock { Text = "Copy", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
        var copyContent = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        copyContent.Children.Add(MakeIcon(copy.Icon, 17));
        copyContent.Children.Add(_copyLabel);
        var copyButton = new WpfButton { Style = (Style)FindResource("PrimaryButton"), Content = copyContent };
        Describe(copyButton, copy);
        copyButton.Click += (_, _) => SelectTool("Copy");
        _buttons["Copy"] = copyButton;

        _moreButton = new WpfButton
        {
            Style = (Style)FindResource("BarButton"),
            Margin = new Thickness(4, 0, 0, 0),
            Content = MakeIcon(Icons.More),
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetName(_moreButton, "More tools");
        AutomationProperties.SetAutomationId(_moreButton, "Command_More");
        _moreButton.Click += (_, _) =>
            OpenMenu(_moreButton, Commands.Where(c => _overflowed.Contains(c.Tag) || (c.Tag == "SaveAs" && _overflowed.Contains("Save"))));

        RightPanel.Children.Add(saveButton);
        RightPanel.Children.Add(_saveMenuButton);
        RightPanel.Children.Add(copyButton);
        RightPanel.Children.Add(_moreButton);
    }

    private static void Describe(ButtonBase button, Command command)
    {
        button.ToolTip = $"{command.Name} ({command.Gesture})\n{command.Description}";
        AutomationProperties.SetName(button, command.Name);
        AutomationProperties.SetAcceleratorKey(button, command.Gesture);
        AutomationProperties.SetHelpText(button, command.Description);
        AutomationProperties.SetAutomationId(button, (IsPersistentTool(command.Tag) ? "Tool_" : "Command_") + command.Tag);
    }

    private Border MakeSeparator() => new() { Style = (Style)FindResource("GroupSeparator") };

    /// <summary>An outline icon whose stroke follows the foreground of the control it sits in.</summary>
    private static FrameworkElement MakeIcon(string data, double size = 18)
    {
        var path = new Path
        {
            Data = WpfGeometry.Parse(data),
            StrokeThickness = 1.9,
            StrokeStartLineCap = WpfPenLineCap.Round,
            StrokeEndLineCap = WpfPenLineCap.Round,
            StrokeLineJoin = WpfPenLineJoin.Round,
        };
        if (data == Icons.More) path.StrokeThickness = 3.2;
        path.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(System.Windows.Controls.Control.Foreground))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(System.Windows.Controls.Control), 1),
        });

        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(path);
        return new Viewbox { Width = size, Height = size, Child = canvas };
    }

    private void OpenMenu(FrameworkElement target, IEnumerable<Command> commands)
    {
        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
        string? group = null;
        foreach (var command in commands)
        {
            if (group is not null && group != command.Group) menu.Items.Add(new Separator());
            group = command.Group;

            var item = new MenuItem
            {
                Header = command.Name,
                InputGestureText = command.Gesture,
                Icon = MakeIcon(command.Icon, 16),
                IsChecked = command.Tag == _activeTool,
                IsEnabled = !_buttons.TryGetValue(command.Tag, out var button) || button.IsEnabled,
                ToolTip = command.Description,
            };
            AutomationProperties.SetName(item, command.Name);
            var tag = command.Tag;
            item.Click += (_, _) => SelectTool(tag);
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    // ── Responsive overflow ──────────────────────────────────────────────────

    /// <summary>
    /// Moves commands into the More menu (in <see cref="OverflowOrder"/>) until the bar fits on one line,
    /// using the measured width of the actual controls.
    /// </summary>
    private void UpdateOverflow()
    {
        var available = BarGrid.ActualWidth;
        if (available <= 0) return;

        for (var count = 0; count <= OverflowOrder.Length; count++)
        {
            ApplyOverflow(count);
            if (MeasuredBarWidth() <= available) break;
        }

        UpdateMoreIndicator();
    }

    private void ApplyOverflow(int count)
    {
        _overflowed.Clear();
        foreach (var tag in OverflowOrder.Take(count)) _overflowed.Add(tag);

        foreach (var (tag, button) in _buttons)
            button.Visibility = _overflowed.Contains(tag) ? Visibility.Collapsed : Visibility.Visible;
        _saveMenuButton.Visibility = _buttons["Save"].Visibility;
        _copyLabel.Visibility = _overflowed.Contains("CopyLabel") ? Visibility.Collapsed : Visibility.Visible;
        _moreButton.Visibility = _overflowed.Any(t => t != "CopyLabel") ? Visibility.Visible : Visibility.Collapsed;

        bool AnyVisible(string group) =>
            Commands.Any(c => c.Group == group && _buttons.ContainsKey(c.Tag) && !_overflowed.Contains(c.Tag));
        _navSeparator.Visibility = AnyVisible("Navigate") && AnyVisible("Annotate") ? Visibility.Visible : Visibility.Collapsed;
        _historySeparator.Visibility = AnyVisible("History") && (AnyVisible("Annotate") || AnyVisible("Navigate"))
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private double MeasuredBarWidth()
    {
        var infinite = new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity);
        LeftPanel.Measure(infinite);
        RightPanel.Measure(infinite);
        return LeftPanel.DesiredSize.Width + RightPanel.DesiredSize.Width;
    }

    /// <summary>Highlights More while the active tool is only reachable through it.</summary>
    private void UpdateMoreIndicator()
    {
        var hidden = _overflowed.Contains(_activeTool);
        _moreButton.Background = hidden ? _moreActiveBackground : System.Windows.Media.Brushes.Transparent;
        _moreButton.BorderBrush = hidden ? _moreActiveBorder : System.Windows.Media.Brushes.Transparent;
        _moreButton.ToolTip = hidden ? $"More tools ({_activeTool} selected)" : "More tools";
        AutomationProperties.SetHelpText(_moreButton, hidden ? $"{_activeTool} is selected" : string.Empty);
    }

    // ── Style (color + size) ─────────────────────────────────────────────────

    private void BuildPalette()
    {
        foreach (var (name, color) in Palette)
        {
            var swatch = new ToggleButton
            {
                Style = (Style)FindResource("SwatchButton"),
                Background = new WpfSolidColorBrush(color),
                ToolTip = name,
                Tag = color,
            };
            AutomationProperties.SetName(swatch, name);
            swatch.Click += Swatch_Click;
            _swatches.Add(swatch);
            PalettePanel.Children.Add(swatch);
        }
    }

    private void Swatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { Tag: WpfColor color }) return;
        CurrentStyle.Color = color;
        ApplyStyleSelection();
        StyleChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Size_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { Tag: string tag } || !Enum.TryParse<StrokeSize>(tag, out var size)) return;
        CurrentStyle.Size = size;
        ApplyStyleSelection();
        StyleChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyStyleSelection()
    {
        foreach (var swatch in _swatches)
            swatch.IsChecked = swatch.Tag is WpfColor c && c == CurrentStyle.Color;

        foreach (var button in new[] { SizeSmallButton, SizeMediumButton, SizeLargeButton })
            button.IsChecked = button.Tag is string t && t == CurrentStyle.Size.ToString();
    }

    // ── Tool selection and its properties ────────────────────────────────────

    private static bool IsPersistentTool(string tag) => Shortcuts.ContainsKey(tag);

    private void ApplyToolSelection(string selectedTag)
    {
        _activeTool = selectedTag;
        foreach (var (tag, button) in _buttons)
        {
            if (button is ToggleButton toggle)
                toggle.IsChecked = tag == selectedTag;
        }

        UpdateProperties();
        UpdateMoreIndicator();
    }

    private void UpdateProperties()
    {
        var command = Commands.First(c => c.Tag == _activeTool);
        var (showColor, sizeName) = ToolProperties[_activeTool];

        ToolNameText.Text = command.Name;
        ColorGroup.Visibility = showColor ? Visibility.Visible : Visibility.Collapsed;
        SizeGroup.Visibility = sizeName is null ? Visibility.Collapsed : Visibility.Visible;
        PropertiesSeparator.Visibility = showColor && sizeName is not null ? Visibility.Visible : Visibility.Collapsed;
        HintText.Text = !showColor && sizeName is null ? command.Description : string.Empty;
        HintText.Visibility = HintText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (sizeName is not null)
        {
            SizeLabel.Text = sizeName;
            foreach (var (button, size) in new[] { (SizeSmallButton, "Small"), (SizeMediumButton, "Medium"), (SizeLargeButton, "Large") })
            {
                var label = $"{size} {sizeName.ToLowerInvariant()}";
                button.ToolTip = label;
                AutomationProperties.SetName(button, label);
            }
        }

        FitProperties();
    }

    /// <summary>Drops the row's text labels (tool name first) when the window is too narrow, never the controls.</summary>
    private void FitProperties()
    {
        var available = PropertiesRow.ActualWidth;
        ToolNameText.Visibility = Visibility.Visible;
        ColorLabel.Visibility = Visibility.Visible;
        SizeLabel.Visibility = Visibility.Visible;
        if (available <= 0) return;

        foreach (var label in new[] { ToolNameText, ColorLabel, SizeLabel })
        {
            PropertiesPanel.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            if (PropertiesPanel.DesiredSize.Width <= available) return;
            label.Visibility = Visibility.Collapsed;
        }
    }
}
