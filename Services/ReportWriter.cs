using System.IO;
using System.Text;

namespace FlpExtractor.Services;

/// <summary>A single extraction record used to build the report.</summary>
public class ReportLine
{
    public string Sample { get; set; } = "";
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public string? Destination { get; set; }
    public long SizeBytes { get; set; }
    public string SizeText { get; set; } = "";
}

/// <summary>Writes an extraction report into the extracted project folder.</summary>
public static class ReportWriter
{
    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 B";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        int digitGroups = (int)(Math.Log10(bytes) / Math.Log10(1024));
        if (digitGroups >= units.Length) digitGroups = units.Length - 1;
        double count = bytes / Math.Pow(1024, digitGroups);
        return $"{count:0.##} {units[digitGroups]}";
    }

    public static void WriteReport(string flpPath, string flpName, List<ReportLine> lines, string destFolder, bool isExtractAll = false)
    {
        var sb = new StringBuilder();

        sb.AppendLine("================================================================");
        sb.AppendLine("                        EXTRACTION REPORT");
        sb.AppendLine("================================================================");
        sb.AppendLine($"Project      : {flpName}");
        sb.AppendLine($"Project path : {flpPath}");
        sb.AppendLine($"Extracted to : {destFolder}");
        sb.AppendLine($"Date / Time  : {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine("----------------------------------------------------------------");
        sb.AppendLine();

        if (lines.Count == 0)
        {
            sb.AppendLine("No samples extracted.");
        }

        int ok = 0, failed = 0;
        foreach (var line in lines)
        {
            bool good = line.Success;
            if (good) ok++; else failed++;

            string sizeStr = !string.IsNullOrEmpty(line.SizeText) ? $" ({line.SizeText})" : "";
            sb.AppendLine(good
                ? $"[  OK  ] {line.Sample}{sizeStr}"
                : $"[FAILED] {line.Sample}");
            if (!string.IsNullOrEmpty(line.Message))
                sb.AppendLine($"          {line.Message}");
            if (!string.IsNullOrEmpty(line.Destination))
                sb.AppendLine($"          -> {line.Destination}");
            sb.AppendLine();
        }

        sb.AppendLine("----------------------------------------------------------------");
        sb.AppendLine($"Total: {lines.Count}   OK: {ok}   Failed: {failed}");
        if (isExtractAll)
        {
            long totalBytes = lines.Where(l => l.Success).Sum(l => l.SizeBytes);
            sb.AppendLine($"Total size of samples: {FormatBytes(totalBytes)}");
        }

        try
        {
            // Safety: only ever write the report inside the app's Extract folder.
            string root = Path.GetFullPath(Extractor.GetExtractRoot());
            string full = Path.GetFullPath(destFolder);
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return;

            Directory.CreateDirectory(full);
            string ext = Path.GetExtension(flpPath).ToLowerInvariant();
            string fileName = string.IsNullOrEmpty(ext) ? "flp_report.txt" : $"{ext.TrimStart('.')}_report.txt";
            string reportPath = Path.Combine(full, fileName);
            File.WriteAllText(reportPath, sb.ToString());
        }
        catch
        {
            // Report writing must never break the app.
        }
    }
}
