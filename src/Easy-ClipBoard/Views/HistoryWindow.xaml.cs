using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using EasyClipBoard.Models;
using EasyClipBoard.Services;

namespace EasyClipBoard.Views;

internal partial class HistoryWindow : Window
{
    private static readonly System.Windows.Media.Brush SearchBorderIdle = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
    private static readonly System.Windows.Media.Brush SearchBorderActive = new SolidColorBrush(Color.FromArgb(0x70, 0x9A, 0x8B, 0xFF));
    private static readonly System.Windows.Media.Brush SearchFillIdle = new SolidColorBrush(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF));
    private static readonly System.Windows.Media.Brush SearchFillActive = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));

    private readonly DispatcherTimer _hideTimer;
    private HistoryStore? _store;
    private ICollectionView? _view;
    private string _query = "";
    private SmoothScrollViewer? _scroller;
    private bool _dragging;
    private double _dragX, _dragY, _dragLeft, _dragTop;

    /// <summary>True while the picker is logically open (independent of fade-out).</summary>
    public bool IsOpen { get; private set; }

    public event Action<int>? ItemChosen;
    public event Action? CloseRequested;
    public event Action<ClipboardItem>? PinToggled;

    /// <summary>Raised for pointer activity so the owner can restart the idle timer.</summary>
    public event Action? UserActivity;

    /// <summary>Raised after the user drags the header; carries the new DIP origin.</summary>
    public event Action<double, double>? PositionChanged;

    /// <summary>True while the search box owns the real keyboard focus.</summary>
    public bool IsSearchActive { get; private set; }

    /// <summary>Window that had focus before search; used as paste target and restored on exit.</summary>
    public IntPtr SearchReturnTarget { get; private set; }

    public HistoryWindow()
    {
        InitializeComponent();
        _hideTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(135)
        };
        _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); Hide(); };

        // Mouse interaction must have the same idle-reset behavior as keyboard navigation.
        // MouseLeave also restarts the timer, giving the user a full idle interval after
        // the pointer exits instead of letting an already-running timer close the popup.
        MouseEnter += (_, _) => NotifyUserActivity();
        MouseLeave += (_, _) => NotifyUserActivity();
        PreviewMouseDown += (_, _) => NotifyUserActivity();
        PreviewMouseWheel += (_, _) => NotifyUserActivity();

        // Search activates the window for real keyboard input; clicking elsewhere
        // deactivates it, which means the user is done with the picker.
        Deactivated += (_, _) =>
        {
            if (!IsSearchActive) return;
            EndSearch(restoreFocus: false);
            HidePopup();
        };
    }

    /// <summary>Whether the idle timer should wait instead of hiding the popup.</summary>
    public bool ShouldStayOpenForPointer => DeferAutoHide(IsOpen, IsMouseOver, IsMouseCaptured);

    internal static bool DeferAutoHide(bool isOpen, bool isMouseOver, bool isMouseCaptured) =>
        isOpen && (isMouseOver || isMouseCaptured);

    private void NotifyUserActivity()
    {
        if (IsOpen) UserActivity?.Invoke();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        int style = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE,
            style | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);

        int dark = 1;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE,
                                            ref dark, sizeof(int));
        int round = 2; // DWMWCP_ROUND
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
                                            ref round, sizeof(int));
    }

    public void Bind(HistoryStore store)
    {
        _store = store;
        List.ItemsSource = store.Items;
        _view = CollectionViewSource.GetDefaultView(store.Items);
        _view.Filter = RowMatchesQuery;
        store.Changed += RefreshMeta;
        RefreshMeta();
        UpdateSearchChrome();
    }

    /// <summary>Re-render language-dependent strings after a live language switch.</summary>
    public void RefreshLanguage()
    {
        RefreshMeta();
        UpdateSearchChrome();
    }

    public int SelectedIndex => List.SelectedIndex;

    /// <summary>The actual row behind the current selection (after filtering).</summary>
    public ClipboardItem? SelectedItem => List.SelectedItem as ClipboardItem;

    public int ItemCount => List.Items.Count;

    public void RefreshMeta()
    {
        int count = List.Items.Count;
        int total = _store?.Items.Count ?? count;
        CountText.Text = count == total
            ? Loc.Format("History.Count", count)
            : Loc.Format("History.CountFiltered", count, total);
        EmptyHint.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = Loc.T(total == 0 ? "History.EmptyTitle" : "History.NoMatchTitle");
        EmptySubtitle.Text = Loc.T(total == 0 ? "History.EmptySubtitle" : "History.NoMatchSubtitle");

        if (string.IsNullOrWhiteSpace(_query))
        {
            _store?.RefreshIndices();
        }
        else
        {
            // Number the visible rows 1..N so the digit shortcuts match the screen.
            int i = 1;
            foreach (ClipboardItem row in List.Items)
            {
                row.Index = i++;
                row.RefreshComputed();
            }
        }
    }

    // ---- search ------------------------------------------------------------
    //
    // The picker normally never activates (WS_EX_NOACTIVATE) so it cannot steal
    // focus from the app being typed into. A text box cannot accept keystrokes in
    // that state, so search temporarily drops the flag, activates the window and
    // hands the keyboard to SearchBox — that also makes the IME work. Leaving
    // search restores the previous foreground window and the no-activate flag.

    public void BeginSearch()
    {
        if (IsSearchActive)
        {
            SearchBox.Focus();
            Keyboard.Focus(SearchBox);
            return;
        }

        IntPtr foreground = NativeMethods.GetForegroundWindow();
        IntPtr self = new WindowInteropHelper(this).Handle;
        SearchReturnTarget = foreground == self ? IntPtr.Zero : foreground;
        IsSearchActive = true;
        SearchBox.IsHitTestVisible = true;
        SetNoActivate(false);
        Activate();
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) NativeMethods.SetForegroundWindow(hwnd);
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
        SearchBox.SelectAll();
        UpdateSearchChrome();
        NotifyUserActivity();
    }

    public void EndSearch(bool restoreFocus = true)
    {
        if (!IsSearchActive) return;
        IsSearchActive = false;
        SearchBox.Text = "";
        SearchBox.IsHitTestVisible = false;
        SetNoActivate(true);
        UpdateSearchChrome();
        if (restoreFocus && SearchReturnTarget != IntPtr.Zero)
            RestoreForeground(SearchReturnTarget);
        SearchReturnTarget = IntPtr.Zero;
    }

    /// <summary>
    /// SetForegroundWindow is refused unless the calling thread owns the foreground.
    /// Sharing the input queue for the duration of the call makes the hand-off work
    /// even though the picker was activated only moments ago.
    /// </summary>
    private static void RestoreForeground(IntPtr target)
    {
        if (target == IntPtr.Zero) return;
        uint targetThread = NativeMethods.GetWindowThreadProcessId(target, out _);
        uint currentThread = NativeMethods.GetCurrentThreadId();
        bool attached = false;
        try
        {
            if (targetThread != 0 && targetThread != currentThread)
                attached = NativeMethods.AttachThreadInput(currentThread, targetThread, true);
            NativeMethods.SetForegroundWindow(target);
        }
        finally
        {
            if (attached)
                NativeMethods.AttachThreadInput(currentThread, targetThread, false);
        }
    }

    /// <summary>Programmatic query (self-test); goes through TextChanged like real typing.</summary>
    public void SetQuery(string text) => SearchBox.Text = text ?? "";

    private void SetNoActivate(bool enabled)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int style = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
        int next = enabled
            ? style | NativeMethods.WS_EX_NOACTIVATE
            : style & ~NativeMethods.WS_EX_NOACTIVATE;
        if (next != style) NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, next);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _query = SearchBox.Text;
        UpdateSearchChrome();
        _view?.Refresh();
        RefreshMeta();
        if (List.Items.Count > 0) SelectIndex(0, animate: false);
        else List.SelectedIndex = -1;
        NotifyUserActivity();
    }

    private void SearchBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // IME is disabled on the box, but keep the fallback so control keys still
        // work if Windows routes a key through the input processor.
        Key key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        switch (key)
        {
            case Key.Escape:
                EndSearch();
                e.Handled = true;
                break;

            case Key.Enter:
                if (List.SelectedIndex >= 0)
                {
                    int index = List.SelectedIndex;
                    EndSearch();
                    ItemChosen?.Invoke(index);
                    HidePopup();
                }
                e.Handled = true;
                break;

            case Key.Up:
                MoveSelection(-1);
                e.Handled = true;
                break;

            case Key.Down:
                MoveSelection(1);
                e.Handled = true;
                break;
        }
    }

    private void MoveSelection(int delta)
    {
        int count = List.Items.Count;
        if (count == 0) return;
        int index = List.SelectedIndex < 0 ? 0 : (List.SelectedIndex + delta + count) % count;
        SelectIndex(index);
        NotifyUserActivity();
    }

    private void UpdateSearchChrome()
    {
        bool empty = string.IsNullOrEmpty(_query);
        SearchHint.Text = Loc.T(IsSearchActive ? "Search.Placeholder" : "Search.Idle");
        SearchHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        SearchBar.BorderBrush = IsSearchActive ? SearchBorderActive : SearchBorderIdle;
        SearchBar.Background = IsSearchActive ? SearchFillActive : SearchFillIdle;
        ClearSearchButton.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
    }

    private bool RowMatchesQuery(object obj)
    {
        if (string.IsNullOrWhiteSpace(_query)) return true;
        return obj is ClipboardItem row
               && (Contains(row.Preview) || Contains(row.Text) || Contains(row.Detail)
                   || row.Files?.Any(Contains) == true);
    }

    private bool Contains(string? value) =>
        value is not null && value.Contains(_query, StringComparison.OrdinalIgnoreCase);

    private void SearchBar_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (FindParent<Button>(e.OriginalSource as DependencyObject) is not null) return;
        BeginSearch();
        e.Handled = true;
        NotifyUserActivity();
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = "";
        BeginSearch();       // keep the keyboard in the box
        e.Handled = true;
    }

    public void ShowPopup()
    {
        _hideTimer.Stop();
        IsOpen = true;
        RefreshMeta();

        if (!IsVisible) Show();
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOWNOACTIVATE);
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE |
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

        Animate(true);
    }

    public void HidePopup()
    {
        if (!IsOpen) return;
        if (IsSearchActive) EndSearch();   // restore the previous foreground window
        IsOpen = false;
        Animate(false);
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void Animate(bool show)
    {
        Root.BeginAnimation(UIElement.OpacityProperty,
            Ease(show ? 0 : Root.Opacity, show ? 1 : 0, show ? 170 : 120));
        RootScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            Ease(show ? 0.99 : RootScale.ScaleX, show ? 1 : 0.995, show ? 250 : 120));
        RootScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            Ease(show ? 0.99 : RootScale.ScaleY, show ? 1 : 0.995, show ? 250 : 120));
        RootShift.BeginAnimation(TranslateTransform.YProperty,
            Ease(show ? 8 : RootShift.Y, 0, show ? 250 : 120));
    }

    private static DoubleAnimation Ease(double from, double to, int ms) => new()
    {
        From = from,
        To = to,
        Duration = TimeSpan.FromMilliseconds(ms),
        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
    };

    private double DeviceScale =>
        PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;

    /// <summary>Work area (DIPs) of the monitor containing the given DIP point.</summary>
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

    /// <summary>Position the card next to the cursor, clamped to the monitor work area.</summary>
    public void PositionNearCursor()
    {
        NativeMethods.GetCursorPos(out var point);
        double scale = DeviceScale;
        double cx = point.X * scale, cy = point.Y * scale;
        var (left, top, right, bottom) = WorkArea(cx, cy);

        double x = cx + 18;
        double y = cy - 44;
        if (x + Width > right - 12) x = cx - Width - 18;
        if (x < left + 12) x = left + 12;
        if (y + Height > bottom - 12) y = bottom - Height - 12;
        if (y < top + 12) y = top + 12;

        Left = x;
        Top = y;
    }

    /// <summary>Reuse the origin the user dragged the panel to.</summary>
    public void ApplySavedPosition(double x, double y)
    {
        Left = x;
        Top = y;
        ClampToWorkArea();
    }

    private void ClampToWorkArea()
    {
        var (left, top, right, bottom) = WorkArea(Left, Top);
        double minX = left + 12, minY = top + 12;
        Left = Math.Clamp(Left, minX, Math.Max(minX, right - Width - 12));
        Top = Math.Clamp(Top, minY, Math.Max(minY, bottom - Height - 12));
    }

    // The window is WS_EX_NOACTIVATE, so DragMove / WM_SYSCOMMAND is unreliable.
    // Track the physical cursor instead: it never drifts as the window itself moves.
    private void Header_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (FindParent<Button>(e.OriginalSource as DependencyObject) is not null) return;
        NativeMethods.GetCursorPos(out var pt);
        double scale = DeviceScale;
        _dragX = pt.X * scale;
        _dragY = pt.Y * scale;
        _dragLeft = Left;
        _dragTop = Top;
        _dragging = true;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnPreviewMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        NotifyUserActivity();
        if (_dragging)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndDrag();
            }
            else
            {
                NativeMethods.GetCursorPos(out var pt);
                double scale = DeviceScale;
                Left = _dragLeft + (pt.X * scale - _dragX);
                Top = _dragTop + (pt.Y * scale - _dragY);
                e.Handled = true;
            }
        }
        base.OnPreviewMouseMove(e);
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_dragging) EndDrag(notify: true);
        base.OnPreviewMouseLeftButtonUp(e);
    }

    private void EndDrag(bool notify = false)
    {
        if (!_dragging) return;
        _dragging = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (!notify) return;
        ClampToWorkArea();
        PositionChanged?.Invoke(Left, Top);
    }

    /// <summary>
    /// Select a row and keep it inside the viewport. We deliberately do not rely on
    /// ListBox.ScrollIntoView: this window never takes focus and uses physical (pixel)
    /// scrolling, a combination where ScrollIntoView silently does nothing. Instead the
    /// target offset is derived from the row's real measured bounds and eased into place.
    /// </summary>
    public void SelectIndex(int index, bool animate = true)
    {
        if (List.Items.Count == 0) return;
        index = Math.Clamp(index, 0, List.Items.Count - 1);

        var viewer = EnsureScroller();
        if (List.SelectedIndex != index) List.SelectedIndex = index;
        if (viewer is null) return;

        viewer.CancelAnimation();
        if (!animate)
        {
            // Reopening the picker always starts from the top, with no trailing animation.
            viewer.ScrollToVerticalOffset(0);
            return;
        }

        List.UpdateLayout();
        double current = viewer.VerticalOffset;
        double? target = ComputeTargetOffset(index, viewer, current);
        if (target is null || Math.Abs(target.Value - current) < 0.5) return;
        viewer.AnimateTo(target.Value);
    }

    private double? ComputeTargetOffset(int index, SmoothScrollViewer viewer, double current)
    {
        // Coordinates relative to ItemsPresenter are content coordinates, i.e. unaffected
        // by the current scroll offset, so they can be compared with VerticalOffset directly.
        if (FindVisualChild<ItemsPresenter>(List) is not { } presenter) return null;
        if (List.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement row) return null;

        double viewport = viewer.ViewportHeight;
        if (viewport <= 0) return null;

        double top = row.TransformToAncestor(presenter).Transform(new System.Windows.Point(0, 0)).Y;
        double bottom = top + row.ActualHeight;

        const double edge = 10; // keep a little breathing room around the selected row
        double target = current;
        if (top < current + edge)
            target = top - edge;
        else if (bottom > current + viewport - edge)
            target = bottom - viewport + edge;

        return Math.Clamp(target, 0, Math.Max(0, viewer.ScrollableHeight));
    }

    private SmoothScrollViewer? EnsureScroller()
    {
        if (_scroller is not null) return _scroller;
        List.ApplyTemplate();
        _scroller = FindVisualChild<SmoothScrollViewer>(List);
        return _scroller;
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            var nested = FindVisualChild<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }

    private static T? FindParent<T>(DependencyObject? node) where T : DependencyObject
    {
        while (node is not null)
        {
            if (node is T match) return match;
            node = node is Visual || node is System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);
        }
        return null;
    }

    private void List_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var origin = e.OriginalSource as DependencyObject;
        if (FindParent<Button>(origin) is not null) return; // the pin button owns its click

        var container = FindParent<ListBoxItem>(origin);
        if (container is null) return;
        int index = List.ItemContainerGenerator.IndexFromContainer(container);
        if (index < 0) return;

        SelectIndex(index);
        if (e.ClickCount >= 2 && index < List.Items.Count)
        {
            ItemChosen?.Invoke(index);
            HidePopup();
        }
    }

    private void PinButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ClipboardItem item }) PinToggled?.Invoke(item);
        // A focused pin button would swallow Enter, which in search mode means
        // "paste the selected row" — hand the keyboard straight back.
        if (IsSearchActive) SearchBox.Focus();
        e.Handled = true;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        CloseRequested?.Invoke();
        HidePopup();
    }
}
