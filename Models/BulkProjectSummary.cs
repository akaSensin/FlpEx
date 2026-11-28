namespace FlpExtractor.Models;

/// <summary>Summary information for a single project loaded in Bulk Info.</summary>
public class BulkProjectSummary
{
    public string ProjectName { get; set; } = "";
    public string ProjectPath { get; set; } = "";
    public string Extension { get; set; } = "";
    public List<BulkSampleItem> Samples { get; set; } = new();
    public long TotalSizeBytes { get; set; }
    public int FoundCount { get; set; }
    public int MissingCount { get; set; }
}
