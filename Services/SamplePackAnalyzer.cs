using System.IO;
using System.Text;
using FlpExtractor.Models;

namespace FlpExtractor.Services;

public class FolderUsageInfo
{
    public string FolderName { get; set; } = "";
    public string FolderPath { get; set; } = "";
    public bool IsRootFilesOnly { get; set; }
    public int TotalAudioFiles { get; set; }
    public long TotalDiskSizeBytes { get; set; }
    public int UsedFilesCount { get; set; }
    public long UsedSizeBytes { get; set; }
    // Track by resolved path to avoid double-counting
    public HashSet<string> UsedSamplePaths { get; } = new(StringComparer.OrdinalIgnoreCase);
}

public class SampleUsageInfo
{
    public string SampleName { get; set; } = "";
    public string SamplePath { get; set; } = "";
    public long SizeBytes { get; set; }
    public string SizeText { get; set; } = "";
    public int UsageCount { get; set; }
    public HashSet<string> ProjectPaths { get; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class SamplePackAnalyzer
{
    public static string AnalyzeAndReport(
        string rootPacksFolder,
        List<BulkProjectSummary> projects,
        List<BulkSampleItem> allProjectSamples)
    {
        if (string.IsNullOrWhiteSpace(rootPacksFolder) || !Directory.Exists(rootPacksFolder))
            throw new DirectoryNotFoundException("Sample packs folder does not exist.");

        // 1. Gather all top-level subfolders as sample pack folders
        var packFolders = new Dictionary<string, FolderUsageInfo>(StringComparer.OrdinalIgnoreCase);

        string rootFullPath = Path.GetFullPath(rootPacksFolder);
        var topDirectories = Directory.GetDirectories(rootPacksFolder);
        if (topDirectories.Length == 0)
        {
            // Root folder itself is the only pack folder
            topDirectories = new[] { rootPacksFolder };
        }
        else
        {
            var rootAudioFiles = GetAudioFilesInDirectorySafe(rootPacksFolder);
            if (rootAudioFiles.Count > 0)
            {
                string rootName = Path.GetFileName(Path.TrimEndingDirectorySeparator(rootFullPath));
                var rootInfo = new FolderUsageInfo
                {
                    FolderName = $"{(string.IsNullOrEmpty(rootName) ? rootFullPath : rootName)} (root files)",
                    FolderPath = rootFullPath,
                    IsRootFilesOnly = true,
                    TotalAudioFiles = rootAudioFiles.Count
                };
                foreach (var file in rootAudioFiles)
                {
                    try { rootInfo.TotalDiskSizeBytes += new FileInfo(file).Length; } catch { }
                }
                packFolders[rootInfo.FolderPath] = rootInfo;
            }
        }

        foreach (var dirPath in topDirectories)
        {
            var info = new FolderUsageInfo
            {
                FolderName = Path.GetFileName(dirPath),
                FolderPath = Path.GetFullPath(dirPath)  // normalized for reliable prefix matching
            };

            // BUG FIX #4: enumerate recursively with per-subfolder exception guards
            var files = GetAudioFilesRecursiveSafe(dirPath);
            info.TotalAudioFiles = files.Count;
            foreach (var f in files)
            {
                try { info.TotalDiskSizeBytes += new FileInfo(f).Length; } catch { }
            }

            packFolders[info.FolderPath] = info;
        }

        // 2. Map all samples from project list
        // BUG FIX #2: key by full resolved path, not just filename
        var sampleUsageMap = new Dictionary<string, SampleUsageInfo>(StringComparer.OrdinalIgnoreCase);

        foreach (var sample in allProjectSamples)
        {
            // Use resolved path as key if available, otherwise original path
            string key = !string.IsNullOrEmpty(sample.ResolvedPath) ? sample.ResolvedPath : sample.Path;
            if (string.IsNullOrWhiteSpace(key)) continue;

            if (!sampleUsageMap.TryGetValue(key, out var sampleInfo))
            {
                sampleInfo = new SampleUsageInfo
                {
                    SampleName = Path.GetFileName(sample.Path),
                    SamplePath = sample.ResolvedPath ?? sample.Path,
                    SizeBytes = sample.SizeBytes,
                    SizeText = sample.SizeText,
                    UsageCount = 0
                };
                sampleUsageMap[key] = sampleInfo;
            }

            sampleInfo.ProjectPaths.Add(sample.ProjectPath);
            sampleInfo.UsageCount = sampleInfo.ProjectPaths.Count;

            // BUG FIX #1: Only match if the resolved path actually starts with the folder path
            // Don't match by folder name substring (causes false positives)
            if (!string.IsNullOrEmpty(sample.ResolvedPath))
            {
                string normalizedSamplePath = Path.GetFullPath(sample.ResolvedPath);

                foreach (var kvp in packFolders)
                {
                    string folderFullPath = kvp.Key;
                    var folderInfo = kvp.Value;

                    // Strict prefix match — sample must actually be inside the folder
                    bool isInFolder = folderInfo.IsRootFilesOnly
                        ? string.Equals(
                            Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(normalizedSamplePath) ?? ""),
                            Path.TrimEndingDirectorySeparator(folderFullPath),
                            StringComparison.OrdinalIgnoreCase)
                        : normalizedSamplePath.StartsWith(
                            folderFullPath.EndsWith(Path.DirectorySeparatorChar)
                                ? folderFullPath
                                : folderFullPath + Path.DirectorySeparatorChar,
                            StringComparison.OrdinalIgnoreCase);

                    if (isInFolder)
                    {
                        if (folderInfo.UsedSamplePaths.Add(normalizedSamplePath))
                        {
                            folderInfo.UsedFilesCount++;
                            folderInfo.UsedSizeBytes += sample.SizeBytes;
                        }
                    }
                }
            }
        }

        // 3. Build Report
        string bulkDir = Path.Combine(AppContext.BaseDirectory, "Bulk Info");
        Directory.CreateDirectory(bulkDir);

        string timeStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string reportPath = Path.Combine(bulkDir, $"sample_packs_info_{timeStamp}.txt");

        var sb = new StringBuilder();
        sb.AppendLine("================================================================");
        sb.AppendLine("                   SAMPLE PACKS INFO REPORT");
        sb.AppendLine("================================================================");
        sb.AppendLine($"Application       : Flpex");
        sb.AppendLine($"Date / Time       : {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Sample Packs Root : {rootPacksFolder}");
        sb.AppendLine($"Loaded Projects   : {projects.Count}");
        sb.AppendLine($"Project Samples   : {allProjectSamples.Count}");
        sb.AppendLine($"Pack Folders      : {packFolders.Count}");

        long totalPacksDiskSize = packFolders.Values.Sum(f => f.TotalDiskSizeBytes);
        int totalAudioFilesInPacks = packFolders.Values.Sum(f => f.TotalAudioFiles);
        sb.AppendLine($"Total Audio Files : {totalAudioFilesInPacks:N0} files");
        sb.AppendLine($"Total Disk Size   : {ReportWriter.FormatBytes(totalPacksDiskSize)}");
        sb.AppendLine("----------------------------------------------------------------");
        sb.AppendLine();

        // Ranked Most Used Sample Pack Folders
        var mostUsedFolders = packFolders.Values
            .OrderByDescending(f => f.UsedFilesCount)
            .ThenByDescending(f => f.UsedSizeBytes)
            .ToList();

        sb.AppendLine("================================================================");
        sb.AppendLine("         MOST USED SAMPLE PACK FOLDERS (RANKED BY USAGE)");
        sb.AppendLine("================================================================");
        int rank = 1;
        foreach (var folder in mostUsedFolders.Where(f => f.UsedFilesCount > 0))
        {
            double usagePct = folder.TotalAudioFiles > 0
                ? (double)folder.UsedFilesCount / folder.TotalAudioFiles * 100.0
                : 0.0;

            sb.AppendLine($"{rank++}. {folder.FolderName}");
            sb.AppendLine($"   Location     : {folder.FolderPath}");
            sb.AppendLine($"   Used Samples : {folder.UsedFilesCount} sample(s) ({ReportWriter.FormatBytes(folder.UsedSizeBytes)})");
            sb.AppendLine($"   Total Pack   : {folder.TotalAudioFiles} file(s) ({ReportWriter.FormatBytes(folder.TotalDiskSizeBytes)})");
            sb.AppendLine($"   Usage Rate   : {usagePct.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)}% of pack used");
            sb.AppendLine();
        }

        if (!mostUsedFolders.Any(f => f.UsedFilesCount > 0))
        {
            sb.AppendLine("No sample pack folders were matched with the current project samples.");
            sb.AppendLine();
        }

        // Ranked Least Used / Unused Sample Pack Folders
        var leastUsedFolders = packFolders.Values
            .OrderBy(f => f.UsedFilesCount)
            .ThenByDescending(f => f.TotalDiskSizeBytes)
            .ToList();

        sb.AppendLine("================================================================");
        sb.AppendLine("          LEAST USED / UNUSED SAMPLE PACK FOLDERS");
        sb.AppendLine("================================================================");
        rank = 1;
        foreach (var folder in leastUsedFolders)
        {
            sb.AppendLine($"{rank++}. {folder.FolderName} ({folder.UsedFilesCount} sample(s) used)");
            sb.AppendLine($"   Location     : {folder.FolderPath}");
            sb.AppendLine($"   Folder Size  : {ReportWriter.FormatBytes(folder.TotalDiskSizeBytes)} ({folder.UsedFilesCount} / {folder.TotalAudioFiles} files used)");
            sb.AppendLine();
        }

        // Most Used Samples (Top 50)
        var topSamples = sampleUsageMap.Values
            .OrderByDescending(s => s.UsageCount)
            .Take(50)
            .ToList();

        sb.AppendLine("================================================================");
        sb.AppendLine("          MOST FREQUENTLY USED SAMPLES (TOP 50)");
        sb.AppendLine("================================================================");
        rank = 1;
        foreach (var s in topSamples)
        {
            sb.AppendLine($"{rank++}. {s.SampleName}");
            sb.AppendLine($"   Size         : {s.SizeText}");
            sb.AppendLine($"   Usage Count  : Used in {s.UsageCount} project(s)");
            sb.AppendLine($"   Sample Path  : {s.SamplePath}");
            sb.AppendLine();
        }

        string content = sb.ToString();
        File.WriteAllText(reportPath, content, Encoding.UTF8);

        return reportPath;
    }

    // BUG FIX #4: Safe recursive file enumeration — won't crash on inaccessible subfolders
    private static List<string> GetAudioFilesRecursiveSafe(string rootDir)
    {
        var results = new List<string>();
        var stack = new Stack<string>();
        stack.Push(rootDir);

        while (stack.Count > 0)
        {
            string dir = stack.Pop();
            try
            {
                foreach (var file in Directory.GetFiles(dir))
                {
                    if (AudioFile.IsAudio(file))
                        results.Add(file);
                }

                foreach (var sub in Directory.GetDirectories(dir))
                    stack.Push(sub);
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        return results;
    }

    private static List<string> GetAudioFilesInDirectorySafe(string directory)
    {
        try
        {
            return Directory.GetFiles(directory)
                .Where(AudioFile.IsAudio)
                .ToList();
        }
        catch (UnauthorizedAccessException) { return new List<string>(); }
        catch (IOException) { return new List<string>(); }
    }
}
