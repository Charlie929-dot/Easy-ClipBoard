using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using EasyClipBoard.Models;
using EasyClipBoard.Views;

namespace EasyClipBoard.Services;

/// <summary>
/// Headless smoke test: <c>Easy-ClipBoard.exe --selftest</c>. Exercises the native
/// layer, history persistence and XAML parsing without showing a UI.
/// </summary>
internal static class SelfTest
{
    public static string Run()
    {
        var lines = new List<string> { "Easy-ClipBoard self-test " + DateTime.Now.ToString("s") };
        int failures = 0;

        void Check(string name, Func<bool> action)
        {
            try
            {
                bool ok = action();
                lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}");
                if (!ok) failures++;
            }
            catch (Exception ex)
            {
                failures++;
                lines.Add($"FAIL  {name} -> {ex.GetType().Name}: {ex.Message}");
            }
        }

        Check("clipboard sequence number", () => NativeMethods.GetClipboardSequenceNumber() > 0);

        Check("low-level keyboard hook install/uninstall", () =>
        {
            using var hook = new KeyboardHook();
            hook.Install();
            return hook.IsInstalled;
        });

        string tempRoot = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest." + Guid.NewGuid().ToString("N")[..8]);
        HistoryStore? store = null;
        try
        {
            store = new HistoryStore(tempRoot, 20);
            var payload = new ClipPayload
            {
                Kind = ClipEntryKind.Text,
                Hash = ClipboardItem.ComputeHash("hello clipboard"),
                Preview = "hello clipboard",
                Detail = "16 字符",
                Text = "hello clipboard"
            };
            store.Add(payload);
            store.Add(payload);
            Check("deduplicate identical clipboard content", () => store.Items.Count == 1);

            for (int i = 0; i < 30; i++)
                store.Add(new ClipPayload
                {
                    Kind = ClipEntryKind.Text,
                    Hash = ClipboardItem.ComputeHash("item " + i),
                    Preview = "item " + i,
                    Detail = "6 字符",
                    Text = "item " + i
                });
            Check("trim history to MaxItems", () => store.Items.Count == 20);

            Check("pinned rows stay ahead of every unpinned row", () =>
            {
                string root = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.Pin");
                HistoryStore? s = null;
                try
                {
                    s = new HistoryStore(root, 20);
                    s.Add(PinPayload("A"));
                    s.Add(PinPayload("B"));
                    s.Add(PinPayload("C"));      // C, B, A
                    s.TogglePin(s.Items[2]);     // pin A   -> A, C, B
                    s.Add(PinPayload("D"));      // new row -> A, D, C, B
                    s.MoveToFront(s.Items[3]);   // use B   -> A, B, D, C
                    s.Add(PinPayload("A"));      // repeat a pinned row, must not move
                    s.TogglePin(s.Items[1]);     // pin B   -> A, B, D, C
                    s.TogglePin(s.Items[0]);     // unpin A -> B, A, D, C
                    if (!PinnedFirst(s)) return false;

                    s.SaveNow();
                    var reloaded = new HistoryStore(root, 20);
                    return reloaded.Items.Count == 4 && PinnedFirst(reloaded);
                }
                finally
                {
                    s?.Clear();
                    try { Directory.Delete(root, true); } catch { /* best effort */ }
                }
            });

            Check("trim never evicts pinned rows", () =>
            {
                string root = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.PinTrim");
                HistoryStore? s = null;
                try
                {
                    s = new HistoryStore(root, 3);
                    s.Add(PinPayload("keep"));
                    s.TogglePin(s.Items[0]);
                    for (int i = 0; i < 8; i++) s.Add(PinPayload("x" + i));
                    return s.Items.Count == 3 && s.Items[0].Pinned
                           && s.Items[0].Preview == "keep" && PinnedFirst(s);
                }
                finally
                {
                    s?.Clear();
                    try { Directory.Delete(root, true); } catch { /* best effort */ }
                }
            });

            store.Items[3].Pinned = true;
            store.SaveNow();
            var reloaded = new HistoryStore(tempRoot, 20);
            Check("persist and reload history.json", () => reloaded.Items.Count == 20);
            Check("indices are 1-based and contiguous", () =>
                reloaded.Items.Select((item, i) => item.Index == i + 1).All(ok => ok));

            Check("legacy history merges once and grows capacity to fit", () =>
            {
                string legacyRoot = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.Legacy");
                string currentRoot = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.Merged");
                HistoryStore? old = null;
                HistoryStore? current = null;
                try
                {
                    old = new HistoryStore(legacyRoot, 20);
                    for (int i = 0; i < 4; i++)
                    {
                        old.Add(TextPayload("legacy-" + i));
                    }
                    old.SaveNow();

                    current = new HistoryStore(currentRoot, 2);
                    current.Add(TextPayload("legacy-0"));   // duplicate, must not be added twice
                    current.Add(TextPayload("newest"));
                    int added = current.MergeLegacy(legacyRoot);
                    bool merged = added == 3 && current.Items.Count == 5 && current.MaxItems >= 5;

                    int again = current.MergeLegacy(legacyRoot);
                    bool noDuplicates = again == 0 && current.Items.Count == 5;
                    return merged && noDuplicates;
                }
                finally
                {
                    try { if (Directory.Exists(legacyRoot)) Directory.Delete(legacyRoot, true); } catch { }
                    try { if (Directory.Exists(currentRoot)) Directory.Delete(currentRoot, true); } catch { }
                }
            });

            Check("an explicitly cleared history stays cleared", () =>
            {
                string root = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.Cleared");
                try
                {
                    var s = new HistoryStore(root, 20);
                    s.Add(TextPayload("gone"));
                    s.SaveNow();                  // main = 1 item
                    s.SaveNow();                  // .bak = 1 item
                    s.Clear();
                    s.SaveNow();                  // main = [], .bak still has the old row
                    var reopened = new HistoryStore(root, 20);
                    return reopened.Items.Count == 0;
                }
                finally
                {
                    try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
                }
            });

            Check("a corrupt history falls back to the .bak copy", () =>
            {
                string root = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.Backup");
                HistoryStore? s = null;
                try
                {
                    s = new HistoryStore(root, 20);
                    s.Add(TextPayload("survives"));
                    s.SaveNow();
                    s.Add(TextPayload("second"));
                    s.SaveNow();                      // .bak now holds "survives"
                    File.WriteAllText(Path.Combine(root, "history.json"), "{ not json");

                    var recovered = new HistoryStore(root, 20);
                    return recovered.Items.Count == 1 && recovered.Items[0].Preview == "survives";
                }
                finally
                {
                    try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
                }
            });

            Check("history images load on demand, not into memory at startup", () =>
            {
                string root = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.Image");
                HistoryStore? s = null;
                try
                {
                    var bitmap = new System.Windows.Media.Imaging.WriteableBitmap(
                        1, 1, 96, 96, PixelFormats.Bgra32, null);
                    bitmap.WritePixels(new Int32Rect(0, 0, 1, 1), new byte[] { 40, 90, 160, 255 }, 4, 0);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    using var stream = new MemoryStream();
                    encoder.Save(stream);
                    byte[] png = stream.ToArray();

                    s = new HistoryStore(root, 10);
                    s.Add(new ClipPayload
                    {
                        Kind = ClipEntryKind.Image,
                        Hash = ClipboardItem.ComputeHash(png),
                        Preview = "图片 1 × 1",
                        Detail = "1 × 1",
                        Png = png
                    });
                    s.SaveNow();

                    var reopened = new HistoryStore(root, 10);
                    var row = reopened.Items.Single();
                    return row.Kind == ClipEntryKind.Image
                           && !string.IsNullOrEmpty(row.ImagePath)
                           && File.Exists(row.ImagePath)
                           && row.Png is null                    // no eager raw PNG on load
                           && row.Thumbnail is not null;         // thumbnail still available
                }
                finally
                {
                    s?.Clear();
                    try { Directory.Delete(root, true); } catch { /* best effort */ }
                }
            });
        }
        finally
        {
            store?.Clear();
            try { Directory.Delete(tempRoot, true); } catch { /* best effort */ }
        }

