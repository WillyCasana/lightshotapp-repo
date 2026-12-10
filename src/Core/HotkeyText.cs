using System.Windows.Input;
using Microsoft.Win32;

namespace SnapMark.src.Core;

/// <summary>Display names for hotkeys and checks for known conflicts.</summary>
public static class HotkeyText
{
    // Win32 modifier flags used by RegisterHotKey
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;

    public const uint VkPrintScreen = 0x2C;

    /// <summary>e.g. "Ctrl + Shift + A" or "Print Screen".</summary>
    public static string Format(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>();
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");

        var key = KeyName(virtualKey);
        if (!string.IsNullOrEmpty(key)) parts.Add(key);
        return string.Join(" + ", parts);
    }

    public static string KeyName(uint virtualKey)
    {
        if (virtualKey == 0) return string.Empty;
        if (virtualKey == VkPrintScreen) return "Print Screen"; // WPF reports it as "Snapshot"

        try
        {
            return KeyInterop.KeyFromVirtualKey((int)virtualKey).ToString();
        }
        catch
        {
            return $"0x{virtualKey:X2}";
        }
    }

    /// <summary>
    /// True when the hotkey is plain Print Screen and Windows is explicitly set to open Snipping Tool
    /// with that key, which takes the key before this app sees it.
    /// </summary>
    public static bool ConflictsWithSnippingTool(uint modifiers, uint virtualKey)
    {
        if (virtualKey != VkPrintScreen || modifiers != 0) return false;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard");
            return key?.GetValue("PrintScreenKeyForSnippingEnabled") is int enabled && enabled == 1;
        }
        catch
        {
            return false;
        }
    }
}
