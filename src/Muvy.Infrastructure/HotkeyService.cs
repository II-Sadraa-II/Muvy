using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Muvy.Infrastructure;

public enum HotkeyAction
{
    PlayPause,
    Next,
    Previous,
    VolumeUp,
    VolumeDown
}

/// <summary>
/// Global shortcuts. Ctrl+Alt combinations are used so they rarely collide with other apps.
/// Registration failures are ignored: the app still works with normal keyboard and media keys.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModNoRepeat = 0x4000;

    private readonly Dictionary<int, HotkeyAction> _actions = new()
    {
        [1] = HotkeyAction.PlayPause,
        [2] = HotkeyAction.Next,
        [3] = HotkeyAction.Previous,
        [4] = HotkeyAction.VolumeUp,
        [5] = HotkeyAction.VolumeDown
    };

    private IntPtr _handle;
    private HwndSource? _source;
    private bool _registered;

    public event Action<HotkeyAction>? Pressed;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public void Attach(Window window)
    {
        _handle = new WindowInteropHelper(window).Handle;
        _source = HwndSource.FromHwnd(_handle);
        _source?.AddHook(WndProc);
    }

    public void Enable(bool enabled)
    {
        if (enabled) RegisterAll(); else UnregisterAll();
    }

    public void RegisterAll()
    {
        if (_registered || _handle == IntPtr.Zero) return;
        const uint mods = ModControl | ModAlt | ModNoRepeat;
        RegisterHotKey(_handle, 1, mods, 0x20); // Space
        RegisterHotKey(_handle, 2, mods, 0x27); // Right
        RegisterHotKey(_handle, 3, mods, 0x25); // Left
        RegisterHotKey(_handle, 4, mods, 0x26); // Up
        RegisterHotKey(_handle, 5, mods, 0x28); // Down
        _registered = true;
    }

    public void UnregisterAll()
    {
        if (!_registered || _handle == IntPtr.Zero) return;
        foreach (var id in _actions.Keys) UnregisterHotKey(_handle, id);
        _registered = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && _actions.TryGetValue(wParam.ToInt32(), out var action))
        {
            handled = true;
            Pressed?.Invoke(action);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source?.RemoveHook(WndProc);
        _source = null;
    }
}
