using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DeepUninstaller.Models;

public sealed class JunkCategory : INotifyPropertyChanged
{
    private bool _isSelected = true;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string TargetPath { get; init; } = string.Empty;
    public int ItemCount { get; set; }
    public long SizeBytes { get; set; }
    public string SafetyLevel { get; init; } = "Safe";
    public string SizeDisplay => SizeBytes >= 1073741824
        ? $"{SizeBytes / 1073741824.0:0.00} GB"
        : $"{SizeBytes / 1048576.0:0.0} MB";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed class StartupItem
{
    public string Name { get; init; } = string.Empty;
    public string Command { get; init; } = string.Empty;
    public string Location { get; init; } = string.Empty;
    public string RegistryRoot { get; init; } = string.Empty;
    public string SubKey { get; init; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public string Status => IsEnabled ? "Enabled" : "Disabled";
}

public sealed class QuarantineEntry
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..10];
    public string AppName { get; init; } = string.Empty;
    public string OriginalPath { get; init; } = string.Empty;
    public string VaultPath { get; init; } = string.Empty;
    public string EntryType { get; init; } = "File";
    public long SizeBytes { get; init; }
    public DateTime QuarantinedAt { get; init; } = DateTime.UtcNow;
    public DateTime ExpiresAt => QuarantinedAt.AddDays(14);
    public string SizeDisplay => SizeBytes >= 1048576
        ? $"{SizeBytes / 1048576.0:0.0} MB"
        : $"{Math.Max(1, SizeBytes / 1024)} KB";
}

