using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EasyClipBoard.Models;
using EasyClipBoard.Views;
using Size = System.Windows.Size;
using Point = System.Windows.Point;

namespace EasyClipBoard.Services;

/// <summary>
/// <c>Easy-ClipBoard.exe --shot [folder]</c> renders the three surfaces straight to
/// PNG without showing a window. Handy for docs/store assets and for eyeballing a
/// style change without flashing windows over whatever the user is doing.
/// </summary>
internal static class ScreenshotMode
{
    public static void Run(string? directory)
    {
        string dir = string.IsNullOrWhiteSpace(directory)
            ? Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.Shots")
            : directory;
        Directory.CreateDirectory(dir);

        string root = Path.Combine(Path.GetTempPath(), "Easy-ClipBoard.ShotData." + Guid.NewGuid().ToString("N")[..6]);
        HistoryStore? store = null;
        try
        {
            Loc.Apply(Loc.Auto);
            store = new HistoryStore(root, 20);
            Seed(store);

            var history = new HistoryWindow();
            history.Bind(store);
            Capture(history, Path.Combine(dir, "history.png"), 448, 520, selectFirst: true);

            var settings = new SettingsWindow(new AppSettings { AutoStart = true, PopupFollowCursor = true }, store);
            Capture(settings, Path.Combine(dir, "settings.png"), 400, 640, selectFirst: false);

            var menu = new TrayMenuWindow();
            menu.Configure("Easy-ClipBoard", Loc.Format("Tray.CountLabel", store.Items.Count), autoStart: true);
            Capture(menu, Path.Combine(dir, "tray-menu.png"), 252, null, selectFirst: false);
        }
        finally
        {
            store?.Clear();
            try { Directory.Delete(root, true); } catch { /* best effort */ }
        }
    }

    private static void Capture(Window window, string path, double width, double? height, bool selectFirst,
        Action<Window>? afterLayout = null)
    {
        // Show it far off-screen so Loaded runs: switches, the slider and the
        // language buttons only take their real state once the window is live.
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = -20000;
        window.ShowInTaskbar = false;
        window.Show();
        window.UpdateLayout();

        var content = (FrameworkElement)window.Content;
        content.BeginAnimation(UIElement.OpacityProperty, null);
        content.Opacity = 1;
        if (content.RenderTransform is TranslateTransform shift) shift.Y = 0;
        if (content.RenderTransform is TransformGroup group)
        {
            foreach (var child in group.Children)
            {
                if (child is not ScaleTransform scale) continue;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                scale.ScaleX = scale.ScaleY = 1;
            }
        }

        Layout(content, width, height);
        if (selectFirst && window is HistoryWindow history)
        {
            history.SelectIndex(0, animate: false);
            Layout(content, width, height);
        }
        afterLayout?.Invoke(window);
        content.UpdateLayout();

        double scaleFactor = 1.5;   // crisp on a 125-150% display without shipping huge files
        double pixelHeight = Math.Ceiling(height ?? content.ActualHeight);
        var bitmap = new RenderTargetBitmap(
            (int)Math.Round(width * scaleFactor), (int)Math.Round(pixelHeight * scaleFactor),
            96 * scaleFactor, 96 * scaleFactor, PixelFormats.Pbgra32);
        bitmap.Render(content);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        window.Close();
    }

    private static void Layout(FrameworkElement content, double width, double? height)
    {
        var size = new Size(width, height ?? double.PositiveInfinity);
        content.Measure(size);
        double h = Math.Ceiling(height ?? content.DesiredSize.Height);
        content.Arrange(new Rect(0, 0, width, h));
        content.UpdateLayout();
    }

    private static void Seed(HistoryStore store)
    {
        store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Text,
            Hash = ClipboardItem.ComputeHash("shot-1"),
            Preview = "周末记得把 DERP 证书续期改成 DNS-01，80 端口已经关掉了。",
            Detail = Loc.Format("History.DetailChars", 32),
            Text = "周末记得把 DERP 证书续期改成 DNS-01，80 端口已经关掉了。"
        });
        store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Text,
            Hash = ClipboardItem.ComputeHash("shot-2"),
            Preview = "dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true",
            Detail = Loc.Format("History.DetailChars", 86),
            Text = "dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true"
        });
        store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Text,
            Hash = ClipboardItem.ComputeHash("shot-3"),
            Preview = "轻按 Ctrl+V 就是原生粘贴；长按约 180 ms 唤出历史，↑ / ↓ 选择，再按 V 粘贴。",
            Detail = Loc.T("Demo.Usage"),
            Text = "轻按 Ctrl+V 就是原生粘贴；长按约 180 ms 唤出历史，↑ / ↓ 选择，再按 V 粘贴。"
        });
        store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Files,
            Hash = ClipboardItem.ComputeHash("shot-4"),
            Preview = Loc.Format("History.PreviewFiles", "设计稿_v3.png", 2),
            Detail = Loc.Format("History.DetailFiles", 3),
            Files = new[] { @"D:\Design\设计稿_v3.png", @"D:\Design\图标.svg", @"D:\Design\说明.md" }
        });
        store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Text,
            Hash = ClipboardItem.ComputeHash("shot-5"),
            Preview = "https://github.com/Charlie929-dot/clipboard-wb",
            Detail = Loc.Format("History.DetailChars", 47),
            Text = "https://github.com/Charlie929-dot/clipboard-wb"
        });
        store.Add(new ClipPayload
        {
            Kind = ClipEntryKind.Image,
            Hash = ClipboardItem.ComputeHash("shot-image"),
            Preview = Loc.Format("History.PreviewImage", 320, 200),
            Detail = Loc.Format("History.DetailImage", 320, 200, "24"),
            Png = GradientPng()
        });
    }

    private static byte[] GradientPng()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var brush = new LinearGradientBrush(Color.FromRgb(0x9A, 0x8B, 0xFF),
                                                Color.FromRgb(0x6F, 0xD6, 0xF6), 35);
            dc.DrawRectangle(brush, null, new Rect(0, 0, 320, 200));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), null,
                           new Point(238, 62), 42, 42);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), null,
                           new Point(72, 150), 62, 62);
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
