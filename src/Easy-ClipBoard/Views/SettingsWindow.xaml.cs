using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using EasyClipBoard.Services;

namespace EasyClipBoard.Views;

internal partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly HistoryStore _store;
    private readonly DispatcherTimer _statusTimer;
    private bool _ready;

    public SettingsWindow(AppSettings settings, HistoryStore store)
    {
        InitializeComponent();
        _settings = settings;
        _store = store;

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        _statusTimer.Tick += (_, _) => { _statusTimer.Stop(); StatusText.Text = ""; };

        // Keep the whole card on screen on small/short displays; the body scrolls.
        MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 36);
        if (Height > MaxHeight) Height = MaxHeight;

        Loaded += (_, _) =>
        {
            MaxSlider.Value = _settings.MaxItems;
            MaxValue.Text = Loc.Format("Settings.MaxItemsValue", _settings.MaxItems);
            StoragePath.Text = _store.DataDirectory;
            StoragePath.ToolTip = _store.DataDirectory;
            AutoStartBox.IsChecked = _settings.AutoStart;
            FollowCursorBox.IsChecked = _settings.PopupFollowCursor;
            KeyboardInputBox.IsChecked = _settings.PasteAsKeyboardInput;
            UpdateLanguageButtons();
            _ready = true;

            var grid = (Grid)Content;
            grid.Opacity = 0;
            CardScale.ScaleX = CardScale.ScaleY = 0.99;
            var duration = TimeSpan.FromMilliseconds(230);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            grid.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
            CardScale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(0.99, 1, duration) { EasingFunction = ease });
            CardScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.99, 1, duration) { EasingFunction = ease });
        };

        // Dragging the history panel can switch the mode behind this window's back.
        Activated += (_, _) =>
        {
            if (_ready) FollowCursorBox.IsChecked = _settings.PopupFollowCursor;
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        int dark = 1;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE,
                                            ref dark, sizeof(int));
        int round = 2;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
                                            ref round, sizeof(int));
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void MaxSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        int value = (int)e.NewValue;
        MaxValue.Text = Loc.Format("Settings.MaxItemsValue", value);
        _settings.MaxItems = value;
        _store.ApplyMaxItems(value);
        _settings.Save();
    }

    private void AutoStart_Click(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        bool enable = AutoStartBox.IsChecked == true;
        bool ok = AppSettings.SetAutoStart(enable);
        _settings.AutoStart = ok ? enable : AppSettings.IsAutoStartEnabled();
        AutoStartBox.IsChecked = _settings.AutoStart;
        _settings.Save();
        Status(Loc.T(ok ? (enable ? "Status.AutoStartOn" : "Status.AutoStartOff") : "Status.AutoStartDenied"));
    }

    private void FollowCursor_Click(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.PopupFollowCursor = FollowCursorBox.IsChecked == true;
        if (_settings.PopupFollowCursor)
        {
            _settings.PopupX = null;
            _settings.PopupY = null;
        }
        _settings.Save();
        Status(Loc.T(_settings.PopupFollowCursor ? "Status.FollowCursor" : "Status.FixedPosition"));
    }

    private void KeyboardInput_Click(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.PasteAsKeyboardInput = KeyboardInputBox.IsChecked == true;
        _settings.Save();
        Status(Loc.T(_settings.PasteAsKeyboardInput ? "Status.KeyboardOn" : "Status.KeyboardOff"));
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        int count = _store.Items.Count;
        _store.Clear();
        Status(count > 0 ? Loc.Format("Status.Cleared", count) : Loc.T("Status.AlreadyEmpty"));
    }

    private void Language_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string code }) return;
        _settings.Language = code;
        _settings.Save();

        Loc.Apply(code);
        UpdateLanguageButtons();
        MaxValue.Text = Loc.Format("Settings.MaxItemsValue", _settings.MaxItems);
        Status(Loc.T("Settings.LanguageHint"));

        (System.Windows.Application.Current as EasyClipBoard.App)?.RefreshLanguage();
    }

    private void UpdateLanguageButtons()
    {
        var active = (System.Windows.Media.Brush)FindResource("AccentGradient");
        var idle = (System.Windows.Media.Brush)FindResource("SubtleFill");
        foreach (var (button, code) in new[]
                 {
                     (LangAutoButton, Loc.Auto),
                     (LangZhButton, Loc.Chinese),
                     (LangEnButton, Loc.English)
                 })
        {
            bool on = string.Equals(_settings.Language, code, StringComparison.OrdinalIgnoreCase);
            button.Background = on ? active : idle;
            button.Foreground = on
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x15, 0x16, 0x1A))
                : (System.Windows.Media.Brush)FindResource("TextSecondary");
        }
    }

    /// <summary>Used by the off-screen screenshot mode to prove the last card is reachable.</summary>
    public void ScrollToEnd() => BodyScroll.ScrollToEnd();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = _store.DataDirectory,
                UseShellExecute = true
            });
        }
        catch { Status(Loc.T("Settings.OpenFolderFailed")); }
    }

    private async void ImportHistory_Click(object sender, RoutedEventArgs e)
    {
        ImportHistoryButton.IsEnabled = false;
        Status(Loc.T("Settings.Importing"));
        try
        {
            var result = await SystemClipboardHistory.ImportAsync(_store);
            Status(result.Ok
                ? Loc.Format("Settings.Imported", result.Added)
                : Loc.Format("Settings.ImportFailed", result.Error ?? ""));
        }
        finally
        {
            ImportHistoryButton.IsEnabled = true;
        }
    }

    private void Status(string message)
    {
        StatusText.Text = message;
        _statusTimer.Stop();
        _statusTimer.Start();
    }
}
