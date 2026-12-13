using System.Windows;
using Muvy.Infrastructure;

namespace Muvy.App.Services;

public static class ShellExtensions
{
    /// <summary>Applies saved settings that only make sense once the UI exists.</summary>
    public static void ApplySettingsToShell(this AppServices services)
    {
        try { services.Hotkeys.Enable(services.Settings.GlobalHotkeysEnabled); } catch { }
        try { services.Tray.SetVisible(true); } catch { }
    }
}
