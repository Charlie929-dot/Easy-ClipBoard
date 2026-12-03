using System.IO;

namespace EasyClipBoard.Services;

/// <summary>
/// One place that answers "where does this app keep my data?".
///
/// The store is deliberately a fixed per-user folder, not a path next to the exe:
/// portable runs, Inno installs and Store/MSIX builds all keep the same history
/// when they resolve to the same roaming profile.
/// </summary>
internal static class AppPaths
{
    public const string FolderName = "Easy-ClipBoard";

    /// <summary>Folder used by builds before the 1.6 rename; merged once at startup.</summary>
    public const string LegacyFolderName = "ClipboardWB";

    public static string RoamingRoot =>
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>Canonical store: %APPDATA%\Easy-ClipBoard.</summary>
    public static string DefaultStore => Path.Combine(RoamingRoot, FolderName);

    /// <summary>
    /// Every roaming root that may hold an older store. A packaged build can see a
    /// redirected %APPDATA%, so the real profile path is included as a fallback.
    /// </summary>
    public static IEnumerable<string> RoamingRoots()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var roots = new List<string>();

        void Add(string? path)
        {
            if (!string.IsNullOrWhiteSpace(path) && seen.Add(path)) roots.Add(path);
        }

        Add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        Add(Environment.GetEnvironmentVariable("APPDATA"));
        string? profile = Environment.GetEnvironmentVariable("USERPROFILE");
        if (!string.IsNullOrEmpty(profile))
        {
            Add(Path.Combine(profile, "AppData", "Roaming"));
        }
        return roots;
    }

    /// <summary>
    /// Existing stores an older build (or another packaging flavour) may have left
    /// behind. <paramref name="exclude"/> is the store currently in use, so a
    /// packaged build can still find the desktop store under the real profile even
    /// though its own %APPDATA% is redirected into the package container.
    /// </summary>
    public static IEnumerable<string> LegacyStores(string? exclude = null)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(exclude)) seen.Add(exclude);

        foreach (string root in RoamingRoots())
        {
            foreach (string name in new[] { LegacyFolderName, FolderName, FolderName + ".old" })
            {
                string path = Path.Combine(root, name);
                if (seen.Add(path) && Directory.Exists(path)) yield return path;
            }
        }
    }
}
