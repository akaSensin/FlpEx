namespace FlpExtractor.Models;

/// <summary>A single sample item associated with a project in the Bulk Info view.</summary>
public class BulkSampleItem
{
    public string ProjectName { get; set; } = "";
    public string ProjectPath { get; set; } = "";
    public string Path { get; set; } = "";
    public string? ResolvedPath { get; set; }
    public bool Exists { get; set; }
    public long SizeBytes { get; set; }
    public string SizeText { get; set; } = "";
    public string Status { get; set; } = "";
    public string ArchiveType { get; set; } = "";
    public bool InArchive => !string.IsNullOrEmpty(ArchiveType);
    public string? ArchivePath { get; set; }
    public string ArchiveTooltip => ArchiveType == "FLP"
        ? "Found on disk"
        : string.IsNullOrEmpty(ArchivePath)
            ? ""
            : $"Found inside {System.IO.Path.GetFileName(ArchivePath)}";
}
