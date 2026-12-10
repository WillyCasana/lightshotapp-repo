using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using SnapMark.src.Core;

namespace SnapMark.src.UI;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Func<uint, uint, bool> _tryChangeHotkey;
    private uint _capturedVirtualKey;

    /// <param name="settings">Shared settings instance; updated and saved only when the user clicks Save.</param>
    /// <param name="tryChangeHotkey">
    /// Registers a new hotkey (modifiers, virtual key). Returns false, keeping the previous hotkey,
    /// if another application already owns the combination.
    /// </param>
    public SettingsWindow(AppSettings settings, Func<uint, uint, bool> tryChangeHotkey)
    {
        _settings = settings;
        _tryChangeHotkey = tryChangeHotkey;
        InitializeComponent();
        LoadHotkey();
        SaveFolderTextBox.Text = settings.DefaultSaveDirectory;
        AutoCopyCheck.IsChecked = settings.AutoCopyAfterCapture;
        StartWithWindowsCheck.IsChecked = StartupRegistration.IsEnabled();
    }

    // ── Hotkey UI ─────────────────────────────────────────────────────────────

    private void LoadHotkey()
    {
        CtrlCheck.IsChecked  = (_settings.HotkeyModifiers & HotkeyText.ModControl) != 0;
        ShiftCheck.IsChecked = (_settings.HotkeyModifiers & HotkeyText.ModShift)   != 0;
        AltCheck.IsChecked   = (_settings.HotkeyModifiers & HotkeyText.ModAlt)     != 0;

        _capturedVirtualKey = _settings.HotkeyVirtualKey;
        HotkeyTextBox.Text  = HotkeyText.KeyName(_capturedVirtualKey);
        UpdatePreview();
    }

    private void HotkeyTextBox_GotFocus(object sender, RoutedEventArgs e)
    {
        HotkeyTextBox.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(80, 160, 255));
        HotkeyTextBox.Text = "Press a key…";
    }

    private void HotkeyTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        HotkeyTextBox.BorderBrush = System.Windows.SystemColors.ControlDarkBrush;
        HotkeyTextBox.Text = HotkeyText.KeyName(_capturedVirtualKey);
        UpdatePreview();
    }

    private void HotkeyTextBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // Resolve the real key (handles Alt combos reported as Key.System)
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // Ignore standalone modifier key presses
        if (key is Key.LeftCtrl or Key.RightCtrl
                 or Key.LeftShift or Key.RightShift
                 or Key.LeftAlt or Key.RightAlt
                 or Key.LWin or Key.RWin)
        {
            e.Handled = true;
            return;
        }

        _capturedVirtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        HotkeyTextBox.Text  = HotkeyText.KeyName(_capturedVirtualKey);
        UpdatePreview();
        e.Handled = true;

        // Move focus away so the box shows the chosen key name
        SaveFolderTextBox.Focus();
    }

    private void Modifier_Changed(object sender, RoutedEventArgs e) => UpdatePreview();

    private uint SelectedModifiers()
    {
        uint modifiers = 0;
        if (CtrlCheck.IsChecked  == true) modifiers |= HotkeyText.ModControl;
        if (ShiftCheck.IsChecked == true) modifiers |= HotkeyText.ModShift;
        if (AltCheck.IsChecked   == true) modifiers |= HotkeyText.ModAlt;
        return modifiers;
    }

    private void UpdatePreview()
    {
        var text = HotkeyText.Format(SelectedModifiers(), _capturedVirtualKey);
        PreviewLabel.Text = text.Length > 0 ? $"→  {text}" : string.Empty;
    }

    // ── Save / Cancel ─────────────────────────────────────────────────────────

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var folder = SaveFolderTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(folder))
        {
            Warn("Save location cannot be empty.");
            return;
        }

        if (_capturedVirtualKey == 0)
        {
            Warn("Please set a key for the screenshot shortcut.");
            return;
        }

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            Warn($"The save location can't be used:\n{ex.Message}");
            return;
        }

        var modifiers = SelectedModifiers();
        var shortcut = HotkeyText.Format(modifiers, _capturedVirtualKey);
        var oldModifiers = _settings.HotkeyModifiers;
        var oldVirtualKey = _settings.HotkeyVirtualKey;

        // Register before saving: if another app owns the shortcut, keep the dialog open.
        // Always attempted, so a shortcut that failed at startup is retried here.
        if (!_tryChangeHotkey(modifiers, _capturedVirtualKey))
        {
            Warn($"{shortcut} is already used by another application.\nPlease choose a different shortcut.");
            return;
        }

        if (HotkeyText.ConflictsWithSnippingTool(modifiers, _capturedVirtualKey))
        {
            System.Windows.MessageBox.Show(this,
                "Windows is set to open Snipping Tool when you press Print Screen, so this shortcut may not reach " +
                "PointSnap.\n\nTurn it off in Windows Settings > Accessibility > Keyboard " +
                "(\"Use the Print screen key to open screen capture\"), or choose another shortcut.",
                "Settings", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        var previous = (_settings.DefaultSaveDirectory, _settings.AutoCopyAfterCapture);
        _settings.DefaultSaveDirectory = folder;
        _settings.HotkeyModifiers = modifiers;
        _settings.HotkeyVirtualKey = _capturedVirtualKey;
        _settings.AutoCopyAfterCapture = AutoCopyCheck.IsChecked == true;

        try
        {
            SettingsManager.Save(_settings);
        }
        catch (Exception ex)
        {
            AppLog.Error("Could not save settings.", ex);

            // Roll back so memory, file and the registered hotkey stay consistent.
            (_settings.DefaultSaveDirectory, _settings.AutoCopyAfterCapture) = previous;
            _settings.HotkeyModifiers = oldModifiers;
            _settings.HotkeyVirtualKey = oldVirtualKey;
            _tryChangeHotkey(oldModifiers, oldVirtualKey);

            Warn($"Settings could not be saved:\n{ex.Message}");
            return;
        }

        var startWithWindows = StartWithWindowsCheck.IsChecked == true;
        if (startWithWindows != StartupRegistration.IsEnabled() &&
            !StartupRegistration.SetEnabled(startWithWindows))
        {
            Warn("Other settings were saved, but \"Start with Windows\" could not be changed.");
        }

        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Warn(string message) =>
        System.Windows.MessageBox.Show(this, message, "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
}
