using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace FlpExtractor.Models;

/// <summary>A single sample found in an FLP project, shown as a row in the main window.</summary>
public class SampleItem : INotifyPropertyChanged
{
    private string _path = "";
    private string _status = "";
    private bool _extracted;
    private bool _hasFailed;
    private bool _exists;
    private long _sizeBytes;
    private string _sizeText = "";
    private string _archiveType = "";
    private string? _archivePath;
    private string? _archiveEntryKey;
    private string? _archiveNestedEntryKey;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Path { get => _path; set => SetProperty(ref _path, value); }
    public string Status { get => _status; set => SetProperty(ref _status, value); }
    public bool Extracted { get => _extracted; set => SetProperty(ref _extracted, value); }
    public bool HasFailed { get => _hasFailed; set => SetProperty(ref _hasFailed, value); }
    public bool Exists { get => _exists; set => SetProperty(ref _exists, value); }
    public long SizeBytes { get => _sizeBytes; set => SetProperty(ref _sizeBytes, value); }
    public string SizeText { get => _sizeText; set => SetProperty(ref _sizeText, value); }
    public string ProjectName { get; set; } = "";
    public string ProjectPath { get; set; } = "";
    public string? SampleFolder { get; set; }
    public bool ShowProjectPrefix { get; set; }
    public string ArchiveType { get => _archiveType; set => SetProperty(ref _archiveType, value); }
    public bool InArchive => !string.IsNullOrEmpty(_archiveType);
    public string? ArchivePath { get => _archivePath; set => SetProperty(ref _archivePath, value); }
    public string? ArchiveEntryKey { get => _archiveEntryKey; set => SetProperty(ref _archiveEntryKey, value); }
    public string? ArchiveNestedEntryKey { get => _archiveNestedEntryKey; set => SetProperty(ref _archiveNestedEntryKey, value); }
    public string ArchiveTooltip => _archiveType == "FLP"
        ? "Found on disk"
        : string.IsNullOrEmpty(_archivePath)
            ? ""
            : $"Found inside {System.IO.Path.GetFileName(_archivePath)}";

    private void SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
