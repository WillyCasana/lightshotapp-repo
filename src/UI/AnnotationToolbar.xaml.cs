using System.Windows;
using System.Windows.Controls;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace LigthShotApp.src.UI;

public partial class AnnotationToolbar : System.Windows.Controls.UserControl
{
    private readonly WpfBrush _activeBackground = new WpfSolidColorBrush(WpfColor.FromRgb(52, 120, 246));
    private readonly WpfBrush _activeForeground = WpfBrushes.White;
    private readonly WpfBrush _activeBorder = new WpfSolidColorBrush(WpfColor.FromRgb(35, 93, 198));
    private readonly WpfBrush _inactiveBackground = WpfBrushes.White;
    private readonly WpfBrush _inactiveForeground = new WpfSolidColorBrush(WpfColor.FromRgb(45, 45, 45));
    private readonly WpfBrush _inactiveBorder = new WpfSolidColorBrush(WpfColor.FromRgb(210, 210, 210));
    private string _activeTool = "Pen";

    public event EventHandler<string>? ToolSelected;

    public AnnotationToolbar()
    {
        InitializeComponent();
        ApplyToolSelection(_activeTool);
    }

    private void Tool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string tag })
        {
            if (IsPersistentTool(tag))
            {
                ApplyToolSelection(tag);
            }
            ToolSelected?.Invoke(this, tag);
        }
    }

    private bool IsPersistentTool(string tag) =>
        tag is "Hand" or "Pen" or "Arrow" or "Line" or "Rectangle" or "Text" or "Eraser";

    private void ApplyToolSelection(string selectedTag)
    {
        _activeTool = selectedTag;
        UpdateButtonStyle(HandButton, selectedTag);
        UpdateButtonStyle(PenButton, selectedTag);
        UpdateButtonStyle(ArrowButton, selectedTag);
        UpdateButtonStyle(LineButton, selectedTag);
        UpdateButtonStyle(RectangleButton, selectedTag);
        UpdateButtonStyle(TextButton, selectedTag);
        UpdateButtonStyle(EraserButton, selectedTag);
        UpdateButtonStyle(SaveButton, selectedTag);
        UpdateButtonStyle(CopyButton, selectedTag);
        ToolStatusText.Text = $"Current tool: {_activeTool}";
    }

    private void UpdateButtonStyle(System.Windows.Controls.Button button, string selectedTag)
    {
        var isActive = button.Tag is string tag && tag == selectedTag && IsPersistentTool(tag);
        button.Background = isActive ? _activeBackground : _inactiveBackground;
        button.Foreground = isActive ? _activeForeground : _inactiveForeground;
        button.BorderBrush = isActive ? _activeBorder : _inactiveBorder;
        button.BorderThickness = new Thickness(isActive ? 1.5 : 1);
        button.FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal;
    }
}
