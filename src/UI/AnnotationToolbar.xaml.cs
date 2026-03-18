using System.Windows;
using System.Windows.Controls;

namespace LigthShotApp.src.UI;

public partial class AnnotationToolbar : System.Windows.Controls.UserControl
{
    public event EventHandler<string>? ToolSelected;

    public AnnotationToolbar()
    {
        InitializeComponent();
    }

    private void Tool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string tag })
        {
            ToolSelected?.Invoke(this, tag);
        }
    }
}
