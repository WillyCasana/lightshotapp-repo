using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using LigthShotApp.src.Core;

namespace LigthShotApp.src.UI;

public partial class SettingsWindow : Window
{
    // Win32 modifier constants used by RegisterHotKey
    private const uint MOD_ALT     = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT   = 0x0004;

    private readonly AppSettings _settings;
    private uint _capturedVirtualKey;

    public SettingsWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        LoadHotkey();
        SaveFolderTextBox.Text = settings.DefaultSaveDirectory;
    }

    // ── Hotkey UI ─────────────────────────────────────────────────────────────

    private void LoadHotkey()
    {
        CtrlCheck.IsChecked  = (_settings.HotkeyModifiers & MOD_CONTROL) != 0;
        ShiftCheck.IsChecked = (_settings.HotkeyModifiers & MOD_SHIFT)   != 0;
        AltCheck.IsChecked   = (_settings.HotkeyModifiers & MOD_ALT)     != 0;

        _capturedVirtualKey   = _settings.HotkeyVirtualKey;
        HotkeyTextBox.Text    = VkToFriendlyName(_capturedVirtualKey);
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
        HotkeyTextBox.Text = VkToFriendlyName(_capturedVirtualKey);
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
        HotkeyTextBox.Text  = key.ToString();
        UpdatePreview();
        e.Handled = true;

        // Move focus away so the box shows the chosen key name
        SaveFolderTextBox.Focus();
    }

    private void Modifier_Changed(object sender, RoutedEventArgs e) => UpdatePreview();

    private void UpdatePreview()
    {
        var parts = new List<string>();
        if (CtrlCheck.IsChecked  == true) parts.Add("Ctrl");
        if (ShiftCheck.IsChecked == true) parts.Add("Shift");
        if (AltCheck.IsChecked   == true) parts.Add("Alt");

        var keyName = VkToFriendlyName(_capturedVirtualKey);
        if (!string.IsNullOrEmpty(keyName)) parts.Add(keyName);

        PreviewLabel.Text = parts.Count > 0
            ? $"→  {string.Join(" + ", parts)}"
            : string.Empty;
    }

    private static string VkToFriendlyName(uint vk)
    {
        if (vk == 0) return string.Empty;
        try
        {
            return KeyInterop.KeyFromVirtualKey((int)vk).ToString();
        }
        catch
        {
            return vk == 0x2C ? "PrintScreen" : $"0x{vk:X2}";
        }
    }

    // ── Save / Cancel ─────────────────────────────────────────────────────────

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var folder = SaveFolderTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(folder))
        {
            System.Windows.MessageBox.Show(this, "Save location cannot be empty.",
                "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_capturedVirtualKey == 0)
        {
            System.Windows.MessageBox.Show(this, "Please set a key for the screenshot shortcut.",
                "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Directory.CreateDirectory(folder);
        _settings.DefaultSaveDirectory = folder;

        uint modifiers = 0;
        if (CtrlCheck.IsChecked  == true) modifiers |= MOD_CONTROL;
        if (ShiftCheck.IsChecked == true) modifiers |= MOD_SHIFT;
        if (AltCheck.IsChecked   == true) modifiers |= MOD_ALT;

        _settings.HotkeyModifiers  = modifiers;
        _settings.HotkeyVirtualKey = _capturedVirtualKey;

        SettingsManager.Save(_settings);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
