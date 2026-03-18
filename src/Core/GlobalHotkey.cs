using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace LigthShotApp.src.Core;

public sealed class GlobalHotkey : IDisposable
{
    private const int WmHotkey = 0x0312;
    private readonly HwndSource _source;
    private bool _disposed;

    public event EventHandler? HotKeyPressed;

    public GlobalHotkey()
    {
        var parameters = new HwndSourceParameters("LigthShotAppHotkey")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0x800000
        };
        _source = new HwndSource(parameters);
        _source.AddHook(HwndHook);
    }

    public bool Register(uint modifiers, uint virtualKey, int id)
    {
        return RegisterHotKey(_source.Handle, id, modifiers, virtualKey);
    }

    public void Unregister(int id)
    {
        UnregisterHotKey(_source.Handle, id);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _source.RemoveHook(HwndHook);
        _source.Dispose();
        _disposed = true;
    }

    private nint HwndHook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmHotkey)
        {
            HotKeyPressed?.Invoke(this, EventArgs.Empty);
            handled = true;
        }

        return nint.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);
}
