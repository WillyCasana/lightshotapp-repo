using System.Collections.ObjectModel;
using System.IO;
using System.Windows;

namespace LigthShotApp.src.UI;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<string> _history = [];

    public MainWindow()
    {
        InitializeComponent();
        HistoryListBox.ItemsSource = _history;
        RefreshHistory();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        RefreshHistory();
    }

    private void RefreshHistory()
    {
        _history.Clear();
        var saveFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            "LigthShotApp");
        if (!Directory.Exists(saveFolder))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(saveFolder)
                     .OrderDescending()
                     .Take(100))
        {
            _history.Add(file);
        }
    }
}
