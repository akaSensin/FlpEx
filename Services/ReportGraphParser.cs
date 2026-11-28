using System.IO;
using System.Text.RegularExpressions;

namespace FlpExtractor.Services;

public class PackGraphEntry
{
    public string Name { get; set; } = "";
    public int UsedFiles { get; set; }
    public int TotalFiles { get; set; }
    public double UsagePercent { get; set; }
    public string UsedSizeText { get; set; } = "";
}

public class SampleGraphEntry
{
    public string Name { get; set; } = "";
    public int UsageCount { get; set; }
    public double NormalizedPercent { get; set; }
    public string SizeText { get; set; } = "";
    public string SamplePath { get; set; } = "";
}

public class GraphReportData
{
    public List<PackGraphEntry> Packs { get; } = new();
    public List<SampleGraphEntry> Samples { get; } = new();
    public string ReportFile { get; set; } = "";
    public string GeneratedAt { get; set; } = "";
    public int TotalProjects { get; set; }
}

/// <summary>
/// Parses a sample_packs_info_*.txt report into GraphReportData.
/// Uses normalized key matching to handle variable spacing like "Total Pack   : value".
/// </summary>
public static class ReportGraphParser
{
    private enum Section { None, MostUsedPacks, LeastUsedPacks, TopSamples }

    public static GraphReportData Parse(string reportFilePath)
    {
        if (!File.Exists(reportFilePath))
            throw new FileNotFoundException("Report file not found.", reportFilePath);

        var data = new GraphReportData { ReportFile = Path.GetFileName(reportFilePath) };
        var lines = File.ReadAllLines(reportFilePath);
        var section = Section.None;

        PackGraphEntry? currentPack = null;
        SampleGraphEntry? currentSample = null;

        foreach (var rawLine in lines)
        {
            string line = rawLine.TrimEnd();

            // Section headers
            if (line.Contains("MOST USED SAMPLE PACK FOLDERS"))
            { section = Section.MostUsedPacks; FlushPack(currentPack, data); currentPack = null; continue; }
            if (line.Contains("LEAST USED / UNUSED SAMPLE PACK FOLDERS"))
            { FlushPack(currentPack, data); currentPack = null; section = Section.LeastUsedPacks; continue; }
            if (line.Contains("MOST FREQUENTLY USED SAMPLES"))
            { FlushPack(currentPack, data); currentPack = null; FlushSample(currentSample, data); currentSample = null; section = Section.TopSamples; continue; }
            if (line.StartsWith("====") || line.StartsWith("----")) continue;

            // Global metadata — try key-value
            if (TryGetKeyValue(line, "Date / Time", out string dt)) { data.GeneratedAt = dt; continue; }
            if (TryGetKeyValue(line, "Loaded Projects", out string proj))
            { if (int.TryParse(proj, out int n)) data.TotalProjects = n; continue; }

            // ── MOST USED PACKS ──
            if (section == Section.MostUsedPacks)
            {
                string trimmed = line.TrimStart();
                // New entry: "1. FolderName"
                if (trimmed.Length > 0 && char.IsDigit(trimmed[0]) && trimmed.Contains(". "))
                {
                    FlushPack(currentPack, data);
                    int dotIdx = trimmed.IndexOf(". ");
                    currentPack = new PackGraphEntry { Name = trimmed.Substring(dotIdx + 2).Trim() };
                    continue;
                }

                if (currentPack == null) continue;

                if (TryGetKeyValue(line, "Used Samples", out string usedSamplesVal))
                {
                    // "12 sample(s) (5.3 MB)"
                    var countStr = usedSamplesVal.Split(' ')[0];
                    if (int.TryParse(countStr, out int cnt)) currentPack.UsedFiles = cnt;
                    int p1 = usedSamplesVal.IndexOf('(');
                    int p2 = usedSamplesVal.IndexOf(')');
                    if (p1 >= 0 && p2 > p1)
                        currentPack.UsedSizeText = usedSamplesVal.Substring(p1 + 1, p2 - p1 - 1);
                    continue;
                }
                if (TryGetKeyValue(line, "Total Pack", out string totalPackVal))
                {
                    // "120 file(s) (500 MB)"
                    var countStr = totalPackVal.Split(' ')[0];
                    if (int.TryParse(countStr, out int cnt)) currentPack.TotalFiles = cnt;
                    continue;
                }
                if (TryGetKeyValue(line, "Usage Rate", out string usageRateVal))
                {
                    // "47.3% of pack used"
                    var pctStr = usageRateVal.Split('%')[0].Trim();
                    if (double.TryParse(pctStr,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out double pct))
                        currentPack.UsagePercent = pct;
                    continue;
                }
            }

            // ── TOP SAMPLES ──
            if (section == Section.TopSamples)
            {
                string trimmed = line.TrimStart();
                // New entry: "1. SampleName.wav"
                if (trimmed.Length > 0 && char.IsDigit(trimmed[0]) && trimmed.Contains(". "))
                {
                    FlushSample(currentSample, data);
                    int dotIdx = trimmed.IndexOf(". ");
                    currentSample = new SampleGraphEntry { Name = trimmed.Substring(dotIdx + 2).Trim() };
                    continue;
                }

                if (currentSample == null) continue;

                if (TryGetKeyValue(line, "Usage Count", out string usageCountVal))
                {
                    // "Used in 5 project(s)"
                    var words = usageCountVal.Split(' ');
                    // words: ["Used", "in", "5", "project(s)"]
                    for (int i = 0; i < words.Length - 1; i++)
                    {
                        if (words[i].Equals("in", StringComparison.OrdinalIgnoreCase) &&
                            int.TryParse(words[i + 1], out int cnt))
                        { currentSample.UsageCount = cnt; break; }
                    }
                    continue;
                }
                if (TryGetKeyValue(line, "Size", out string sizeVal))
                { currentSample.SizeText = sizeVal; continue; }
                if (TryGetKeyValue(line, "Sample Path", out string pathVal))
                { currentSample.SamplePath = pathVal; continue; }
            }
        }

        // Flush last items
        FlushPack(currentPack, data);
        FlushSample(currentSample, data);

        // Normalize sample percentages relative to max usage count
        if (data.Samples.Count > 0)
        {
            int maxCount = data.Samples.Max(s => s.UsageCount);
            if (maxCount > 0)
                foreach (var s in data.Samples)
                    s.NormalizedPercent = (double)s.UsageCount / maxCount * 100.0;
        }

        return data;
    }

