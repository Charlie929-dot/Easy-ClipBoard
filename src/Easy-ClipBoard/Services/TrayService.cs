using System.IO;
using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using WinForms = System.Windows.Forms;

namespace EasyClipBoard.Services;

/// <summary>System tray presence with a custom, rounded dark context menu.</summary>
internal sealed class TrayService : IDisposable
{
    private enum TrayIcon
    {
        Open,
        Settings,
        Clear,
        Exit,
        ToggleOff,
        ToggleOn
    }

    private readonly WinForms.NotifyIcon _icon;
    private readonly WinForms.ContextMenuStrip _menu;
    private readonly WinForms.ToolStripLabel _countItem;
    private readonly WinForms.ToolStripMenuItem _openItem;
    private readonly WinForms.ToolStripMenuItem _settingsItem;
    private readonly WinForms.ToolStripMenuItem _clearItem;
    private readonly WinForms.ToolStripMenuItem _exitItem;
    private readonly WinForms.ToolStripMenuItem _autoStartItem;
    private readonly Drawing.Image _toggleOff;
    private readonly Drawing.Image _toggleOn;
    private readonly List<Drawing.Image> _icons = new();
    private bool _disposed;

    public event Action? OpenRequested;
    public event Action? SettingsRequested;
    public event Action? ClearRequested;
    public event Action? ExitRequested;
    public event Action<bool>? AutoStartChanged;

