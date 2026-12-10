using System.Windows;
using SnapMark.src.Capture;
using SnapMark.src.Core;
using SnapMark.src.UI;
using Forms = System.Windows.Forms;

namespace SnapMark;

public partial class App : System.Windows.Application
{
    private const int HotkeyId = 1001;
    private const string SingleInstanceMutexName = @"Local\SnapMark.SingleInstance";

    private readonly AppSettings _settings = SettingsManager.Load();
    private Mutex? _singleInstanceMutex;
    private GlobalHotkey? _hotkey;
    private bool _hotkeyRegistered;
    private Forms.NotifyIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private SettingsWindow? _settingsWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        RegisterGlobalErrorHandlers();

        // A second copy would add a second tray icon and fail to register the same hotkey.
        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            System.Windows.MessageBox.Show(
                "PointSnap is already running. Use its icon in the system tray.",
                "PointSnap", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        StartupRegistration.MigrateLegacyEntry();

        _mainWindow = new MainWindow();
        // Show then immediately hide to create the HWND so it can be used as Owner later.
        _mainWindow.Show();
        _mainWindow.Hide();

        // Tray first, so a hotkey problem can be reported with a balloon tip.
        BuildTrayIcon();

        _hotkey = new GlobalHotkey();
        _hotkey.HotKeyPressed += (_, _) => Dispatcher.Invoke(StartRegionCaptureFlow);
        _hotkeyRegistered = _hotkey.Register(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey, HotkeyId);
        UpdateTrayText();
        ReportHotkeyProblems();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_hotkeyRegistered) _hotkey?.Unregister(HotkeyId);
        _hotkey?.Dispose();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Icon?.Dispose();
            _trayIcon.Dispose();
        }

        if (_singleInstanceMutex is not null)
        {
            _singleInstanceMutex.ReleaseMutex();
            _singleInstanceMutex.Dispose();
        }

        base.OnExit(e);
    }

    // ── Hotkey ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Switches to a new hotkey. If the new one can't be registered, the previous hotkey is restored
    /// and false is returned, so the user is never left without a working shortcut.
    /// </summary>
    private bool TryChangeHotkey(uint modifiers, uint virtualKey)
    {
        if (_hotkey is null) return false;

        if (_hotkeyRegistered) _hotkey.Unregister(HotkeyId);

        if (_hotkey.Register(modifiers, virtualKey, HotkeyId))
        {
            _hotkeyRegistered = true;
            return true;
        }

        AppLog.Warn($"Hotkey {HotkeyText.Format(modifiers, virtualKey)} is in use by another application.");
        _hotkeyRegistered = _hotkeyRegistered &&
                            _hotkey.Register(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey, HotkeyId);
        return false;
    }

    private void ReportHotkeyProblems()
    {
        var shortcut = HotkeyText.Format(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey);
        string? problem = null;

        if (!_hotkeyRegistered)
        {
            AppLog.Warn($"Hotkey {shortcut} could not be registered at startup.");
            problem = $"{shortcut} is already used by another app, so it won't take screenshots.";
        }
        else if (HotkeyText.ConflictsWithSnippingTool(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey))
        {
            problem = "Windows is set to open Snipping Tool with Print Screen. Turn that off in " +
                      "Settings > Accessibility > Keyboard, or choose another shortcut.";
        }

        if (problem is null || _trayIcon is null) return;

        _trayIcon.ShowBalloonTip(8000, "Screenshot shortcut unavailable",
            problem + " Click here to change it.", Forms.ToolTipIcon.Warning);
    }

    private void UpdateTrayText()
    {
        if (_trayIcon is null) return;
        var text = _hotkeyRegistered
            ? $"PointSnap ({HotkeyText.Format(_settings.HotkeyModifiers, _settings.HotkeyVirtualKey)})"
            : "PointSnap — shortcut unavailable";
        _trayIcon.Text = text.Length > 63 ? text[..63] : text; // NotifyIcon.Text limit
    }

    private void OpenSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, TryChangeHotkey) { Owner = _mainWindow };
        try
        {
            _settingsWindow.ShowDialog();
        }
        finally
        {
            _settingsWindow = null;
        }

        UpdateTrayText();
    }

    // ── Error handling ───────────────────────────────────────────────────────

    private void RegisterGlobalErrorHandlers()
    {
        // UI-thread exceptions: log and keep the tray app alive instead of crashing silently.
        DispatcherUnhandledException += (_, args) =>
        {
            AppLog.Error("Unhandled UI exception.", args.Exception);
            args.Handled = true;
            System.Windows.MessageBox.Show(
                $"Something went wrong: {args.Exception.Message}\n\nDetails were written to:\n{AppLog.LogPath}",
                "PointSnap", MessageBoxButton.OK, MessageBoxImage.Error);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            AppLog.Error("Unhandled exception (terminating).", args.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLog.Error("Unobserved task exception.", args.Exception);
            args.SetObserved();
        };
    }

    private void BuildTrayIcon()
    {
        _trayIcon = new Forms.NotifyIcon
        {
            Text    = "PointSnap",
            Icon    = LoadTrayIcon(),
            Visible = true,
            ContextMenuStrip = new Forms.ContextMenuStrip()
        };
        _trayIcon.BalloonTipClicked += (_, _) => Dispatcher.Invoke(OpenSettings);

        // All tray callbacks fire on the WinForms thread — marshal back to the WPF dispatcher.
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(StartRegionCaptureFlow);

        _trayIcon.ContextMenuStrip!.Items.Add("Take Screenshot", null,
            (_, _) => Dispatcher.Invoke(() => StartRegionCaptureFlowAsync(fromTrayMenu: true)));

        _trayIcon.ContextMenuStrip.Items.Add("Open Settings", null, (_, _) => Dispatcher.Invoke(OpenSettings));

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
        catch (Exception ex)
        {
            // e.g. secure desktop / UAC prompt active: nothing to capture, allow the next attempt.
            AppLog.Warn("Screen capture failed.", ex);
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

    /// <summary>
    /// Loads the embedded SnapMark icon at the tray's small-icon size (scaled for the display DPI),
    /// falling back to the exe's icon if the resource is missing.
    /// </summary>
    private static System.Drawing.Icon LoadTrayIcon()
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("SnapMark.ico");
        if (stream is not null)
            return new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);

        return System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application;
    }
}

