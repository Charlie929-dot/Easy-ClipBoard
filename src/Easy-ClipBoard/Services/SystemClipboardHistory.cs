using System.IO;
using System.Text;
using System.Windows.Media.Imaging;
using EasyClipBoard.Models;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Streams;

namespace EasyClipBoard.Services;

internal readonly record struct ClipboardHistoryImport(int Added, string? Error)
{
    public bool Ok => Error is null;
}

/// <summary>
/// Best-effort bridge to the clipboard history Windows keeps for Win+V. It lets a
/// fresh install start with what the user already copied instead of an empty list.
/// The app still keeps its own store: Win+V only holds the last 25 items and has no
/// pinning, search or per-item metadata.
/// </summary>
internal static class SystemClipboardHistory
{
    public static async Task<ClipboardHistoryImport> ImportAsync(HistoryStore store, int max = 25)
    {
        ClipboardHistoryItemsResult history;
        try
        {
            history = await Windows.ApplicationModel.DataTransfer.Clipboard.GetHistoryItemsAsync();
        }
        catch (Exception ex)
        {
            return new ClipboardHistoryImport(0, ex.Message);
        }

        if (history.Status != ClipboardHistoryItemsResultStatus.Success)
        {
            return new ClipboardHistoryImport(0, history.Status.ToString());
        }

        var payloads = new List<ClipPayload>();
        foreach (var entry in history.Items.Take(max))
        {
            try
            {
                var payload = await ToPayloadAsync(entry.Content);
                if (payload is not null) payloads.Add(payload);
            }
            catch { /* one unreadable item must not abort the whole import */ }
        }

        // Add oldest first: every insert lands on top, so this restores the order.
        int added = 0;
        for (int i = 0; i < payloads.Count; i++)
        {
            var stamp = DateTime.Now.AddSeconds(i - payloads.Count);
            if (store.Add(payloads[i], stamp)) added++;
        }
        return new ClipboardHistoryImport(added, null);
    }

    private static async Task<ClipPayload?> ToPayloadAsync(DataPackageView content)
    {
        if (content.Contains(StandardDataFormats.Bitmap))
        {
            var reference = await content.GetBitmapAsync();
            using IRandomAccessStreamWithContentType stream = await reference.OpenReadAsync();
            byte[] raw = await ReadAllAsync(stream);
            if (raw.Length == 0) return null;

            using var input = new MemoryStream(raw);
            var decoder = BitmapDecoder.Create(input,
                BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(frame));
            using var output = new MemoryStream();
            encoder.Save(output);
            byte[] png = output.ToArray();
            if (png.Length == 0) return null;

            return new ClipPayload
            {
                Kind = ClipEntryKind.Image,
                Hash = ClipboardItem.ComputeHash(png),
                Preview = Loc.Format("History.PreviewImage", frame.PixelWidth, frame.PixelHeight),
                Detail = Loc.Format("History.DetailImage", frame.PixelWidth, frame.PixelHeight,
                    (png.Length / 102f).ToString("0.#")),
                Png = png
            };
        }

        if (content.Contains(StandardDataFormats.StorageItems))
        {
            var items = await content.GetStorageItemsAsync();
            string[] files = items
                .Where(i => i.IsOfType(StorageItemTypes.File) && !string.IsNullOrWhiteSpace(i.Path))
                .Select(i => i.Path)
                .ToArray();
            if (files.Length > 0)
            {
                string joined = string.Join("\n", files);
                string first = Path.GetFileName(files[0]);
                if (string.IsNullOrWhiteSpace(first)) first = files[0];
                return new ClipPayload
                {
                    Kind = ClipEntryKind.Files,
                    Hash = ClipboardItem.ComputeHash(joined),
                    Preview = files.Length > 1
                        ? Loc.Format("History.PreviewFiles", first, files.Length - 1)
                        : first,
                    Detail = Loc.Format("History.DetailFiles", files.Length),
                    Files = files
                };
            }
        }

        if (content.Contains(StandardDataFormats.Text))
        {
            string text = await content.GetTextAsync();
            if (string.IsNullOrWhiteSpace(text)) return null;
            return new ClipPayload
            {
                Kind = ClipEntryKind.Text,
                Hash = ClipboardItem.ComputeHash(text),
                Preview = Collapse(text),
                Detail = text.Contains('\n')
                    ? Loc.Format("History.DetailMultiline", text.Length)
                    : Loc.Format("History.DetailChars", text.Length),
                Text = text
            };
        }

        return null;
    }

    private static async Task<byte[]> ReadAllAsync(IRandomAccessStream stream)
    {
        long size = (long)stream.Size;
        if (size <= 0) return Array.Empty<byte>();
        using var reader = new DataReader(stream)
        {
            InputStreamOptions = InputStreamOptions.Partial
        };
        await reader.LoadAsync((uint)Math.Min(size, uint.MaxValue));
        var bytes = new byte[reader.UnconsumedBufferLength];
        reader.ReadBytes(bytes);
        return bytes;
    }

    private static string Collapse(string text)
    {
        var sb = new StringBuilder(text.Length);
        bool space = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                if (space) continue;
                space = true;
                sb.Append(' ');
            }
            else
            {
                space = false;
                sb.Append(c);
            }
            if (sb.Length >= 220) break;
        }
        string result = sb.ToString().Trim();
        return result.Length > 220 ? result[..220] + "…" : result;
    }
}
