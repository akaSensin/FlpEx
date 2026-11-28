namespace FlpExtractor.Models;

public enum HistoryEventType
{
    ProjectOpened,
    SampleExtracted,
    ExtractAll
}

/// <summary>A single recorded event in the app's history log.</summary>
public class HistoryEntry
{
    public DateTime Timestamp { get; set; }
    public HistoryEventType Type { get; set; }
    public string FlpPath { get; set; } = "";
    public string? SamplePath { get; set; }
    public bool Success { get; set; }
    public string Message { get; set; } = "";
}
