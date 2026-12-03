using System.IO;

namespace EasyClipBoard.Services;

/// <summary>Bridges data left behind by older builds into the current store.</summary>
internal static class DataMigration
{
    private const string MarkerName = "legacy-merged.v2";

    /// <summary>
    /// Merges every known legacy store once. The marker lives inside the data
    /// folder, so deleting the folder re-enables the import for the next launch.
    /// </summary>
    public static int MergeLegacyHistory(HistoryStore store)
    {
        string marker = Path.Combine(store.DataDirectory, MarkerName);
        if (File.Exists(marker)) return 0;

        int added = 0;
        foreach (string legacy in AppPaths.LegacyStores(store.DataDirectory))
        {
            added += store.MergeLegacy(legacy);
        }

        try
        {
            Directory.CreateDirectory(store.DataDirectory);
            File.WriteAllText(marker, DateTime.Now.ToString("o"));
        }
        catch { /* the marker is an optimization, never a requirement */ }

        return added;
    }

    /// <summary>
    /// True only for a brand-new, still-empty store. A user who clears the list on
    /// purpose keeps the marker and is never re-seeded behind their back.
    /// </summary>
    public static bool ShouldSeedFromSystemHistory(HistoryStore store)
    {
        string marker = Path.Combine(store.DataDirectory, "system-history-imported.v1");
        return !File.Exists(marker) && store.Items.Count == 0;
    }

    public static void MarkSystemHistorySeeded(HistoryStore store)
    {
        try
        {
            Directory.CreateDirectory(store.DataDirectory);
            File.WriteAllText(Path.Combine(store.DataDirectory, "system-history-imported.v1"),
                DateTime.Now.ToString("o"));
        }
        catch { /* best effort */ }
    }
}
