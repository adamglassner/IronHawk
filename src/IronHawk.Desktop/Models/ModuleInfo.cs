using System.ComponentModel;

namespace IronHawk.Models;

/// <summary>One section of the app in the sidebar.</summary>
public sealed class ModuleInfo : INotifyPropertyChanged
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    /// <summary>Icon glyph from <see cref="Ic"/>.</summary>
    public required string Glyph { get; init; }
    public string Tagline { get; init; } = "";
    /// <summary>The Hawkline sidebar template shows a SOON badge when true. Every IronHawk section is built.</summary>
    public bool IsComingSoon => false;

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public static class ModuleCatalog
{
    public static readonly ModuleInfo Codes = new() { Key = "codes", Title = "Codes", Glyph = Ic.Timer, Tagline = "Your sign-in codes, ready to copy." };
    public static readonly ModuleInfo Backup = new() { Key = "backup", Title = "Backup & move", Glyph = Ic.Archive, Tagline = "Encrypted backups, moving accounts to another PC or your phone, importing setup links." };
    public static readonly ModuleInfo Settings = new() { Key = "settings", Title = "Settings", Glyph = Ic.Settings, Tagline = "Password, auto-lock, clipboard and theme." };

    public static readonly IReadOnlyList<ModuleInfo> Sidebar = [Codes, Backup];

    public static ModuleInfo? Find(string key) => key == Settings.Key ? Settings : Sidebar.FirstOrDefault(m => m.Key == key);
}
