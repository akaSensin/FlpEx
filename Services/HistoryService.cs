using System.IO;
using System.Text.Json;
using FlpExtractor.Models;

namespace FlpExtractor.Services;

/// <summary>
/// Manages the app's history log. History is auto-saved to "history.json"
/// next to the app and loaded on startup. Export/Import round-trips it.
/// </summary>
public class HistoryService
{
    private static readonly string HistoryFile =
        Path.Combine(AppContext.BaseDirectory, "history.json");

    private readonly object _lock = new();

    public List<HistoryEntry> Entries { get; } = new();

    public void Load()
    {
        try
        {
            if (File.Exists(HistoryFile))
            {
                string json = File.ReadAllText(HistoryFile);
                var list = JsonSerializer.Deserialize<List<HistoryEntry>>(json);
                if (list != null)
                {
                    lock (_lock)
                    {
                        Entries.Clear();
                        Entries.AddRange(list);
                    }
                }
            }
        }
        catch
        {
            // Corrupt or unreadable history -> start fresh.
        }
    }

    public void Add(HistoryEntry entry)
    {
        lock (_lock)
        {
            Entries.Add(entry);
            SaveCore();
        }
    }

    public void Save()
    {
        lock (_lock) SaveCore();
    }

    private void SaveCore()
    {
        try
        {
            string json = JsonSerializer.Serialize(Entries, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(HistoryFile, json);
        }
        catch
        {
            // Never crash because history couldn't be written.
        }
    }

    public void Export(string filePath)
    {
        string json = JsonSerializer.Serialize(Entries, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(filePath, json);
    }

    /// <summary>
    /// Builds the same grouped, readable history text shown in the History window,
    /// so that an exported file reads exactly like the in-app history.
    /// </summary>
    public string BuildGroupedText()
    {
        if (Entries.Count == 0)
            return "No history yet.";

        var sb = new System.Text.StringBuilder();
        var groups = new List<(string FlpPath, List<HistoryEntry> Entries)>();
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in Entries)
        {
            if (!index.TryGetValue(entry.FlpPath, out int gi))
            {
                index[entry.FlpPath] = groups.Count;
                groups.Add((entry.FlpPath, new List<HistoryEntry>()));
                gi = groups.Count - 1;
            }
            groups[gi].Entries.Add(entry);
        }

        foreach (var group in groups)
        {
            sb.AppendLine("____________________________________________________________");
            sb.AppendLine();
            sb.AppendLine($"PROJECT      : {FlpName(group.FlpPath)}");
            sb.AppendLine($"PROJECT PATH : {group.FlpPath}");
            sb.AppendLine("------------------------------------------------------------");
            foreach (var entry in group.Entries)
                sb.AppendLine(FormatEntry(entry));
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static string FlpName(string path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path))
                return Path.GetFileNameWithoutExtension(path);
        }
        catch { /* ignore */ }
        return "(unknown)";
    }

    private static string FormatEntry(HistoryEntry entry)
    {
        string time = entry.Timestamp.ToString("yyyy-MM-dd HH:mm:ss");
        string type = entry.Type switch
        {
            HistoryEventType.ProjectOpened => "OPENED ",
            HistoryEventType.SampleExtracted => "EXTRACT",
            HistoryEventType.ExtractAll => "ALL    ",
            _ => "EVENT  "
        };
        string result = entry.Success ? "OK    " : "FAILED";
        string sample = string.IsNullOrEmpty(entry.SamplePath) ? "" : $" | sample: {entry.SamplePath}";
        string message = string.IsNullOrEmpty(entry.Message) ? "" : $" | {entry.Message}";
        return $"[{time}] {type} | {result}{sample}{message}";
    }

    /// <summary>Replaces the current history with the contents of an exported file.</summary>
    public void Import(string filePath)
    {
        string json = File.ReadAllText(filePath);
        var list = JsonSerializer.Deserialize<List<HistoryEntry>>(json)
                   ?? throw new InvalidDataException("The selected file is not a valid history file.");
        lock (_lock)
        {
            Entries.Clear();
            Entries.AddRange(list);
            SaveCore();
        }
    }
}