    /// <summary>
    /// Splits "   Key   : value" into ("Key", "value") regardless of padding spaces.
    /// Handles paths with colons like "C:\path\file.wav" correctly by only splitting on the FIRST colon.
    /// </summary>
    private static bool TryGetKeyValue(string line, string expectedKey, out string value)
    {
        string trimmed = line.TrimStart();
        int colonIdx = trimmed.IndexOf(':');
        if (colonIdx < 0) { value = ""; return false; }

        // Normalize key: collapse multiple spaces to one, then trim
        string keyPart = Regex.Replace(trimmed.Substring(0, colonIdx), @"\s+", " ").Trim();

        if (string.Equals(keyPart, expectedKey, StringComparison.OrdinalIgnoreCase))
        {
            value = trimmed.Substring(colonIdx + 1).Trim();
            return true;
        }

        value = "";
        return false;
    }

    private static void FlushPack(PackGraphEntry? pack, GraphReportData data)
    {
        if (pack != null && !string.IsNullOrWhiteSpace(pack.Name))
            data.Packs.Add(pack);
    }

    private static void FlushSample(SampleGraphEntry? sample, GraphReportData data)
    {
        if (sample != null && !string.IsNullOrWhiteSpace(sample.Name))
            data.Samples.Add(sample);
    }
}
