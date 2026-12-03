using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EasyClipBoard.Models;

namespace EasyClipBoard.Services;

/// <summary>In-memory ordered history + debounced JSON/PNG persistence.</summary>
internal sealed class HistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _root;
    private readonly string _historyPath;
    private readonly string _imageDir;
    private readonly DispatcherTimer _saveTimer;
    private readonly object _saveGate = new();

    public ObservableCollection<ClipboardItem> Items { get; } = new();

    public int MaxItems { get; set; } = 40;

    public event Action? Changed;

    public string DataDirectory => _root;

    public HistoryStore(string? root = null, int maxItems = 40)
    {
        _root = root ?? AppSettings.DataDirectory;
        _historyPath = Path.Combine(_root, "history.json");
        _imageDir = Path.Combine(_root, "images");
        MaxItems = maxItems;
        Directory.CreateDirectory(_imageDir);

        _saveTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(550)
        };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveNow(); };
        Load();
    }

    /// <summary>Number of pinned rows. Every mutation keeps them in indices [0, PinnedCount).</summary>
    private int PinnedCount => Items.Count(i => i.Pinned);

    /// <summary>Adds or bumps an entry. Returns true when a new row was created.</summary>
    public bool Add(ClipPayload payload, DateTime? createdAt = null)
    {
        bool created = false;
        var existing = Items.FirstOrDefault(i => i.Hash == payload.Hash);
        if (existing is not null)
        {
            existing.CreatedAt = createdAt ?? DateTime.Now;
            if (!existing.Pinned)
            {
                int index = Items.IndexOf(existing);
                int target = PinnedCount;          // front of the *unpinned* section
                if (index != target) Items.Move(index, target);
            }
            existing.RefreshComputed();
        }
        else
        {
            var item = new ClipboardItem
            {
                Kind = payload.Kind,
                Hash = payload.Hash,
                Text = payload.Text,
                Files = payload.Files,
                Png = payload.Png,
                Preview = payload.Preview,
                Detail = payload.Detail,
                CreatedAt = createdAt ?? DateTime.Now
            };
            if (payload.Png is not null)
            {
                item.ImagePath = WriteImage(item.Id, payload.Png);
                item.ImageFile = Path.GetFileName(item.ImagePath);
                item.Thumbnail = MakeThumbnail(item.Png);
            }
            Items.Insert(PinnedCount, item);       // never jump ahead of a pinned row
            created = true;
        }

        Trim();
        RefreshIndices();
        RequestSave();
        Changed?.Invoke();
        return created;
    }

    public void Remove(ClipboardItem item)
    {
        if (!Items.Remove(item)) return;
        DeleteImage(item);
        RefreshIndices();
        RequestSave();
        Changed?.Invoke();
    }

    public void TogglePin(ClipboardItem item)
    {
        int index = Items.IndexOf(item);
        if (index < 0) return;

        item.Pinned = !item.Pinned;
        // After the toggle: pinning puts it at the end of the pinned block,
        // unpinning puts it at the start of the unpinned block.
        int pinned = PinnedCount;
        int target = item.Pinned ? pinned - 1 : pinned;
        if (index != target) Items.Move(index, target);

        item.RefreshComputed();
        RefreshIndices();
        RequestSave();
        Changed?.Invoke();
    }

    public void MoveToFront(ClipboardItem item)
    {
        int index = Items.IndexOf(item);
        if (index < 0) return;
        int target = item.Pinned ? 0 : PinnedCount;
        if (index != target) Items.Move(index, target);
        item.CreatedAt = DateTime.Now;
        item.RefreshComputed();
        RefreshIndices();
        RequestSave();
        Changed?.Invoke();
    }

    public void Clear()
    {
        foreach (var item in Items.ToList()) DeleteImage(item);
        Items.Clear();
        RequestSave();
        Changed?.Invoke();
    }

    public void ApplyMaxItems(int max)
    {
        MaxItems = Math.Clamp(max, 5, 200);
        Trim();
        RefreshIndices();
        RequestSave();
    }

    /// <summary>
    /// One-time merge of a pre-rename store (or a store left by an older build).
    /// Rows are matched by content hash, so running this twice cannot duplicate
    /// anything. If the merged set is larger than the current capacity, capacity
    /// grows (up to <paramref name="ceiling"/>) instead of evicting what was just
    /// restored.
    /// </summary>
    public int MergeLegacy(string legacyRoot, int ceiling = 200)
    {
        string file = Path.Combine(legacyRoot, "history.json");
        if (!File.Exists(file)) return 0;

        List<ClipboardItem>? legacy;
        try
        {
            legacy = JsonSerializer.Deserialize<List<ClipboardItem>>(
                File.ReadAllText(file), JsonOptions);
        }
        catch { return 0; }
        if (legacy is null || legacy.Count == 0) return 0;

        var known = new HashSet<string>(Items.Select(i => i.Hash), StringComparer.Ordinal);
        string legacyImages = Path.Combine(legacyRoot, "images");
        int added = 0;

        foreach (var old in legacy.OrderByDescending(i => i.CreatedAt))
        {
            if (string.IsNullOrEmpty(old.Hash) || !known.Add(old.Hash)) continue;

            string? imagePath = null;
            if (!string.IsNullOrEmpty(old.ImageFile))
            {
                string source = Path.Combine(legacyImages, Path.GetFileName(old.ImageFile));
                if (File.Exists(source))
                {
                    string target = Path.Combine(_imageDir, Guid.NewGuid().ToString("N") + ".png");
                    try
                    {
                        File.Copy(source, target, overwrite: true);
                        imagePath = target;
                    }
                    catch { /* leave the row without an image rather than dropping it */ }
                }
            }

            // An image row without its PNG would render as an empty card.
            if (old.Kind == ClipEntryKind.Image && imagePath is null) continue;

            var item = new ClipboardItem
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = old.Kind,
                Hash = old.Hash,
                Text = old.Text,
                Files = old.Files,
                Preview = old.Preview,
                Detail = old.Detail,
                CreatedAt = old.CreatedAt,
                Pinned = old.Pinned,
                ImageFile = imagePath is null ? null : Path.GetFileName(imagePath)
            };
            if (imagePath is not null)
            {
                item.ImagePath = imagePath;
                item.Thumbnail = MakeThumbnailFromFile(imagePath);
            }
            Items.Add(item);
            added++;
        }

        if (added == 0) return 0;

        // Pinned rows stay on top; everything else keeps its original timestamp order.
        var ordered = Items.OrderByDescending(i => i.Pinned)
                           .ThenByDescending(i => i.CreatedAt)
                           .ToList();
        Items.Clear();
        foreach (var item in ordered) Items.Add(item);

        if (Items.Count > MaxItems) MaxItems = Math.Min(Math.Max(ceiling, MaxItems), Items.Count);
        Trim();
        RefreshIndices();
        SaveNow();
        Changed?.Invoke();
        return added;
    }

    public void RefreshIndices()
    {
        for (int i = 0; i < Items.Count; i++)
        {
            Items[i].Index = i + 1;
            Items[i].RefreshComputed();
        }
    }

    private void Trim()
    {
        while (Items.Count > MaxItems)
        {
            var last = Items.LastOrDefault(i => !i.Pinned);
            if (last is null) break;
            Items.Remove(last);
            DeleteImage(last);
        }
    }

    private string WriteImage(string id, byte[] png)
    {
        string path = Path.Combine(_imageDir, id + ".png");
        File.WriteAllBytes(path, png);
        return path;
    }

    private void DeleteImage(ClipboardItem item)
    {
        if (string.IsNullOrEmpty(item.ImageFile)) return;
        try
        {
            string path = Path.Combine(_imageDir, Path.GetFileName(item.ImageFile));
            if (File.Exists(path)) File.Delete(path);
        }
        catch { /* best effort */ }
    }

    private static BitmapImage? MakeThumbnail(byte[]? png)
    {
        if (png is null || png.Length == 0) return null;
        try
        {
            using var stream = new MemoryStream(png);
            return MakeThumbnail(stream);
        }
        catch { return null; }
    }

    /// <summary>Build a small thumbnail from a file stream without buffering the whole PNG.</summary>
    private static BitmapImage? MakeThumbnailFromFile(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return MakeThumbnail(stream);
        }
        catch { return null; }
    }

    private static BitmapImage? MakeThumbnail(Stream stream)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 120;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch { return null; }
    }

    private void RequestSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SaveNow()
    {
        lock (_saveGate)
        {
            try
            {
                Directory.CreateDirectory(_root);
                string json = JsonSerializer.Serialize(Items.ToList(), JsonOptions);
                string temp = _historyPath + ".tmp";
                File.WriteAllText(temp, json);

                // Keep the previous good copy. If the app is killed mid-write (an
                // installer closing it, a power cut), Load() can still recover.
                try
                {
                    if (File.Exists(_historyPath))
                    {
                        File.Copy(_historyPath, _historyPath + ".bak", overwrite: true);
                    }
                }
                catch { /* a missing backup must never block the real save */ }

                File.Move(temp, _historyPath, overwrite: true);
            }
            catch { /* never crash the tray app over a disk hiccup */ }
        }
    }

    private void Load()
    {
        // The .bak copy is one save behind; it only wins when the main file is
        // unreadable, which is exactly the case a half-written file produces.
        if (!TryLoad(_historyPath) && !TryLoad(_historyPath + ".bak")) return;
        Trim();
        RefreshIndices();
    }

    private bool TryLoad(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            var items = JsonSerializer.Deserialize<List<ClipboardItem>>(
                File.ReadAllText(path), JsonOptions);
            if (items is null) return false;

            Items.Clear();
            // Older files may have pinned rows scattered through the list; restore
            // the invariant (stable within each section) before anything else runs.
            foreach (var item in items.Where(i => i.Pinned).Concat(items.Where(i => !i.Pinned)))
            {
                if (!string.IsNullOrEmpty(item.ImageFile))
                {
                    string imagePath = Path.Combine(_imageDir, Path.GetFileName(item.ImageFile));
                    if (File.Exists(imagePath))
                    {
                        item.ImagePath = imagePath;
                        item.Thumbnail = MakeThumbnailFromFile(imagePath);
                    }
                }
                Items.Add(item);
            }
            return true;
        }
        catch
        {
            Items.Clear();
            return false;   // corrupt/older history: try the backup next
        }
    }
}
