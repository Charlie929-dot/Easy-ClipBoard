using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EasyClipBoard.Models;
using EasyClipBoard.Services;
using EasyClipBoard.Views;

namespace EasyClipBoard;

public partial class App : System.Windows.Application
{
    private const string MutexName = @"Local\Easy-ClipBoard.SingleInstance.v1";
    private const string DemoMutexName = @"Local\Easy-ClipBoard.DemoInstance.v1";
    private const string ActivateEventName = @"Local\Easy-ClipBoard.Activate.v1";

    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private Thread? _activateThread;
    private AppSettings _settings = new();
    private HistoryStore? _store;
    private ClipboardMonitor? _monitor;
    private KeyboardHook? _hook;
    private PasteService? _paste;
    private TrayService? _tray;
    private HistoryWindow? _popup;
    private SettingsWindow? _settingsWindow;
    private DispatcherTimer? _autoHide;
    private DispatcherTimer? _suppressReset;

    /// <summary>Window active when the picker opened; only a fallback paste target now.</summary>
    private IntPtr _anchorWindow;
    private int _selected;
    private bool _demo;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "clipboardwb-error.log"),
                    args.Exception.ToString());
            }
            catch { /* ignore */ }
            args.Handled = true;
        };

        string[] args = e.Args;
        if (args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            SelfTest.Run();
            Shutdown();
            return;
        }

        int shotIndex = Array.FindIndex(args,
            a => a.Equals("--shot", StringComparison.OrdinalIgnoreCase));
        if (shotIndex >= 0)
        {
            string? folder = shotIndex + 1 < args.Length && !args[shotIndex + 1].StartsWith("--")
                ? args[shotIndex + 1]
                : null;
            ScreenshotMode.Run(folder);
            Shutdown();
            return;
        }

        _demo = args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
        _mutex = new Mutex(true, _demo ? DemoMutexName : MutexName, out bool createdNew);
        if (!createdNew)
        {
            // A second launch used to vanish without a trace. Ask the instance that
            // owns the mutex to show its panel instead.
            SignalRunningInstance();
            Shutdown();
            return;
        }
        if (!_demo) StartActivationListener();

        string? root = _demo
            ? Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.Demo")
            : null;
        // Demo rows have stable hashes, so a persisted copy would otherwise keep
        // showing stale sample text after the wording changes. Settings are redirected
        // too, so poking around the demo UI never touches the real configuration.
        if (root is not null)
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
            catch { /* demo data is disposable */ }
            AppSettings.OverrideDirectory = root;
        }
        AppSettings.MigrateLegacyData();
        _settings = AppSettings.Load();
        // --lang=en-US lets the demo render another language without touching settings.
        string? languageArg = args
            .FirstOrDefault(a => a.StartsWith("--lang=", StringComparison.OrdinalIgnoreCase))?
            ["--lang=".Length..];
        if (!string.IsNullOrWhiteSpace(languageArg)) _settings.Language = languageArg;
        Loc.Apply(_settings.Language);
        _store = new HistoryStore(root, _settings.MaxItems);
        int mergedLegacy = 0;
        if (!_demo)
        {
            // The 1.6 rename left some users with two folders; merge the old one
            // instead of silently starting from an empty list.
            mergedLegacy = DataMigration.MergeLegacyHistory(_store);
            if (mergedLegacy > 0)
            {
                _settings.MaxItems = _store.MaxItems;
                _settings.Save();
            }
        }
        _monitor = new ClipboardMonitor();
        _paste = new PasteService();

        if (args.Any(a => a.Equals("--import-history", StringComparison.OrdinalIgnoreCase)))
        {
            // Diagnostics hook: report what the Win+V bridge can see, then exit.
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(async () =>
            {
                var result = await SystemClipboardHistory.ImportAsync(_store);
                try
                {
                    File.WriteAllText(Path.Combine(Path.GetTempPath(), "cliphistory.log"),
                        $"added={result.Added}{Environment.NewLine}error={result.Error}{Environment.NewLine}items={_store.Items.Count}");
                }
                catch { /* diagnostics only */ }
                Shutdown();
            }));
            return;
        }

        _popup = new HistoryWindow();
        _popup.Bind(_store);
        _popup.ItemChosen += index => { _selected = index; PasteSelected(); };
        _popup.PinToggled += item => _store.TogglePin(item);
        _popup.UserActivity += RestartAutoHide;
        _popup.PositionChanged += (x, y) =>
        {
            _settings.PopupFollowCursor = false;
            _settings.PopupX = x;
            _settings.PopupY = y;
            _settings.Save();
        };
        // Materialize the HWND and run the first WPF layout/render off-screen, so
        // the first held Ctrl+V never stalls the hook behind window creation.
        // Root starts at Opacity=0, so this warm-up is invisible.
        _ = new System.Windows.Interop.WindowInteropHelper(_popup).EnsureHandle();
        _popup.Left = -32000;
        _popup.Top = -32000;
        _popup.Show();
        _popup.Hide();

        _autoHide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        _autoHide.Tick += (_, _) =>
        {
            _autoHide.Stop();
            if (_popup.IsSearchActive || _popup.ShouldStayOpenForPointer)
            {
                _autoHide.Start();
                return;
            }
            _popup.HidePopup();
        };

        _suppressReset = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
        _suppressReset.Tick += (_, _) =>
        {
            _suppressReset.Stop();
            if (_hook is not null) _hook.Suppress = false;
        };

        _paste.Failed += message => _tray?.Notify("Easy-ClipBoard", message, warning: true);
        _store.Changed += () => _tray?.SetCount(_store.Items.Count);

        _tray = new TrayService();
        _tray.SetCount(_store.Items.Count);
        _tray.SetAutoStartChecked(_settings.AutoStart);
        _tray.OpenRequested += () => ShowPopup();
        _tray.SettingsRequested += ShowSettings;
        // The tray menu is an in-app window; while it is up the picker must not be
        // reaped by the idle timer behind it.
        _tray.MenuOpened += () => _autoHide?.Stop();
        _tray.MenuClosed += () =>
        {
            if (_popup?.IsOpen == true) RestartAutoHide();
        };
        _tray.ClearRequested += () =>
        {
            _store.Clear();
            _tray.SetCount(0);
            _tray.Notify("Easy-ClipBoard", Loc.T("Notify.Cleared"));
        };
        _tray.AutoStartChanged += enable =>
        {
            // The demo instance must never touch the real startup entries.
            if (_demo)
            {
                _tray.ApplyAutoStart(enable,
                    Loc.T(enable ? "Status.AutoStartOn" : "Status.AutoStartOff"), warning: false);
                return;
            }
            bool ok = AppSettings.SetAutoStart(enable);
            _settings.AutoStart = ok ? enable : AppSettings.IsAutoStartEnabled();
            _settings.Save();
            // Keep the menu open: the switch itself plus this line is the feedback.
            _tray.ApplyAutoStart(
                _settings.AutoStart,
                Loc.T(ok
                    ? (enable ? "Status.AutoStartOn" : "Status.AutoStartOff")
                    : "Status.AutoStartDenied"),
                warning: !ok);
        };
        _tray.ExitRequested += ShutdownApp;

        if (mergedLegacy > 0)
        {
            _tray.Notify("Easy-ClipBoard", Loc.Format("Notify.LegacyMerged", mergedLegacy));
        }
        else if (!_demo && DataMigration.ShouldSeedFromSystemHistory(_store))
        {
            // A first run should not look empty when Windows already remembers what
            // the user copied. Runs once; an explicit "clear history" is respected.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
            {
                var seeded = await SystemClipboardHistory.ImportAsync(_store);
                // Only remember success: a transient failure should retry next launch.
                if (seeded.Ok) DataMigration.MarkSystemHistorySeeded(_store);
                if (seeded.Added > 0)
                {
                    _tray?.Notify("Easy-ClipBoard", Loc.Format("Notify.HistorySeeded", seeded.Added));
                }
            }));
        }

        if (_demo)
        {
            SeedDemoData();
            if (args.Any(a => a.Equals("--menu", StringComparison.OrdinalIgnoreCase)))
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => _tray?.ShowMenu()));
                return;
            }
            if (args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase)))
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(ShowSettings));
                return;
            }
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                var area = SystemParameters.WorkArea;
                _popup.Left = area.Left + (area.Width - _popup.Width) / 2;
                _popup.Top = area.Top + (area.Height - _popup.Height) / 2;
                _selected = 0;
                _popup.ShowPopup();
                _popup.SelectIndex(0);
            }));
            return;
        }

        _hook = new KeyboardHook
        {
            Interceptor = OnKey,
            PickerOpen = () => _popup?.IsOpen == true,
            HandleTap = HandleKeyboardPasteTap
        };
        string? keyLog = Environment.GetEnvironmentVariable("CLIPBOARDWB_KEYLOG");
        if (!string.IsNullOrEmpty(keyLog))
        {
            _hook.Trace = line =>
            {
                try { File.AppendAllText(keyLog, DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + Environment.NewLine); }
                catch { /* diagnostics are best effort */ }
            };
        }
        try
        {
            _hook.Install();
        }
        catch (Exception ex)
        {
            _tray.Notify("Easy-ClipBoard", ex.Message, warning: true);
        }

        _monitor.Changed += payload => Dispatcher.Invoke(() => _store.Add(payload));
        _monitor.Start();
    }

    /// <summary>Wake the instance that already holds the single-instance mutex.</summary>
    private static void SignalRunningInstance()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(ActivateEventName, out EventWaitHandle? handle))
            {
                handle.Set();
                handle.Dispose();
            }
        }
        catch { /* no listener (older build); exiting quietly is still correct */ }
    }

    private void StartActivationListener()
    {
        try
        {
            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            _activateThread = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        if (_activateEvent is null || !_activateEvent.WaitOne()) return;
                    }
                    catch (ObjectDisposedException) { return; }
                    Dispatcher.BeginInvoke(new Action(ShowPopup));
                }
            })
            {
                IsBackground = true,
                Name = "Easy-ClipBoard activate listener"
            };
            _activateThread.Start();
        }
        catch { /* activation is a convenience, never a startup requirement */ }
    }

    private bool OnKey(KeyInfo info)
    {
        if (_popup is null || _store is null) return false;
        if (_settingsWindow is { IsVisible: true }) return false;
        bool open = _popup.IsOpen;

        switch (info.Action)
        {
            case KeyAction.CtrlVHold:
                if (!open) ShowPopup();    // Ctrl+V held past the threshold
                return true;

            case KeyAction.CtrlV:
                if (!open) ShowPopup();
                else PasteSelected();
                return true;

            case KeyAction.PlainV:
                if (!open) return false;   // never break normal typing of the letter v
                PasteSelected();
                return true;

            // While the search box has real focus, let the TextBox see every key
            // (typing, Backspace, IME, arrows, Enter and Esc are handled there).
            case KeyAction.Up:
            case KeyAction.Down:
            case KeyAction.Enter:
            case KeyAction.Escape:
            case KeyAction.TextInput:
            case KeyAction.Backspace:
            case KeyAction.Digit:
                if (!open) return false;
                if (_popup.IsSearchActive) return false;

                if (info.Action == KeyAction.Up) { Move(-1); return true; }
                if (info.Action == KeyAction.Down) { Move(1); return true; }
                if (info.Action == KeyAction.Enter) { PasteSelected(); return true; }
                if (info.Action == KeyAction.Escape)
                {
                    _popup.HidePopup();
                    _autoHide?.Stop();
                    return true;
                }
                if (info.Action == KeyAction.TextInput || info.Action == KeyAction.Backspace)
                    return false;   // not searching: normal typing belongs to the app

                int index = info.Digit - 1;
                if (index < _popup.ItemCount)
                {
                    _selected = index;
                    _popup.SelectIndex(index);
                    PasteSelected();
                }
                return true;

            case KeyAction.SearchToggle:
                if (!open) return false;
                if (_popup.IsSearchActive) _popup.EndSearch();
                else _popup.BeginSearch();
                RestartAutoHide();
                return true;

            case KeyAction.ControlUp:
                if (open) RestartAutoHide();
                return false;

            default:
                return false;
        }
    }

    private void ShowPopup()
    {
        if (_popup is null || _demo) return;
        // Fallback only. The real paste target is read when the user confirms a
        // selection: the no-activate picker stays open while they switch windows.
        _anchorWindow = NativeMethods.GetForegroundWindow();
        _selected = 0;
        _store?.RefreshIndices();
        if (_settings.PopupFollowCursor || _settings.PopupX is null || _settings.PopupY is null)
            _popup.PositionNearCursor();
        else
            _popup.ApplySavedPosition(_settings.PopupX.Value, _settings.PopupY.Value);
        _popup.EndSearch(restoreFocus: false);
        _popup.ShowPopup();
        _popup.SelectIndex(0, animate: false); // always reopen at the top, no leftover scroll
        RestartAutoHide();
    }

    private void Move(int delta)
    {
        if (_popup is null) return;
        int count = _popup.ItemCount;
        if (count == 0) return;
        _selected = (_selected + delta + count) % count;
        _popup.SelectIndex(_selected);
        RestartAutoHide();
    }

    private bool HandleKeyboardPasteTap()
    {
        if (!_settings.PasteAsKeyboardInput || _settingsWindow is { IsVisible: true } || _paste is null)
            return false;
        IntPtr target = NativeMethods.GetForegroundWindow();
        Dispatcher.BeginInvoke(new Action(async () =>
        {
            if (NativeMethods.GetForegroundWindow() != target) return;
            try
            {
                if (!System.Windows.Clipboard.ContainsFileDropList() && !System.Windows.Clipboard.ContainsImage()
                    && System.Windows.Clipboard.ContainsText(TextDataFormat.UnicodeText))
                {
                    string text = System.Windows.Clipboard.GetText(TextDataFormat.UnicodeText);
                    await _paste.TypeTextAsync(text, target);
                    return;
                }
                // Preserve native handling for images, files, and unsupported formats.
                bool ctrl = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_CONTROL) & 0x8000) != 0;
                _hook?.SendNativePaste(ctrl);
            }
            catch (Exception)
            {
                _tray?.Notify("Easy-ClipBoard", Loc.T("Error.ClipboardRead"), warning: true);
            }
        }));
        return true;
    }

    private async void PasteSelected()
    {
        if (_popup is null || _store is null || _paste is null || _monitor is null) return;
        _autoHide?.Stop();

        // Capture the real focus BEFORE hiding the picker. The user may have
        // clicked into another window since opening it; SendInput must land there,
        // not in the window that originally opened the picker.
        // In search mode the picker itself is foreground; the real target is the
        // window that had focus when the search box was opened.
        IntPtr foreground = _popup.IsSearchActive && _popup.SearchReturnTarget != IntPtr.Zero
            ? _popup.SearchReturnTarget
            : NativeMethods.GetForegroundWindow();
        IntPtr popupWindow = new System.Windows.Interop.WindowInteropHelper(_popup).Handle;

        _popup.HidePopup();   // leaving search restores the previous foreground window

        // Search filters the visible list, so the selected index is relative to
        // the filtered rows — take the row itself instead of indexing the store.
        var item = _popup.SelectedItem
                   ?? _store.Items.ElementAtOrDefault(Math.Clamp(_selected, 0, Math.Max(0, _store.Items.Count - 1)));
        if (item is null) return;

        if (_settings.PasteAsKeyboardInput && item.Kind == ClipEntryKind.Text)
        {
            if (PasteService.WindowToActivate(foreground, _anchorWindow, popupWindow) is { } hwnd)
            {
                NativeMethods.SetForegroundWindow(hwnd);
                foreground = hwnd;
            }
            if (await _paste.TypeTextAsync(item.Text ?? string.Empty, foreground))
                _store.MoveToFront(item);
            return;
        }

        if (_hook is not null)
        {
            _hook.Suppress = true;
            _suppressReset?.Start();
        }
        _paste.Paste(item, _anchorWindow, foreground, popupWindow, _monitor);
        _store.MoveToFront(item);
    }

    private void RestartAutoHide()
    {
        if (_demo || _autoHide is null) return;
        _autoHide.Stop();
        _autoHide.Start();
    }

    /// <summary>Re-render tray and picker strings after a live language switch.</summary>
    public void RefreshLanguage()
    {
        _popup?.RefreshLanguage();
        _tray?.RefreshLanguage(_store?.Items.Count ?? 0);
    }

    private void ShowSettings()
    {
        if (_settingsWindow is { IsVisible: true })
        {
            // Coming back from the tray means the window may be behind a maximized
            // browser; a short topmost bounce brings it back without pinning it.
            if (_settingsWindow.WindowState == WindowState.Minimized)
                _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            _settingsWindow.Topmost = true;
            _settingsWindow.Topmost = false;
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(_settings, _store!);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        var window = _settingsWindow;
        window.Show();
        window.Activate();
        window.Topmost = true;
        window.Topmost = false;
        window.Activate();
    }

    private void ShutdownApp()
    {
        _monitor?.Stop();
        _hook?.Dispose();
        _store?.SaveNow();
        _tray?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _monitor?.Stop();
        _hook?.Dispose();
        _store?.SaveNow();
        _tray?.Dispose();
        try { _activateEvent?.Dispose(); } catch { /* ignore */ }
        try { _mutex?.ReleaseMutex(); } catch { /* not owned anymore */ }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private void SeedDemoData()
    {
        if (_store is null) return;
        _store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Image,
            Hash = ClipboardItem.ComputeHash("demo-image"),
            Preview = Loc.Format("History.PreviewImage", 320, 200),
            Detail = Loc.Format("History.DetailImage", 320, 200, "24"),
            Png = MakeDemoImage()
        });
        _store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Files,
            Hash = ClipboardItem.ComputeHash("demo-files"),
            Preview = Loc.Format("History.PreviewFiles", "设计稿_v3.png", 2),
            Detail = Loc.Format("History.DetailFiles", 3),
            Files = new[] { @"D:\Design\设计稿_v3.png", @"D:\Design\图标.svg", @"D:\Design\说明.md" }
        });
        _store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Text,
            Hash = ClipboardItem.ComputeHash("demo-3"),
            Preview = "https://github.com/Charlie929-dot/charlie_vault",
            Detail = Loc.Format("History.DetailChars", 45),
            Text = "https://github.com/Charlie929-dot/charlie_vault"
        });
        _store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Text,
            Hash = ClipboardItem.ComputeHash("demo-4"),
            Preview = "轻按 Ctrl+V 就是原生粘贴；长按约 180 ms 唤出历史，↑ / ↓ 选择，再按 V 粘贴。",
            Detail = Loc.T("Demo.Usage"),
            Text = "轻按 Ctrl+V 就是原生粘贴；长按约 180 ms 唤出历史，↑ / ↓ 选择，再按 V 粘贴。\n面板松开 Ctrl 后仍会停留，可用鼠标双击或 1-9 直达。"
        });
        _store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Text,
            Hash = ClipboardItem.ComputeHash("demo-5"),
            Preview = "dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true",
            Detail = Loc.Format("History.DetailChars", 86),
            Text = "dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true"
        });
        _store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Text,
            Hash = ClipboardItem.ComputeHash("demo-6"),
            Preview = "周末记得把 DERP 证书续期改成 DNS-01，80 端口已经关掉了。",
            Detail = Loc.Format("History.DetailChars", 32),
            Text = "周末记得把 DERP 证书续期改成 DNS-01，80 端口已经关掉了。"
        });
    }

    private static byte[] MakeDemoImage()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var brush = new LinearGradientBrush(Color.FromRgb(0x9A, 0x8B, 0xFF),
                                                Color.FromRgb(0x6F, 0xD6, 0xF6), 35);
            dc.DrawRectangle(brush, null, new Rect(0, 0, 320, 200));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), null,
                           new System.Windows.Point(238, 62), 42, 42);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), null,
                           new System.Windows.Point(72, 150), 62, 62);
        }
        var bitmap = new RenderTargetBitmap(320, 200, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
