using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;
using EasyClipBoard.Services;

namespace EasyClipBoard.Models;

public enum ClipEntryKind
{
    Text,
    Image,
    Files
}

/// <summary>A snapshot of what was just put on the system clipboard.</summary>
public sealed class ClipPayload
{
    public ClipEntryKind Kind { get; init; }
    public string Hash { get; init; } = "";
    public string Preview { get; init; } = "";
    public string Detail { get; init; } = "";
    public string? Text { get; init; }
    public byte[]? Png { get; init; }
    public string[]? Files { get; init; }
}

public sealed class ClipboardItem : INotifyPropertyChanged
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ClipEntryKind Kind { get; set; }
    public string Hash { get; set; } = "";
    public string? Text { get; set; }
    public string[]? Files { get; set; }
    public string? ImageFile { get; set; }
    public string Preview { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public int Index { get; set; }

    private bool _pinned;
    public bool Pinned
    {
        get => _pinned;
        set
        {
            if (_pinned == value) return;
            _pinned = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Raw PNG only for a row captured in this session; reloaded rows read ImagePath on demand.</summary>
    [JsonIgnore] public byte[]? Png { get; set; }

    /// <summary>Absolute path to the PNG on disk. Never serialized; rebuilt from ImageFile on load.</summary>
    [JsonIgnore] public string? ImagePath { get; set; }

    [JsonIgnore] public BitmapImage? Thumbnail { get; set; }

    [JsonIgnore]
    public string KindLabel => Kind switch
    {
        ClipEntryKind.Image => Loc.T("History.KindImage"),
        ClipEntryKind.Files => Loc.T("History.KindFiles"),
        _ => Loc.T("History.KindText")
    };

    [JsonIgnore]
    public string TimeText
    {
        get
        {
            var span = DateTime.Now - CreatedAt;
            if (span.TotalSeconds < 60) return Loc.T("Time.JustNow");
            if (span.TotalMinutes < 60) return Loc.Format("Time.Minutes", (int)span.TotalMinutes);
            if (span.TotalHours < 24 && CreatedAt.Date == DateTime.Now.Date)
                return Loc.Format("Time.Hours", (int)span.TotalHours);
            if (span.TotalHours < 48) return Loc.Format("Time.Yesterday", CreatedAt.ToString("HH:mm"));
            return Loc.Format("Time.Date", CreatedAt);
        }
    }

    public void RefreshComputed()
    {
        OnPropertyChanged(nameof(TimeText));
        OnPropertyChanged(nameof(Index));
        OnPropertyChanged(nameof(Pinned));
        OnPropertyChanged(nameof(Thumbnail));
        OnPropertyChanged(nameof(KindLabel));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public static string ComputeHash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    public static string ComputeHash(string text) => ComputeHash(Encoding.UTF8.GetBytes(text));
}
