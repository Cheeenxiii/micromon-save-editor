using System.Text.Json;

namespace MicromonSave.Editor;

/// <summary>Remembered paths, stored as JSON in the user's application data folder.</summary>
public sealed class Settings
{
    public string? GameFilesPath { get; set; }
    public List<string> RecentSaves { get; set; } = [];

    /// <summary>adb's location, or null to look for it on PATH and in the usual SDK folders.</summary>
    public string? AdbPath { get; set; }

    public static string Folder =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MicromonSaveEditor");

    static string FilePath => System.IO.Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new Settings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void AddRecent(string path)
    {
        RecentSaves.Remove(path);
        RecentSaves.Insert(0, path);
        if (RecentSaves.Count > 8)
            RecentSaves.RemoveRange(8, RecentSaves.Count - 8);
    }

    /// <summary>Where the port keeps its save: the engine's writable folder for an app named Micromon.</summary>
    public static string? DefaultSavePath()
    {
        string? dir;
        if (OperatingSystem.IsWindows())
            dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Micromon");
        else if (OperatingSystem.IsMacOS())
            dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library", "Application Support", "Micromon");
        else
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            dir = System.IO.Path.Combine(string.IsNullOrEmpty(xdg)
                ? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config")
                : xdg, "Micromon");
        }
        var path = System.IO.Path.Combine(dir, "DATA");
        return File.Exists(path) ? path : null;
    }
}
