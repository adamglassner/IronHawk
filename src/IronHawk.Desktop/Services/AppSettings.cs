using System.IO;
using System.Text.Json;

namespace IronHawk.Services;

public static class AppTheme
{
    public const string System = "System";
    public const string Light = "Light";
    public const string Dark = "Dark";
}

/// <summary>Per-user preferences saved to %AppData%\IronHawk\settings.json (no secrets in here).</summary>
public sealed class AppSettings
{
    public string Theme { get; set; } = AppTheme.System;

    /// <summary>With a password: lock after this many minutes without using IronHawk (0 = never).</summary>
    public int AutoLockMinutes { get; set; } = 5;

    /// <summary>With a password: lock when Windows locks or the PC sleeps.</summary>
    public bool LockWithWindows { get; set; } = true;

    /// <summary>Clear a copied code after this many seconds (0 = never).</summary>
    public int ClipboardSeconds { get; set; } = 30;

    /// <summary>"name" (A to Z) or "added" (newest first).</summary>
    public string Sort { get; set; } = "name";

    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    private static string FilePath => Path.Combine(Store.Folder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch
        {
            // Corrupt or unreadable settings fall back to defaults.
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Store.Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Settings are a convenience; failing to save them shouldn't stop the app.
        }
    }
}