public sealed class WingetUpdateItem : INotifyPropertyChanged
{
    private bool _isSelected = true;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }
    public string Name { get; init; } = string.Empty;
    public string PackageId { get; init; } = string.Empty;
    public string CurrentVersion { get; init; } = string.Empty;
    public string AvailableVersion { get; init; } = string.Empty;
    public string Status { get; set; } = "Update Available";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed class BrowserExtensionItem
{
    public string Browser { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string ExtensionId { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string FolderPath { get; init; } = string.Empty;
    public string RiskAssessment { get; init; } = "Verified";
}

public sealed class BloatwareItem : INotifyPropertyChanged
{
    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }
    public string DisplayName { get; init; } = string.Empty;
    public string PackageName { get; init; } = string.Empty;
    public string Category { get; init; } = "Pre-installed";
    public string Impact { get; init; } = "Safe to Remove";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed class StorageNode
{
    public string Name { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public double SizeMB { get; init; }
    public double Percentage { get; set; }
    public string SizeDisplay => SizeMB >= 1024 ? $"{SizeMB / 1024.0:0.00} GB" : $"{SizeMB:0.0} MB";
}


public sealed class DuplicateFileItem : INotifyPropertyChanged
{
    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }
    public string GroupId { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public string HashShort { get; init; } = string.Empty;
    public string Role { get; init; } = "Duplicate";

    public string SizeDisplay => SizeBytes >= 1073741824
        ? $"{SizeBytes / 1073741824.0:0.00} GB"
        : SizeBytes >= 1048576
            ? $"{SizeBytes / 1048576.0:0.0} MB"
            : $"{Math.Max(1, SizeBytes / 1024)} KB";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed class ShredderTargetItem
{
    public string Path { get; init; } = string.Empty;
    public string ItemType { get; init; } = "File";
    public long SizeBytes { get; init; }
    public string Status { get; set; } = "Queued";
    public string SizeDisplay => SizeBytes >= 1048576
        ? $"{SizeBytes / 1048576.0:0.0} MB"
        : $"{Math.Max(1, SizeBytes / 1024)} KB";
}

public sealed class UpdateManifest
{
    public string version { get; set; } = "2.4.0";
    public string buildNumber { get; set; } = "1";
    public string releaseDate { get; set; } = string.Empty;
    public string fileName { get; set; } = "DeepUninstallerPro-Setup.exe";
    public string downloadUrl { get; set; } = "/downloads/DeepUninstallerPro-Setup.exe";
    public string sizeMB { get; set; } = "0";
    public string sha256 { get; set; } = string.Empty;
}


public sealed class ServiceTaskItem : INotifyPropertyChanged
{
    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }
    public string Kind { get; init; } = "Service";
    public string Name { get; init; } = string.Empty;
    public string TargetCommand { get; init; } = string.Empty;
    public string Status { get; init; } = "Active";
    public bool IsOrphaned { get; init; }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed class LockingProcessItem
{
    public int ProcessId { get; init; }
    public string ProcessName { get; init; } = string.Empty;
    public string AppDescription { get; init; } = string.Empty;
    public string ExecutablePath { get; init; } = string.Empty;
}

public sealed class TrackItem : INotifyPropertyChanged
{
    private bool _isSelected = true;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int ItemCount { get; set; }
    public string Safety { get; init; } = "Safe";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed class ContextMenuEntry
{
    public string Scope { get; init; } = string.Empty;
    public string KeyName { get; init; } = string.Empty;
    public string DisplayLabel { get; init; } = string.Empty;
    public string Command { get; init; } = string.Empty;
    public string RegistryPath { get; init; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public string Status => IsEnabled ? "Enabled" : "Disabled";
}

public sealed class DriverPackageItem : INotifyPropertyChanged
{
    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }
    public string PublishedName { get; init; } = string.Empty;
    public string OriginalName { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public string ClassName { get; init; } = string.Empty;
    public string DriverVersion { get; init; } = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed class LargeFileItem : INotifyPropertyChanged
{
    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }
    public string FileName { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public string Extension { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public DateTime LastModified { get; init; }

    public string SizeDisplay => SizeBytes >= 1073741824
        ? $"{SizeBytes / 1073741824.0:0.00} GB"
        : $"{SizeBytes / 1048576.0:0.0} MB";

    public string ModifiedDisplay => LastModified.ToString("yyyy-MM-dd");

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed class HealthReport
{
    public int Score { get; set; } = 100;
    public long JunkBytes { get; set; }
    public int JunkFilesCount { get; set; }
    public int StartupCount { get; set; }
    public int BrokenShortcutCount { get; set; }
    public int TrackEntriesCount { get; set; }
    public List<string> BrokenShortcutPaths { get; set; } = new();
    public string Grade => Score >= 85 ? "Optimal" : Score >= 65 ? "Needs Attention" : "Cleanup Recommended";
}


public sealed class NetworkConnectionItem
{
    public int ProcessId { get; init; }
    public string ProcessName { get; init; } = string.Empty;
    public string ExecutablePath { get; init; } = string.Empty;
    public string LocalEndpoint { get; init; } = string.Empty;
    public string RemoteEndpoint { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
    public string SignatureStatus { get; init; } = "Unknown";
    public bool IsFirewallBlocked { get; set; }
    public string FirewallStatus => IsFirewallBlocked ? "Blocked" : "Allowed";
}

public sealed class CameraMicUsageItem
{
    public string DeviceType { get; init; } = "Camera";
    public string AppName { get; init; } = string.Empty;
    public string ExecutablePath { get; init; } = string.Empty;
    public bool IsCurrentlyActive { get; init; }
    public string Status => IsCurrentlyActive ? "LIVE NOW" : "Recent";
    public string LastUsedDisplay { get; init; } = "-";
    public string SignatureStatus { get; init; } = "Unknown";
}


public sealed class RestorePointItem
{
    public uint SequenceNumber { get; init; }
    public string Description { get; init; } = string.Empty;
    public string CreationTimeDisplay { get; init; } = "-";
    public string RestoreType { get; init; } = "System";
}

public sealed class HostsEntryItem
{
    public string IpAddress { get; init; } = "0.0.0.0";
    public string Domain { get; init; } = string.Empty;
    public string Comment { get; init; } = string.Empty;
    public bool IsEnabled { get; init; } = true;
    public string Status => IsEnabled ? "Active" : "Disabled";
}

public sealed class WinUpdateItem : INotifyPropertyChanged
{
    private bool _isSelected;
    private string _status = string.Empty;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }
    public string Status { get => _status; set { _status = value; OnPropertyChanged(); } }
    public string Title { get; init; } = string.Empty;
    public string UpdateId { get; init; } = string.Empty;
    public string KbNumber { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public long SizeBytes { get; init; }
    public bool IsDriver { get; init; }
    public string KindLabel => IsDriver ? "Driver" : "Windows";
    public string SizeDisplay => SizeBytes <= 0 ? "-" : SizeBytes >= 1073741824
        ? $"{SizeBytes / 1073741824.0:0.0} GB"
        : $"{Math.Max(0.1, SizeBytes / 1048576.0):0.0} MB";
    /// <summary>The Windows Update Agent IUpdate object, used to install it.</summary>
    public object? ComUpdate { get; init; }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed class MissingDriverItem
{
    public string DeviceName { get; init; } = string.Empty;
    public string HardwareId { get; init; } = string.Empty;
    public string SearchKey { get; init; } = string.Empty;
    public string DeviceClass { get; init; } = string.Empty;
    public string Problem { get; init; } = string.Empty;
}

public sealed class CatalogDriverItem : INotifyPropertyChanged
{
    private string _status = string.Empty;
    private string _filePath = string.Empty;
    public string Status { get => _status; set { _status = value; OnPropertyChanged(); } }
    public string FilePath { get => _filePath; set { _filePath = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDownloaded)); } }
    public bool IsDownloaded => !string.IsNullOrEmpty(_filePath);
    public string UpdateId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Products { get; init; } = string.Empty;
    public string Classification { get; init; } = string.Empty;
    public string LastUpdated { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string Size { get; init; } = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}
