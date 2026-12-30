using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DeepUninstaller.Models;

public enum LeftoverType { RegistryKey, Directory, File, Shortcut, StartupValue, ScheduledTask, Service }

public sealed class LeftoverItem : INotifyPropertyChanged
{
    private bool _isSelected = true;

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public LeftoverType ItemType { get; init; }
    public string Path { get; init; } = string.Empty;
    /// <summary>Registry key, task path or service name, where Path is only a label.</summary>
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = "Safe to Remove";
    public long SizeBytes { get; init; }
    public bool IsHighConfidence { get; init; } = true;

    public string SizeDisplay => SizeBytes switch
    {
        >= 1073741824 => $"{SizeBytes / 1073741824.0:0.00} GB",
        >= 1048576 => $"{SizeBytes / 1048576.0:0.0} MB",
        >= 1024 => $"{SizeBytes / 1024.0:0.0} KB",
        > 0 => $"{SizeBytes} B",
        _ => ItemType == LeftoverType.RegistryKey ? "Registry" : "-"
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}
