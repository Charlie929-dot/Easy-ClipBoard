using System.IO;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;
using EasyClipBoard.Views;

namespace EasyClipBoard.Services;

/// <summary>
/// Tray icon plus the in-app tray menu. The menu is a WPF window so it shares the
/// app's palette, DPI handling and lifetime rules; a WinForms ContextMenuStrip used
/// to close itself out from under the click that was still being handled, which is
/// what made the autostart toggle look like it swallowed the window.
/// </summary>
internal sealed class TrayService : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private TrayMenuWindow? _menu;
    private int _count;
    private bool _autoStart;
    private bool _disposed;
    private long _lastOpen;

    public event Action? OpenRequested;
    public event Action? SettingsRequested;
    public event Action? ClearRequested;
    public event Action? ExitRequested;
    public event Action<bool>? AutoStartChanged;

    /// <summary>Raised while the menu is visible, so idle timers can stand still.</summary>
    public event Action? MenuOpened;
    public event Action? MenuClosed;

    public TrayService()
    {
        string iconPath = Path.Combine(AppContext.BaseDirectory, "app.ico");
        _icon = new WinForms.NotifyIcon
        {
            Icon = File.Exists(iconPath)
                ? new Drawing.Icon(iconPath)
                : Drawing.SystemIcons.Application,
            Text = Loc.T("Tray.TipEmpty"),
            Visible = true
        };

        // Left click opens the history panel; right click opens our own menu.
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) OnLeftClick();
            else if (e.Button == WinForms.MouseButtons.Right) ShowMenu();
        };
    }

    private void OnLeftClick()
    {
        // A stray second click of a double-click must not reopen what we just opened.
        long now = Environment.TickCount64;
        if (now - _lastOpen < 260) return;
        _lastOpen = now;
        CloseMenu();
        OpenRequested?.Invoke();
    }

    public void ShowMenu()
    {
        // Right-click again closes the menu instead of reopening it.
        if (_menu is not null)
        {
            CloseMenu();
            return;
        }

        var menu = new TrayMenuWindow();
        menu.Configure("Easy-ClipBoard", Loc.Format("Tray.CountLabel", _count), _autoStart);
        menu.OpenRequested += () => OpenRequested?.Invoke();
        menu.SettingsRequested += () => SettingsRequested?.Invoke();
        menu.ClearRequested += () => ClearRequested?.Invoke();
        menu.ExitRequested += () => ExitRequested?.Invoke();
        menu.AutoStartChanged += enable => AutoStartChanged?.Invoke(enable);
        menu.MenuClosed += () =>
        {
            if (ReferenceEquals(_menu, menu)) _menu = null;
            MenuClosed?.Invoke();
        };

        _menu = menu;
        menu.ShowAtCursor();
        MenuOpened?.Invoke();
    }

    public void CloseMenu()
    {
        TrayMenuWindow? menu = _menu;
        _menu = null;
        if (menu is null) return;
        try { menu.Close(); } catch { /* already gone */ }
    }

    public void SetAutoStartChecked(bool value)
    {
        _autoStart = value;
        _menu?.SetAutoStart(value);
    }

    /// <summary>Update the switch and explain the result without closing the menu.</summary>
    public void ApplyAutoStart(bool value, string status, bool warning)
    {
        SetAutoStartChecked(value);
        _menu?.ShowStatus(status, warning);
    }

    public void SetCount(int count)
    {
        _count = count;
        _icon.Text = count > 0
            ? Loc.Format("Tray.Tip", count)
            : Loc.T("Tray.TipEmpty");
    }

    /// <summary>Re-apply menu and tooltip text after a live language switch.</summary>
    public void RefreshLanguage(int count)
    {
        SetCount(count);
        CloseMenu();
    }

    public void Notify(string title, string message, bool warning = false)
    {
        try
        {
            _icon.ShowBalloonTip(2600, title, message,
                warning ? WinForms.ToolTipIcon.Warning : WinForms.ToolTipIcon.Info);
        }
        catch { /* no shell available */ }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CloseMenu();
        _icon.Visible = false;
        _icon.Dispose();
    }
}