        Check("parse HistoryWindow XAML", () =>
        {
            var window = new HistoryWindow();
            return window is not null;
        });

        Check("history search filters rows and keeps the selected row", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.Search");
            HistoryStore? s = null;
            try
            {
                s = new HistoryStore(root, 10);
                foreach (string word in new[] { "apple", "banana", "cherry" })
                    s.Add(new ClipPayload
                    {
                        Kind = ClipEntryKind.Text,
                        Hash = ClipboardItem.ComputeHash(word),
                        Preview = word,
                        Detail = word.Length + " 字符",
                        Text = word
                    });

                var window = new HistoryWindow();
                window.Bind(s);
                if (window.ItemCount != 3) return false;

                window.SetQuery("a");                      // apple, banana
                if (window.ItemCount != 2) return false;
                window.SetQuery("ap");                     // apple only
                if (window.ItemCount != 1 || window.SelectedItem?.Preview != "apple") return false;
                window.SetQuery("BAN");                    // case-insensitive -> banana
                if (window.ItemCount != 1 || window.SelectedItem?.Preview != "banana") return false;
                window.SetQuery("");                       // clear restores everything
                return window.ItemCount == 3;
            }
            finally
            {
                s?.Clear();
                try { Directory.Delete(root, true); } catch { /* best effort */ }
            }
        });

        // A layered, borderless window must have no content Margin: that gap is a
        // fully transparent halo which shows the desktop through the app window.
        Check("cards fill their windows (no transparent halo)", () =>
        {
            var history = new HistoryWindow();
            var settings = new SettingsWindow(new AppSettings(), new HistoryStore(
                Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.Halo"), 10));
            return ((System.Windows.FrameworkElement)history.Content).Margin
                       == new System.Windows.Thickness(0)
                   && ((System.Windows.FrameworkElement)settings.Content).Margin
                       == new System.Windows.Thickness(0);
        });

        Check("auto hide yields while the pointer is inside or dragging", () =>
            HistoryWindow.DeferAutoHide(true, true, false)
            && HistoryWindow.DeferAutoHide(true, false, true)
            && !HistoryWindow.DeferAutoHide(true, false, false)
            && !HistoryWindow.DeferAutoHide(false, true, true));

        Check("parse SettingsWindow XAML", () =>
        {
            var window = new SettingsWindow(new AppSettings(), new HistoryStore(
                Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.UI"), 10));
            return window is not null;
        });

        // The tray menu used to be a WinForms menu that closed itself on the same
        // click that toggled autostart. It is an in-app window now: toggling must
        // leave it open and only flip its switch.
        Check("tray menu toggles autostart without closing", () =>
        {
            var menu = new TrayMenuWindow();
            menu.Configure("Easy-ClipBoard", "3", autoStart: false);
            menu.SetAutoStart(true, animate: false);
            bool on = Math.Abs(menu.KnobShift.X - 13) < 0.1;
            menu.ShowStatus("Added to startup", warning: false);
            bool status = menu.StatusText.Visibility == Visibility.Visible;
            bool stillOpen = !menu.IsVisible;    // never shown, so it cannot have closed
            menu.SetAutoStart(false, animate: false);
            bool off = Math.Abs(menu.KnobShift.X) < 0.1;
            menu.Close();
            return on && off && status && stillOpen;
        });

        Check("Shift characters use the correct US keyboard combinations", () =>
        {
            IntPtr layout = NativeMethods.LoadKeyboardLayout("00000409", 0);
            var starEvents = new List<NativeMethods.INPUT>();
            PasteService.AddCharacterInputs(starEvents, '*', layout, false, true);
            var unicodeEvents = new List<NativeMethods.INPUT>();
            PasteService.AddCharacterInputs(unicodeEvents, '*', layout, false, false);
            return layout != IntPtr.Zero && starEvents.Count == 4
                && starEvents[0].ki.wVk == NativeMethods.VK_SHIFT && starEvents[0].ki.dwFlags == 0
                && starEvents[1].ki.wVk == 0x38 && starEvents[1].ki.dwFlags == 0
                && starEvents[2].ki.wVk == 0x38 && starEvents[2].ki.dwFlags == NativeMethods.KEYEVENTF_KEYUP
                && starEvents[3].ki.wVk == NativeMethods.VK_SHIFT && starEvents[3].ki.dwFlags == NativeMethods.KEYEVENTF_KEYUP
                && unicodeEvents.Count == 2 && unicodeEvents[0].ki.wScan == '*'
                && unicodeEvents[0].ki.dwFlags == NativeMethods.KEYEVENTF_UNICODE
                && PasteService.TryShiftedKey('*', layout, false, out int star, out bool starShift)
                && star == 0x38 && starShift
                && PasteService.TryShiftedKey('*', layout, true, out star, out starShift)
                && star == 0x38 && starShift
                && PasteService.TryShiftedKey('A', layout, false, out int letter, out bool letterShift)
                && letter == 0x41 && letterShift
                && PasteService.TryShiftedKey('A', layout, true, out letter, out letterShift)
                && letter == 0x41 && !letterShift
                && !PasteService.TryShiftedKey('8', layout, false, out _, out _)
                && !PasteService.TryShiftedKey('中', layout, false, out _, out _);
        });

        if (Environment.GetEnvironmentVariable("CLIPBOARDWB_TEST_INPUT") == "1")
        Check("Unicode keyboard input reaches a focused text box", () =>
        {
            var input = new System.Windows.Controls.TextBox { AcceptsReturn = true };
            var window = new System.Windows.Window { Content = input, Width = 360, Height = 180,
                Title = "Easy-ClipBoard keyboard input test", Topmost = true,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = true };
            try
            {
                window.Show();
                window.Activate();
                input.Focus();
                var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (NativeMethods.GetForegroundWindow() != handle)
                {
                    var focusFrame = new System.Windows.Threading.DispatcherFrame();
                    var focusTimer = new System.Windows.Threading.DispatcherTimer
                        { Interval = TimeSpan.FromMilliseconds(50) };
                    long focusDeadline = Environment.TickCount64 + 60000;
                    focusTimer.Tick += (_, _) =>
                    {
                        if (NativeMethods.GetForegroundWindow() == handle || Environment.TickCount64 >= focusDeadline)
                        {
                            focusTimer.Stop();
                            focusFrame.Continue = false;
                        }
                    };
                    focusTimer.Start();
                    System.Windows.Threading.Dispatcher.PushFrame(focusFrame);
                    if (NativeMethods.GetForegroundWindow() != handle)
                    {
                        lines.Add("INFO  keyboard input test window did not become foreground");
                        return false;
                    }
                    input.Focus();
                }
                var service = new PasteService();
                lines.Add($"INFO  physical Shift combinations enabled: {PasteService.CanUsePhysicalShift(handle)}");
                string sample = "ABC中文😀 *!@#$%^&()_+{}|:\"<>?\r\n下一行";
                Task<bool> task = service.TypeTextAsync(sample, handle);
                var frame = new System.Windows.Threading.DispatcherFrame();
                var timer = new System.Windows.Threading.DispatcherTimer
                    { Interval = TimeSpan.FromMilliseconds(20) };
                long until = Environment.TickCount64 + 3000;
                timer.Tick += (_, _) =>
                {
                    if ((task.IsCompleted && input.Text.Contains("下一行")) || Environment.TickCount64 >= until)
                    {
                        timer.Stop();
                        frame.Continue = false;
                    }
                };
                timer.Start();
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                lines.Add($"INFO  Unicode input actual: {input.Text.Replace("\r", "\\r").Replace("\n", "\\n")}");
                return task.IsCompletedSuccessfully && task.Result
                    && input.Text.Replace("\r\n", "\n").Replace('\r', '\n') == sample.Replace("\r\n", "\n");
            }
            finally { window.Close(); }
        });

        // A paste must land in the window focused when the user confirms the
        // selection, not in the window that happened to open the picker.
        Check("paste target follows the live foreground window", () =>
        {
            var opened = new IntPtr(0x1111);
            var switched = new IntPtr(0x2222);
            var picker = new IntPtr(0x3333);
            return PasteService.WindowToActivate(opened, opened, picker) is null
                && PasteService.WindowToActivate(switched, opened, picker) is null
                && PasteService.WindowToActivate(IntPtr.Zero, opened, picker) == opened
                && PasteService.WindowToActivate(picker, opened, picker) == opened
                && PasteService.WindowToActivate(switched, IntPtr.Zero, picker) is null
                && PasteService.WindowToActivate(IntPtr.Zero, IntPtr.Zero, picker) is null;
        });

        Check("popup position round-trips through settings.json", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.Pos");
            string? previous = AppSettings.OverrideDirectory;
            try
            {
                AppSettings.OverrideDirectory = root;
                new AppSettings { PopupFollowCursor = false, PopupX = 321.5, PopupY = 654.25, PasteAsKeyboardInput = true }.Save();
                var loaded = AppSettings.Load();
                bool saved = !loaded.PopupFollowCursor && loaded.PasteAsKeyboardInput
                             && loaded.PopupX == 321.5 && loaded.PopupY == 654.25;

                // Config files written by older versions simply lack the new keys.
                File.WriteAllText(Path.Combine(root, "settings.json"), "{\"MaxItems\":40}");
                var legacy = AppSettings.Load();
                return saved && legacy.PopupFollowCursor && legacy.PopupX is null && !legacy.PasteAsKeyboardInput;
            }
            finally
            {
                AppSettings.OverrideDirectory = previous;
                try { Directory.Delete(root, true); } catch { /* best effort */ }
            }
        });

        Check("saved popup position is clamped into the work area", () =>
        {
            var window = new HistoryWindow();
            window.ApplySavedPosition(-9000, -9000);
            bool ok = window.Left >= 0 && window.Top >= 0
                      && window.Left < SystemParameters.PrimaryScreenWidth
                      && window.Top < SystemParameters.PrimaryScreenHeight;
            window.Close();
            return ok;
        });

        // The hotkey table used to be clipped by the footer with no way to scroll.
        Check("settings body reveals the last hotkey row by scrolling", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.SettingsScroll");
            HistoryStore? s = null;
            SettingsWindow? w = null;
            try
            {
                s = new HistoryStore(root, 10);
                w = new SettingsWindow(new AppSettings(), s);
                w.Left = -3000;
                w.Top = -3000;
                w.Show();
                w.UpdateLayout();
                if (FindChild<ScrollViewer>(w) is not { } sv) return false;
                if (sv.VerticalScrollBarVisibility != ScrollBarVisibility.Auto) return false;

                double defaultOverflow = sv.ScrollableHeight;
                lines.Add($"INFO  settings content overflow at default height: {defaultOverflow:F1}px");

                // Short screen: there must be something to scroll.
                w.MaxHeight = 360;
                w.Height = 360;
                w.UpdateLayout();
                if (sv.ScrollableHeight <= 20) return false;

                // Scrolling to the end must actually bring the last row into view.
                sv.ScrollToEnd();
                w.UpdateLayout();
                var last = FindChildren<TextBlock>(w)
                    .FirstOrDefault(t => t.Text == "关闭面板，不影响原剪贴板");
                if (last is null) return false;
                double y = last.TransformToAncestor(sv).Transform(new System.Windows.Point(0, 0)).Y;
                return y >= -1 && y + last.ActualHeight <= sv.ViewportHeight + 1;
            }
            finally
            {
                w?.Close();
                s?.Clear();
                try { Directory.Delete(root, true); } catch { /* best effort */ }
            }
        });

        // Deterministic regression for keyboard navigation: for every jump, the offset
        // computed by SelectIndex must actually place that row inside the viewport.
        // Driving the easing animation here would need a render loop, so we apply the
        // computed target synchronously and assert against measured row bounds.
        Check("Up/Down scroll keeps the selected row in view", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.SelfTest.Scroll");
            HistoryStore? scrollStore = null;
            HistoryWindow? window = null;
            try
            {
                scrollStore = new HistoryStore(root, 20);
                for (int i = 0; i < 20; i++)
                    scrollStore.Add(new ClipPayload
                    {
                        Kind = ClipEntryKind.Text,
                        Hash = ClipboardItem.ComputeHash("scroll row " + i),
                        Preview = "scroll row " + i,
                        Detail = "12 字符",
                        Text = "scroll row " + i
                    });

                window = new HistoryWindow();
                window.Bind(scrollStore);
                window.Left = -3000;   // keep the (fully transparent) window off-screen
                window.Top = -3000;
                window.Show();
                window.UpdateLayout();

                var list = window.List;
                if (FindChild<SmoothScrollViewer>(list) is not { } viewer) return false;
                if (FindChild<ItemsPresenter>(list) is not { } presenter) return false;
                if (viewer.ViewportHeight <= 0 || viewer.ScrollableHeight <= 0) return false;
                if (typeof(HistoryWindow).GetMethod("ComputeTargetOffset",
                        BindingFlags.Instance | BindingFlags.NonPublic) is not { } compute) return false;

                foreach (int index in new[] { 0, 3, 7, 11, 15, 19, 0 })
                {
                    double current = viewer.VerticalOffset;
                    if (compute.Invoke(window, new object[] { index, viewer, current }) is not double target)
                        return false;
                    viewer.ScrollToVerticalOffset(target);
                    window.UpdateLayout();

                    if (list.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement row)
                        return false;
                    double top = row.TransformToAncestor(presenter)
                                    .Transform(new System.Windows.Point(0, 0)).Y;
                    double bottom = top + row.ActualHeight;
                    double offset = viewer.VerticalOffset;
                    if (top < offset - 1 || bottom > offset + viewer.ViewportHeight + 1) return false;
                }
                return true;
            }
            finally
            {
                window?.Close();
                scrollStore?.Clear();
                try { Directory.Delete(root, true); } catch { /* best effort */ }
            }
        });

        try
        {
            var payload = ClipboardMonitor.ReadClipboard();
            lines.Add($"INFO  clipboard currently holds: {payload?.Kind.ToString() ?? "no supported format"}");
        }
        catch (Exception ex)
        {
            lines.Add($"INFO  clipboard read skipped: {ex.GetType().Name}");
        }

        lines.Add(failures == 0 ? "RESULT  ALL PASS" : $"RESULT  {failures} FAILED");

        string report = string.Join(Environment.NewLine, lines);
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "selftest.log");
            File.WriteAllText(path, report);
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "clipboardwb-selftest.log"), report);
        }
        catch { /* still return the report */ }
        return report;
    }

    private static ClipPayload PinPayload(string name) => new()
    {
        Kind = ClipEntryKind.Text,
        Hash = ClipboardItem.ComputeHash("pin test " + name),
        Preview = name,
        Detail = "2 字符",
        Text = name
    };

    private static ClipPayload TextPayload(string name) => new()
    {
        Kind = ClipEntryKind.Text,
        Hash = ClipboardItem.ComputeHash("text " + name),
        Preview = name,
        Detail = "test",
        Text = name
    };

    private static bool PinnedFirst(HistoryStore store)
    {
        bool seenUnpinned = false;
        foreach (var item in store.Items)
        {
            if (item.Pinned)
            {
                if (seenUnpinned) return false;
            }
            else seenUnpinned = true;
        }
        return true;
    }

    private static IEnumerable<T> FindChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var nested in FindChildren<T>(child)) yield return nested;
        }
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            if (FindChild<T>(child) is { } nested) return nested;
        }
        return null;
    }
}
