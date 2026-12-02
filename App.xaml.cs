using System.Windows;
using LigthShotApp.src.Capture;
using LigthShotApp.src.Core;
using LigthShotApp.src.UI;
using Forms = System.Windows.Forms;

namespace LigthShotApp;

public partial class App : System.Windows.Application
{
    private const int HotkeyId = 1001;
    private readonly AppSettings _settings = SettingsManager.Load();
    private GlobalHotkey? _hotkey;
    private Forms.NotifyIcon? _trayIcon;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _mainWindow = new MainWindow();
        // Show then immediately hide to create the HWND so it can be used as Owner later.
        _mainWindow.Show();
        _mainWindow.Hide();

        _hotkey = new GlobalHotkey();
        _hotkey.HotKeyPressed += (_, _) => Dispatcher.Invoke(StartRegionCaptureFlow);
        _hotkey.Register(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey, HotkeyId);

        BuildTrayIcon();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkey?.Unregister(HotkeyId);
        _hotkey?.Dispose();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }

        base.OnExit(e);
    }

    private void BuildTrayIcon()
    {
        _trayIcon = new Forms.NotifyIcon
        {
            Text    = "LigthShotApp",
            Icon    = CreateAppIcon(),
            Visible = true,
            ContextMenuStrip = new Forms.ContextMenuStrip()
        };

        // All tray callbacks fire on the WinForms thread — marshal back to the WPF dispatcher.
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(StartRegionCaptureFlow);

        _trayIcon.ContextMenuStrip!.Items.Add("Take Screenshot", null,
            (_, _) => Dispatcher.Invoke(() => StartRegionCaptureFlowAsync(fromTrayMenu: true)));

        _trayIcon.ContextMenuStrip.Items.Add("Open Settings", null, (_, _) => Dispatcher.Invoke(() =>
        {
            var settingsWindow = new SettingsWindow(_settings);
            settingsWindow.Owner = _mainWindow;
            if (settingsWindow.ShowDialog() == true)
            {
                // Re-register hotkey with the updated shortcut
                _hotkey?.Unregister(HotkeyId);
                _hotkey?.Register(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey, HotkeyId);
            }
        }));

        _trayIcon.ContextMenuStrip.Items.Add("View Screenshot History", null, (_, _) => Dispatcher.Invoke(() =>
        {
            _mainWindow?.Show();
            _mainWindow?.Activate();
        }));

        _trayIcon.ContextMenuStrip.Items.Add(new Forms.ToolStripSeparator());
        _trayIcon.ContextMenuStrip.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(Shutdown));
    }

    private bool _captureInProgress;

    private void StartRegionCaptureFlow() => _ = StartRegionCaptureFlowAsync(fromTrayMenu: false);

    private async Task StartRegionCaptureFlowAsync(bool fromTrayMenu)
    {
        if (_captureInProgress) return;
        _captureInProgress = true;

        // The tray context menu fades out after a click; give it time so it is not in the shot.
        if (fromTrayMenu)
            await Task.Delay(200);

        // Freeze the screen BEFORE showing the overlay so the result matches what the user saw.
        System.Windows.Media.Imaging.BitmapSource frozen;
        try
        {
            frozen = ScreenCapture.CaptureVirtualScreen();
        }
        catch
        {
            // e.g. secure desktop / UAC prompt active: nothing to capture, allow the next attempt.
            _captureInProgress = false;
            return;
        }

        var overlay = new CaptureOverlayWindow(frozen);
        overlay.Closed += (_, _) => _captureInProgress = false;
        overlay.CaptureCompleted += (_, bitmapSource) =>
        {
            var annotationWindow = new AnnotationWindow(bitmapSource);
            annotationWindow.Owner = _mainWindow;
            annotationWindow.Show();
            annotationWindow.Activate();
        };

        overlay.Show();
    }

    // Draws a camera icon programmatically so the tray shows a proper image
    // instead of the generic Windows application icon.
    private static System.Drawing.Icon CreateAppIcon()
    {
        const int S = 32;
        using var bmp = new System.Drawing.Bitmap(S, S,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);

        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(System.Drawing.Color.Transparent);

            // Blue circle background
            using (var bg = new System.Drawing.SolidBrush(
                       System.Drawing.Color.FromArgb(255, 26, 115, 232)))
                g.FillEllipse(bg, 0, 0, S - 1, S - 1);

            // Camera body — white filled rectangle
            g.FillRectangle(System.Drawing.Brushes.White, 5, 14, 22, 11);

            // Viewfinder bump at the top
            g.FillRectangle(System.Drawing.Brushes.White, 11, 10, 7, 6);

            // Lens: outer dark-blue circle
            using (var dark = new System.Drawing.SolidBrush(
                       System.Drawing.Color.FromArgb(255, 10, 55, 145)))
                g.FillEllipse(dark, 10, 13, 12, 12);

            // Lens: white ring
            g.FillEllipse(System.Drawing.Brushes.White, 12, 15, 8, 8);

            // Lens: inner blue pupil
            using (var pupil = new System.Drawing.SolidBrush(
                       System.Drawing.Color.FromArgb(255, 26, 115, 232)))
                g.FillEllipse(pupil, 14, 17, 4, 4);

            // Small specular highlight
            g.FillEllipse(System.Drawing.Brushes.White, 14, 17, 2, 2);
        }

        // GetHicon creates a GDI handle whose lifetime matches the app.
        // Icon.FromHandle wraps it without taking ownership — that is intentional
        // here because this icon is assigned once and lives until process exit.
        var hIcon = bmp.GetHicon();
        return System.Drawing.Icon.FromHandle(hIcon);
    }
}

