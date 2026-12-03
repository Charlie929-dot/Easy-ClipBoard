using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using EasyClipBoard.Services;
using Brush = System.Windows.Media.Brush;

namespace EasyClipBoard.Views;

/// <summary>
/// The tray menu. It is a normal in-app window rather than a WinForms
/// ContextMenuStrip: the visual language matches the picker, DPI handling is
/// shared, and — most importantly — toggling a setting no longer tears the menu
/// down while the click is still being processed.
/// </summary>
internal partial class TrayMenuWindow : Window
{
    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _outsideWatch;
    private bool _autoStart;
    private bool _wasButtonDown;
    private bool _closing;
    private long _openedAt;

    public event Action? OpenRequested;
    public event Action? SettingsRequested;
    public event Action? ClearRequested;
    public event Action? ExitRequested;
    public event Action<bool>? AutoStartChanged;
    public event Action? MenuClosed;

    public TrayMenuWindow()
    {
        InitializeComponent();
        Trace("ctor");

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.4) };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            StatusText.Visibility = Visibility.Collapsed;
        };

        // Dismissal is driven by the outside-click watch, not by Deactivated: the
        // shell can hand focus back to the taskbar right after a tray click, and
        // closing on that first deactivation made the menu flash and vanish.
        // Polling needs no extra native plumbing and works even without activation.
        _outsideWatch = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(60)
        };
        _outsideWatch.Tick += (_, _) => WatchOutsideClick();

        PreviewKeyDown += OnPreviewKeyDown;
        Closed += (_, _) =>
        {
            _closing = true;
            _statusTimer.Stop();
            _outsideWatch.Stop();
            Trace($"closed reason={(_closing ? "explicit" : "external")}");
            MenuClosed?.Invoke();
        };
    }

    public void Configure(string title, string count, bool autoStart)
    {
        TitleText.Text = title;
        CountText.Text = count;
        SetAutoStart(autoStart, animate: false);
    }

    public void SetAutoStart(bool value, bool animate = true)
    {
        _autoStart = value;
        var accent = (Brush)FindResource("Accent");
        var track = (Brush)FindResource("Track");
        SwitchTrack.Background = value ? accent : track;

        double target = value ? 13 : 0;
        if (animate)
        {
            KnobShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation
            {
                To = target,
                Duration = TimeSpan.FromMilliseconds(140),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
        else
        {
            KnobShift.BeginAnimation(TranslateTransform.XProperty, null);
            KnobShift.X = target;
        }
    }

    /// <summary>Inline confirmation, so the menu can stay open after a toggle.</summary>
    public void ShowStatus(string text, bool warning)
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource(warning ? "Danger" : "Success");
        StatusText.Visibility = Visibility.Visible;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    /// <summary>Place the menu next to the cursor, inside the monitor work area.</summary>
    public void ShowAtCursor()
    {
        Trace("show begin");
        // A layered window whose own Opacity is animated can stay fully transparent
        // (alpha 0) on some drivers. Keep the window opaque and fade the card.
        Opacity = 1;
        Card.Opacity = 0;
        Show();
        UpdateLayout();
        Trace($"shown size={ActualWidth}x{ActualHeight}");

        NativeMethods.GetCursorPos(out var cursor);
        double scale = DeviceScale;
        double cx = cursor.X * scale;
        double cy = cursor.Y * scale;

        var (left, top, right, bottom) = WorkArea(cx, cy);
        double x = cx - ActualWidth + 14;
        double y = cy - ActualHeight - 10;
        if (y < top + 8) y = cy + 16;   // taskbar on top of the screen
        x = Math.Clamp(x, left + 8, Math.Max(left + 8, right - ActualWidth - 8));
        y = Math.Clamp(y, top + 8, Math.Max(top + 8, bottom - ActualHeight - 8));

        Left = x;
        Top = y;

        _openedAt = Environment.TickCount64;
        Activate();
        Trace($"activate -> {IsActive}");
        if (!IsActive)
        {
            // The tray click usually grants the hand-off; retry once for the cases
            // where the shell is slow, so keyboard navigation still works.
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero) NativeMethods.SetForegroundWindow(hwnd);
            Activate();
        }
        Trace($"after retry active={IsActive} left={Left} top={Top}");
        OpenItem.Focus();
        _outsideWatch.Start();

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        CardShift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        Card.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
    }

    private double DeviceScale =>
        PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;

    private (double left, double top, double right, double bottom) WorkArea(double x, double y)
    {
        double scale = DeviceScale;
        var probe = new NativeMethods.POINT
        {
            X = (int)Math.Round(x / scale),
            Y = (int)Math.Round(y / scale)
        };
        var info = new NativeMethods.MONITORINFO
        {
            cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>()
        };
        if (NativeMethods.GetMonitorInfo(
                NativeMethods.MonitorFromPoint(probe, NativeMethods.MONITOR_DEFAULTTONEAREST), ref info))
            return (info.rcWork.Left * scale, info.rcWork.Top * scale,
                    info.rcWork.Right * scale, info.rcWork.Bottom * scale);

        var area = SystemParameters.WorkArea;
        return (area.Left, area.Top, area.Right, area.Bottom);
    }

    private void WatchOutsideClick()
    {
        bool down = (NativeMethods.GetAsyncKeyState(0x01) & 0x8000) != 0   // left button
                 || (NativeMethods.GetAsyncKeyState(0x02) & 0x8000) != 0;  // right button

        // A click that was already in flight when the menu opened (or the release
        // of the tray click itself) must not dismiss it; give the menu a moment.
        if (Environment.TickCount64 - _openedAt < 260)
        {
            _wasButtonDown = down;
            return;
        }
        if (down && !_wasButtonDown)
        {
            NativeMethods.GetCursorPos(out var point);
            double scale = DeviceScale;
            double x = point.X * scale;
            double y = point.Y * scale;
            if (x < Left || x > Left + ActualWidth || y < Top || y > Top + ActualHeight)
            {
                Trace($"outside click x={x:F0} y={y:F0} rect={Left:F0},{Top:F0} {ActualWidth:F0}x{ActualHeight:F0}");
                Dismiss();
                return;
            }
            // inside: the item under the pointer owns this click
        }
        _wasButtonDown = down;
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Dismiss();
                e.Handled = true;
                break;

            case Key.Up:
            case Key.Down:
                MoveFocus(e.Key == Key.Down ? 1 : -1);
                e.Handled = true;
                break;
        }
    }

    private void MoveFocus(int delta)
    {
        var items = new[] { OpenItem, SettingsItem, ClearItem, AutoStartItem, ExitItem };
        int index = Array.IndexOf(items, Keyboard.FocusedElement as Button);
        if (index < 0) index = delta > 0 ? -1 : 0;
        int next = (index + delta + items.Length) % items.Length;
        items[next].Focus();
    }

    private void Open_Click(object sender, RoutedEventArgs e) => CloseThen(() => OpenRequested?.Invoke());

    private void Settings_Click(object sender, RoutedEventArgs e) => CloseThen(() => SettingsRequested?.Invoke());

    private void Clear_Click(object sender, RoutedEventArgs e) => CloseThen(() => ClearRequested?.Invoke());

    private void Exit_Click(object sender, RoutedEventArgs e) => CloseThen(() => ExitRequested?.Invoke());

    private void AutoStart_Click(object sender, RoutedEventArgs e)
    {
        // Deliberately does not close: the switch and the inline status are the
        // feedback, so the setting stays visible instead of flashing away.
        AutoStartChanged?.Invoke(!_autoStart);
        e.Handled = true;
    }

    private static void Trace(string message)
    {
        string? path = Environment.GetEnvironmentVariable("CLIPBOARDWB_MENU_LOG");
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine);
        }
        catch { /* diagnostics are best effort */ }
    }

    private void CloseThen(Action action)
    {
        Trace("item activated");
        Dismiss();
        action();
    }

    /// <summary>
    /// Closing from inside Deactivated can re-enter Close while the window is
    /// already tearing down; the flag turns that into a no-op.
    /// </summary>
    private void Dismiss()
    {
        Trace($"dismiss closing={_closing} active={IsActive}");
        if (_closing) return;
        _closing = true;
        _outsideWatch.Stop();
        try { Close(); }
        catch { /* already closing */ }
    }
}
