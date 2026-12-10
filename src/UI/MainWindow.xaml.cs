using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapMark.src.Core;

namespace SnapMark.src.UI;

/// <summary>Shows captures saved in the configured save folder, newest first, with thumbnails.</summary>
public partial class MainWindow : Window
{
    private const int MaxItems = 100;
    private const int ThumbnailWidth = 360; // 2x the tile width for sharp thumbnails on high-DPI screens

    private readonly ObservableCollection<HistoryItem> _history = [];
    private string _folder = string.Empty;
    private int _refreshGeneration;

    public MainWindow()
    {
        InitializeComponent();
        HistoryListBox.ItemsSource = _history;
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _ = RefreshHistoryAsync();
    }

    // The window is created once at startup and reused; hide instead of closing so it can be reopened.
    // (During application shutdown WPF ignores this cancellation.)
    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
        base.OnClosing(e);
    }

    private async Task RefreshHistoryAsync()
    {
        var generation = ++_refreshGeneration;
        _folder = SettingsManager.Load().DefaultSaveDirectory;
        FolderText.Text = _folder;

        var folder = _folder;
        var files = await Task.Run(() =>
        {
            try
            {
                return Directory.Exists(folder)
                    ? Directory.EnumerateFiles(folder)
                        .Where(CaptureFileNaming.IsCaptureFile)
                        .Select(f => new FileInfo(f))
                        .OrderByDescending(f => f.LastWriteTime)
                        .Take(MaxItems)
                        .ToList()
                    : [];
            }
            catch (IOException) { return []; }
            catch (UnauthorizedAccessException) { return []; }
        });

        // A newer refresh started while this one was reading the disk.
        if (generation != _refreshGeneration) return;

        // Skip the rebuild when nothing changed, so activating the window doesn't flicker.
        if (files.Select(f => (f.FullName, f.LastWriteTime))
            .SequenceEqual(_history.Select(h => (h.FullPath, h.LastWriteTime))))
        {
            return;
        }

        _history.Clear();
        foreach (var file in files)
            _history.Add(new HistoryItem(file.FullName, file.LastWriteTime));
        EmptyText.Visibility = _history.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        await LoadThumbnailsAsync(_history.ToList(), generation);
    }

    private async Task LoadThumbnailsAsync(IReadOnlyList<HistoryItem> items, int generation)
    {
        foreach (var item in items)
        {
            if (generation != _refreshGeneration) return;
            item.Thumbnail = await Task.Run(() => LoadThumbnail(item.FullPath));
        }
    }

    private static ImageSource? LoadThumbnail(string path)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(path);
            image.DecodePixelWidth = ThumbnailWidth;
            image.CacheOption = BitmapCacheOption.OnLoad; // read fully so the file isn't kept locked
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null; // unreadable or still being written
        }
    }

    // ── Actions ──────────────────────────────────────────────────────────────

    private void HistoryListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelected();

    private void HistoryListBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OpenSelected();
    }

    private void OpenSelected()
    {
        if (HistoryListBox.SelectedItem is HistoryItem item && File.Exists(item.FullPath))
            ShellOpen(item.FullPath);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(_folder))
            ShellOpen(_folder);
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => _ = RefreshHistoryAsync();

    private static void ShellOpen(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "PointSnap", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

public sealed class HistoryItem(string fullPath, DateTime lastWriteTime) : INotifyPropertyChanged
{
    private ImageSource? _thumbnail;

    public string FullPath { get; } = fullPath;
    public DateTime LastWriteTime { get; } = lastWriteTime;
    public string FileName => Path.GetFileName(FullPath);
    public string Modified => LastWriteTime.ToString("g");

    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set
        {
            _thumbnail = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumbnail)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
