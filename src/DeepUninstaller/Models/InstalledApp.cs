using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DeepUninstaller.Models;

public sealed class InstalledApp : INotifyPropertyChanged
{
    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public string DisplayName { get; init; } = string.Empty;
    public string Publisher { get; init; } = "Unknown Publisher";
    public string DisplayVersion { get; init; } = "-";
    public string InstallDate { get; init; } = "-";
    public string InstallLocation { get; init; } = string.Empty;
    public string UninstallString { get; init; } = string.Empty;
    public string QuietUninstallString { get; init; } = string.Empty;
    public string RegistryKeyPath { get; init; } = string.Empty;
    public double SizeMB { get; init; }
    public bool IsUwpApp { get; init; }
    public string PackageFullName { get; init; } = string.Empty;
    public string EstimatedLeftoverRisk { get; init; } = "Low";
    public string LeftoverHint { get; init; } = "Config & cache";

    public string FormattedSize => SizeMB >= 1024
        ? $"{SizeMB / 1024.0:0.00} GB"
        : SizeMB > 0 ? $"{SizeMB:0.0} MB" : "Unknown";

    public string ShortBadge => string.IsNullOrWhiteSpace(DisplayName)
        ? "AP"
        : DisplayName.Length >= 2 ? DisplayName[..2].ToUpperInvariant() : DisplayName.ToUpperInvariant();

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}
