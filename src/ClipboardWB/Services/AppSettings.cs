using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using Windows.ApplicationModel;

namespace ClipboardWB.Services;

internal sealed class AppSettings
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "ClipboardWB";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public int MaxItems { get; set; } = 40;
    public bool AutoStart { get; set; }
    public bool PasteAsKeyboardInput { get; set; }

    /// <summary>"auto", "zh-CN" or "en-US".</summary>
    public string Language { get; set; } = Loc.Auto;

    /// <summary>True: popup follows the cursor. False: use the dragged, saved position.</summary>
    public bool PopupFollowCursor { get; set; } = true;

    /// <summary>Saved popup origin in DIPs (null until the user drags the panel).</summary>
    public double? PopupX { get; set; }
    public double? PopupY { get; set; }

    private static readonly string DefaultDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipboardWB");

    /// <summary>Demo / test runs redirect settings away from the real user config.</summary>
    public static string? OverrideDirectory { get; set; }

    public static string DataDirectory => OverrideDirectory ?? DefaultDirectory;

    private static string Path_ => Path.Combine(DataDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(Path_))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path_), JsonOptions);
                if (loaded is not null)
                {
                    loaded.MaxItems = Math.Clamp(loaded.MaxItems, 5, 200);
                    loaded.AutoStart = IsAutoStartEnabled();
                    return loaded;
                }
            }
        }
        catch { /* fall through to defaults */ }
        return new AppSettings { AutoStart = IsAutoStartEnabled() };
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            File.WriteAllText(Path_, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch { /* non-fatal */ }
    }

    /// <summary>
    /// Only consider auto-start enabled when the Run value points at the exe that is
    /// actually running. A stale portable/installer path would otherwise look enabled
    /// while rebooting into an old build.
    /// </summary>
    public static bool IsAutoStartEnabled()
    {
        // The Store build runs with package identity; its registry writes are
        // virtualized, so auto-start must go through the StartupTask API instead.
        if (HasPackageIdentity) return GetStartupTaskEnabled();
        try
        {
            string? current = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(current)) return false;
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return key?.GetValue(RunValue) is string value
                   && string.Equals(NormalizePath(value), NormalizePath(current),
                                    StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static bool HasPackageIdentity
    {
        get
        {
            try { return Package.Current is not null; }
            catch { return false; }
        }
    }

    private const string StartupTaskId = "ClipboardWBStartup";

    private static bool GetStartupTaskEnabled()
    {
        try
        {
            var state = Task.Run(async () =>
            {
                var task = await StartupTask.GetAsync(StartupTaskId);
                return task.State;
            }).GetAwaiter().GetResult();
            return state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        }
        catch { return false; }
    }

    private static bool SetStartupTask(bool enabled)
    {
        try
        {
            return Task.Run(async () =>
            {
                var task = await StartupTask.GetAsync(StartupTaskId);
                if (!enabled)
                {
                    task.Disable();
                    return true;
                }
                var state = await task.RequestEnableAsync();
                return state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
            }).GetAwaiter().GetResult();
        }
        catch { return false; }
    }

    private static string NormalizePath(string value) => value.Trim().Trim('"').TrimEnd();

    public static bool SetAutoStart(bool enabled)
    {
        if (HasPackageIdentity) return SetStartupTask(enabled);
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true)
                           ?? Registry.CurrentUser.CreateSubKey(RunKey, true);
            if (key is null) return false;
            if (enabled)
            {
                string exe = Environment.ProcessPath ?? "";
                if (exe.Length == 0) return false;
                key.SetValue(RunValue, $"\"{exe}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(RunValue, false);
            }
            return true;
        }
        catch { return false; }
    }
}