    public TrayService()
    {
        _menu = new WinForms.ContextMenuStrip
        {
            ShowImageMargin = true,
            ShowCheckMargin = false,
            Font = new Drawing.Font("Microsoft YaHei UI", 9f),
            Renderer = new TrayMenuRenderer(),
            BackColor = Palette.Surface,
            ForeColor = Palette.Text,
            Padding = new WinForms.Padding(5, 6, 5, 6),
            MinimumSize = new Drawing.Size(252, 0),
            ImageScalingSize = new Drawing.Size(18, 18)
        };
        _menu.SizeChanged += (_, _) => ApplyRoundedRegion(_menu);
        _menu.Opening += (_, _) => ApplyRoundedRegion(_menu);

        _countItem = new WinForms.ToolStripLabel
        {
            AutoSize = false,
            Width = 240,
            Height = 28,
            Margin = new WinForms.Padding(2, 1, 2, 1),
            Padding = new WinForms.Padding(8, 0, 4, 0),
            TextAlign = Drawing.ContentAlignment.MiddleLeft,
            Font = new Drawing.Font("Microsoft YaHei UI", 8f, Drawing.FontStyle.Bold),
            ForeColor = Palette.Muted
        };
        _menu.Items.Add(_countItem);
        _menu.Items.Add(Separator());

        _openItem = Item(Loc.T("Tray.Open"), MakeIcon(TrayIcon.Open), (_, _) => OpenRequested?.Invoke());
        _openItem.ShortcutKeyDisplayString = Loc.T("Tray.OpenShortcut");
        _openItem.ShowShortcutKeys = true;
        _menu.Items.Add(_openItem);
        _settingsItem = Item(Loc.T("Tray.Settings"), MakeIcon(TrayIcon.Settings), (_, _) => SettingsRequested?.Invoke());
        _menu.Items.Add(_settingsItem);
        _clearItem = Item(Loc.T("Tray.Clear"), MakeIcon(TrayIcon.Clear), (_, _) => ClearRequested?.Invoke(), "danger");
        _menu.Items.Add(_clearItem);
        _menu.Items.Add(Separator());

        _toggleOff = MakeIcon(TrayIcon.ToggleOff);
        _toggleOn = MakeIcon(TrayIcon.ToggleOn);
        _autoStartItem = Item(Loc.T("Tray.AutoStart"), _toggleOff);
        _autoStartItem.Click += (_, _) =>
        {
            _autoStartItem.Checked = !_autoStartItem.Checked;
            AutoStartChanged?.Invoke(_autoStartItem.Checked);
        };
        _autoStartItem.CheckOnClick = false;
        _menu.Items.Add(_autoStartItem);
        _menu.Items.Add(Separator());
        _exitItem = Item(Loc.T("Tray.Exit"), MakeIcon(TrayIcon.Exit), (_, _) => ExitRequested?.Invoke());
        _menu.Items.Add(_exitItem);

        string iconPath = Path.Combine(AppContext.BaseDirectory, "app.ico");
        _icon = new WinForms.NotifyIcon
        {
            Icon = File.Exists(iconPath)
                ? new Drawing.Icon(iconPath)
                : Drawing.SystemIcons.Application,
            Text = Loc.T("Tray.TipEmpty"),
            ContextMenuStrip = _menu,
            Visible = true
        };
        // Left click opens the history panel directly; settings live in the right-click menu.
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) OpenRequested?.Invoke();
        };
    }

    private static WinForms.ToolStripSeparator Separator() => new()
    {
        AutoSize = false,
        Width = 240,
        Height = 8,
        Margin = new WinForms.Padding(0, 2, 0, 2)
    };

    private static WinForms.ToolStripMenuItem Item(
        string text,
        Drawing.Image image,
        EventHandler? onClick = null,
        string? tag = null)
    {
        var item = new WinForms.ToolStripMenuItem(text, image)
        {
            AutoSize = false,
            Width = 240,
            Height = 34,
            Margin = new WinForms.Padding(1, 1, 1, 1),
            Padding = new WinForms.Padding(6, 0, 7, 0),
            ForeColor = Palette.Text,
            TextImageRelation = WinForms.TextImageRelation.ImageBeforeText,
            ImageAlign = Drawing.ContentAlignment.MiddleLeft,
            TextAlign = Drawing.ContentAlignment.MiddleLeft,
            Tag = tag
        };
        if (onClick is not null) item.Click += onClick;
        return item;
    }

    private Drawing.Image MakeIcon(TrayIcon kind)
    {
        var bitmap = new Drawing.Bitmap(20, 20);
        using (Drawing.Graphics g = Drawing.Graphics.FromImage(bitmap))
        {
            g.Clear(Drawing.Color.Transparent);
            g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
            using var pen = new Drawing.Pen(Palette.Icon, 1.55f);
            using var accentPen = new Drawing.Pen(Palette.Accent, 1.55f);
            using var brush = new Drawing.SolidBrush(Palette.Icon);
            using var accentBrush = new Drawing.SolidBrush(Palette.Accent);

            switch (kind)
            {
                case TrayIcon.Open:
                    g.DrawRectangle(pen, 5, 4, 10, 13);
                    g.DrawRectangle(pen, 7, 2, 6, 3);
                    g.DrawLine(pen, 8, 9, 12, 9);
                    g.DrawLine(pen, 8, 12, 12, 12);
                    break;

                case TrayIcon.Settings:
                    g.DrawLine(pen, 3, 6, 17, 6);
                    g.DrawLine(pen, 3, 10, 17, 10);
                    g.DrawLine(pen, 3, 14, 17, 14);
                    g.FillEllipse(accentBrush, 7, 4.4f, 3.2f, 3.2f);
                    g.FillEllipse(brush, 12, 8.4f, 3.2f, 3.2f);
                    g.FillEllipse(brush, 6, 12.4f, 3.2f, 3.2f);
                    break;

                case TrayIcon.Clear:
                    g.DrawLine(pen, 4, 6, 16, 6);
                    g.DrawLine(pen, 8, 6, 8, 4);
                    g.DrawLine(pen, 12, 6, 12, 4);
                    g.DrawRectangle(pen, 5, 7, 10, 10);
                    g.DrawLine(pen, 8.5f, 9, 8.5f, 15);
                    g.DrawLine(pen, 11.5f, 9, 11.5f, 15);
                    break;

                case TrayIcon.Exit:
                    g.DrawRectangle(pen, 3, 3, 10, 14);
                    g.DrawLine(accentPen, 10, 10, 17, 10);
                    g.DrawLine(accentPen, 14, 7, 17, 10);
                    g.DrawLine(accentPen, 14, 13, 17, 10);
                    break;

                case TrayIcon.ToggleOff:
                case TrayIcon.ToggleOn:
                    {
                        var track = new Drawing.Rectangle(1, 5, 18, 10);
                        using (var path = RoundedRectangle(track, 5))
                        {
                            var fill = kind == TrayIcon.ToggleOn ? accentBrush : brush;
                            g.FillPath(fill, path);
                            g.DrawPath(kind == TrayIcon.ToggleOn ? accentPen : pen, path);
                        }
                        float knobX = kind == TrayIcon.ToggleOn ? 12 : 3;
                        using var knob = new Drawing.SolidBrush(Drawing.Color.White);
                        g.FillEllipse(knob, knobX, 7, 6, 6);
                        break;
                    }
            }
        }

        _icons.Add(bitmap);
        return bitmap;
    }

    public void SetAutoStartChecked(bool value)
    {
        _autoStartItem.Checked = value;
        _autoStartItem.Image = value ? _toggleOn : _toggleOff;
    }

    public void SetCount(int count)
    {
        _countItem.Text = Loc.Format("Tray.CountLabel", count);
        _icon.Text = count > 0
            ? Loc.Format("Tray.Tip", count)
            : Loc.T("Tray.TipEmpty");
    }

    /// <summary>Re-apply menu and tooltip text after a live language switch.</summary>
    public void RefreshLanguage(int count)
    {
        _openItem.Text = Loc.T("Tray.Open");
        _openItem.ShortcutKeyDisplayString = Loc.T("Tray.OpenShortcut");
        _settingsItem.Text = Loc.T("Tray.Settings");
        _clearItem.Text = Loc.T("Tray.Clear");
        _autoStartItem.Text = Loc.T("Tray.AutoStart");
        _exitItem.Text = Loc.T("Tray.Exit");
        SetCount(count);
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
        _icon.Visible = false;
        foreach (Drawing.Image image in _icons) image.Dispose();
        _icons.Clear();
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
    }

    private static void ApplyRoundedRegion(WinForms.ContextMenuStrip menu)
    {
        if (menu.Width < 2 || menu.Height < 2) return;
        using var path = RoundedRectangle(
            new Drawing.Rectangle(0, 0, menu.Width - 1, menu.Height - 1), 11);
        var region = new Drawing.Region(path);
        Drawing.Region? previous = menu.Region;
        menu.Region = region;
        previous?.Dispose();
    }

    private static Drawing2D.GraphicsPath RoundedRectangle(Drawing.Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new Drawing2D.GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static class Palette
    {
        public static readonly Drawing.Color Surface = Drawing.Color.FromArgb(22, 26, 39);
        public static readonly Drawing.Color Hover = Drawing.Color.FromArgb(43, 45, 70);
        public static readonly Drawing.Color HoverEdge = Drawing.Color.FromArgb(87, 79, 128);
        public static readonly Drawing.Color Edge = Drawing.Color.FromArgb(55, 61, 82);
        public static readonly Drawing.Color Text = Drawing.Color.FromArgb(234, 238, 250);
        public static readonly Drawing.Color Muted = Drawing.Color.FromArgb(140, 150, 173);
        public static readonly Drawing.Color Disabled = Drawing.Color.FromArgb(95, 103, 123);
        public static readonly Drawing.Color Icon = Drawing.Color.FromArgb(178, 187, 208);
        public static readonly Drawing.Color Accent = Drawing.Color.FromArgb(165, 148, 255);
        public static readonly Drawing.Color Danger = Drawing.Color.FromArgb(255, 158, 170);
    }

    private sealed class TrayMenuRenderer : WinForms.ToolStripProfessionalRenderer
    {
        public TrayMenuRenderer() : base(new DarkColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(WinForms.ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Palette.Surface);
        }

        protected override void OnRenderToolStripBorder(WinForms.ToolStripRenderEventArgs e)
        {
            var bounds = new Drawing.Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            e.Graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
            using var path = RoundedRectangle(bounds, 11);
            using var pen = new Drawing.Pen(Palette.Edge, 1f);
            e.Graphics.DrawPath(pen, path);
        }

        protected override void OnRenderImageMargin(WinForms.ToolStripRenderEventArgs e)
        {
            using var brush = new Drawing.SolidBrush(Palette.Surface);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderMenuItemBackground(WinForms.ToolStripItemRenderEventArgs e)
        {
            if (e.Item is WinForms.ToolStripSeparator or WinForms.ToolStripLabel) return;
            if (!e.Item.Selected || !e.Item.Enabled) return;

            var bounds = new Drawing.Rectangle(3, 1, Math.Max(0, e.Item.Width - 6),
                Math.Max(0, e.Item.Height - 2));
            if (bounds.Width < 2 || bounds.Height < 2) return;

            e.Graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
            using (var path = RoundedRectangle(bounds, 7))
            using (var brush = new Drawing.SolidBrush(Palette.Hover))
            {
                e.Graphics.FillPath(brush, path);
            }
            using var pen = new Drawing.Pen(Palette.HoverEdge, 1f);
            using var edge = RoundedRectangle(bounds, 7);
            e.Graphics.DrawPath(pen, edge);
        }

        protected override void OnRenderItemText(WinForms.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item switch
            {
                WinForms.ToolStripLabel => Palette.Muted,
                _ when !e.Item.Enabled => Palette.Disabled,
                _ when e.Item.Tag as string == "danger" => Palette.Danger,
                _ when e.Item.Selected => Drawing.Color.White,
                _ => Palette.Text
            };
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(WinForms.ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var pen = new Drawing.Pen(Palette.Edge, 1f);
            e.Graphics.DrawLine(pen, 14, y, Math.Max(15, e.Item.Width - 14), y);
        }
    }

    private sealed class DarkColorTable : WinForms.ProfessionalColorTable
    {
        public override Drawing.Color MenuBorder => Palette.Edge;
        public override Drawing.Color MenuItemBorder => Drawing.Color.Transparent;
        public override Drawing.Color MenuItemSelected => Palette.Hover;
        public override Drawing.Color MenuItemSelectedGradientBegin => Palette.Hover;
        public override Drawing.Color MenuItemSelectedGradientEnd => Palette.Hover;
        public override Drawing.Color MenuItemPressedGradientBegin => Palette.Hover;
        public override Drawing.Color MenuItemPressedGradientMiddle => Palette.Hover;
        public override Drawing.Color MenuItemPressedGradientEnd => Palette.Hover;
        public override Drawing.Color MenuStripGradientBegin => Palette.Surface;
        public override Drawing.Color MenuStripGradientEnd => Palette.Surface;
        public override Drawing.Color ToolStripDropDownBackground => Palette.Surface;
        public override Drawing.Color ImageMarginGradientBegin => Palette.Surface;
        public override Drawing.Color ImageMarginGradientMiddle => Palette.Surface;
        public override Drawing.Color ImageMarginGradientEnd => Palette.Surface;
        public override Drawing.Color SeparatorDark => Palette.Edge;
        public override Drawing.Color SeparatorLight => Palette.Surface;
        public override Drawing.Color CheckBackground => Palette.Hover;
        public override Drawing.Color CheckPressedBackground => Palette.Hover;
        public override Drawing.Color CheckSelectedBackground => Palette.Hover;
        public override Drawing.Color ButtonSelectedBorder => Palette.Edge;
    }
}
