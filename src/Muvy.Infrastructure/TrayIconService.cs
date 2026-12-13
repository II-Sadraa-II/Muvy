using System.IO;
using System.Drawing;
using System.Windows.Forms;

namespace Muvy.Infrastructure;

/// <summary>System tray icon, quick playback menu and desktop notifications.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _icon;
    private bool _disposed;

    public event Action? ShowRequested;
    public event Action? ExitRequested;
    public event Action? PlayPauseRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;

    public TrayIconService(string iconPath)
    {
        Icon? icon = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
                icon = new Icon(iconPath);
            else if (Environment.ProcessPath is { Length: > 0 } exe)
                icon = Icon.ExtractAssociatedIcon(exe);
        }
        catch { }
        icon ??= SystemIcons.Application;

        var menu = new ContextMenuStrip();
        var open = new ToolStripMenuItem("Open Muvy") { Font = new Font(menu.Font, FontStyle.Bold) };
        open.Click += (_, _) => ShowRequested?.Invoke();
        var play = new ToolStripMenuItem("Play / Pause");
        play.Click += (_, _) => PlayPauseRequested?.Invoke();
        var next = new ToolStripMenuItem("Next");
        next.Click += (_, _) => NextRequested?.Invoke();
        var previous = new ToolStripMenuItem("Previous");
        previous.Click += (_, _) => PreviousRequested?.Invoke();
        var exit = new ToolStripMenuItem("Exit Muvy");
        exit.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(open);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(play);
        menu.Items.Add(next);
        menu.Items.Add(previous);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exit);

        _icon = new NotifyIcon
        {
            Icon = icon,
            Text = "Muvy",
            Visible = true,
            ContextMenuStrip = menu
        };
        _icon.DoubleClick += (_, _) => ShowRequested?.Invoke();
    }

    public void SetVisible(bool visible) => _icon.Visible = visible;

    public void ShowTrack(string? title, string? artist, bool isPlaying)
    {
        var state = isPlaying ? "Playing" : "Paused";
        var text = string.IsNullOrWhiteSpace(title) ? $"Muvy · {state}" : $"Muvy · {title} — {artist}";
        if (text.Length > 63) text = text[..60] + "...";
        try { _icon.Text = text; } catch { }
    }

    public void Notify(string title, string message)
    {
        try { _icon.ShowBalloonTip(3500, title, message, ToolTipIcon.None); } catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
    }
}
