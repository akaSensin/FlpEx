using System.IO;
using SharpCompress.Archives;

namespace FlpExtractor.Services;

public sealed record ArchiveSampleMatch(
    string ArchivePath,
    string ArchiveType,
    string EntryKey,
    long SizeBytes,
    string? NestedEntryKey = null);

public sealed record ExtractedFlpProject(
    string FlpPath,
    string ArchiveType,
    string OriginalArchivePath);

/// <summary>
/// Safely extracts .zip and .rar archives into an isolated temporary folder
/// and locates any .flp project files (including inside nested .zip files).
/// </summary>
public static class ArchiveExtractor
{
    private static readonly string CacheRoot = Path.Combine(Path.GetTempPath(), "Flpex", "Archives");

    public static bool IsSupportedArchive(string path)
    {
        string ext = Path.GetExtension(path);
        return ext.Equals(".zip", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".rar", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Removes temporary unpacked archives created during the session.
    /// </summary>
    public static void CleanupCache()
    {
        try
        {
            if (Directory.Exists(CacheRoot))
                Directory.Delete(CacheRoot, recursive: true);
        }
        catch
        {
            // Ignore locked or inaccessible temp files on exit.
        }
    }

    public static bool IsInsideCache(string path)
    {
        try
        {
            string fullRoot = Path.GetFullPath(CacheRoot) + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(path);
            return fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Returns the top-level unpacked archive folder inside CacheRoot for a given path, or null.
    /// </summary>
    public static string? GetCacheArchiveRoot(string path)
    {
        try
        {
            string fullRoot = Path.GetFullPath(CacheRoot).TrimEnd(Path.DirectorySeparatorChar);
            string fullPath = Path.GetFullPath(path);
            if (!fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return null;

            string relative = fullPath[(fullRoot.Length + 1)..];
            int sep = relative.IndexOf(Path.DirectorySeparatorChar);
            string topFolder = sep >= 0 ? relative[..sep] : relative;
            return Path.Combine(fullRoot, topFolder);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Indexes .zip and .rar archives near the project (FLP folder + subfolders, parent folder, sample folder)
    /// by entry filename for fast sample lookup.
    /// </summary>
    public static Dictionary<string, List<ArchiveSampleMatch>> IndexArchivesInFolders(
        string? flpDir,
        string? sampleFolder,
        IEnumerable<string>? extraArchivePaths = null)
    {
        var index = new Dictionary<string, List<ArchiveSampleMatch>>(StringComparer.OrdinalIgnoreCase);
        var seenArchives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (extraArchivePaths != null)
        {
            foreach (string archivePath in extraArchivePaths)
            {
                if (File.Exists(archivePath) && IsSupportedArchive(archivePath) && seenArchives.Add(archivePath))
                    IndexSingleArchive(archivePath, index);
            }
        }

        void ScanFolder(string? folder, int maxSubfolderDepth)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return;

            string fullFolder;
            try { fullFolder = Path.GetFullPath(folder); }
            catch { return; }

            // Avoid scanning an entire drive root recursively.
            if (Path.GetPathRoot(fullFolder)?.Equals(fullFolder, StringComparison.OrdinalIgnoreCase) == true)
                maxSubfolderDepth = 0;

            void ScanDir(string dir, int depth)
            {
                try
                {
                    foreach (string archivePath in Directory.EnumerateFiles(dir, "*.*", SearchOption.TopDirectoryOnly).Where(IsSupportedArchive))
                    {
                        if (seenArchives.Add(archivePath))
                            IndexSingleArchive(archivePath, index);
                    }

                    if (depth > 0)
                    {
                        foreach (string subDir in Directory.EnumerateDirectories(dir))
                            ScanDir(subDir, depth - 1);
                    }
                }
                catch { }
            }

            ScanDir(fullFolder, maxSubfolderDepth);
        }

        int flpDepth = !string.IsNullOrWhiteSpace(flpDir) && IsInsideCache(flpDir) ? 4 : 1;
        ScanFolder(flpDir, flpDepth);
        if (!string.IsNullOrWhiteSpace(flpDir))
        {
            try
            {
                string? parent = Directory.GetParent(flpDir)?.FullName;
                ScanFolder(parent, 0);
            }
            catch { }
        }
        ScanFolder(sampleFolder, 0);

        return index;
    }

    private static void IndexSingleArchive(string archivePath, Dictionary<string, List<ArchiveSampleMatch>> index)
    {
        string archiveType = Path.GetExtension(archivePath).TrimStart('.').ToUpperInvariant();
        try
        {
            using IArchive archive = ArchiveFactory.OpenArchive(archivePath);
            foreach (IArchiveEntry entry in archive.Entries)
            {
                if (entry.IsDirectory || string.IsNullOrWhiteSpace(entry.Key))
                    continue;

                string normalizedKey = entry.Key.Replace('\\', '/');
                string fileName = Path.GetFileName(normalizedKey);
                if (string.IsNullOrWhiteSpace(fileName))
                    continue;

                AddMatch(index, fileName, new ArchiveSampleMatch(archivePath, archiveType, entry.Key, entry.Size));

                // If this entry is a nested .zip (e.g. inside a .rar), index its entries too.
                if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        using Stream nestedStream = entry.OpenEntryStream();
                        using var mem = new MemoryStream();
                        nestedStream.CopyTo(mem);
                        mem.Position = 0;
                        using IArchive nestedZip = ArchiveFactory.OpenArchive(mem);
                        foreach (IArchiveEntry nestedEntry in nestedZip.Entries)
                        {
                            if (nestedEntry.IsDirectory || string.IsNullOrWhiteSpace(nestedEntry.Key))
                                continue;
                            string nestedName = Path.GetFileName(nestedEntry.Key.Replace('\\', '/'));
                            if (!string.IsNullOrWhiteSpace(nestedName))
                            {
                                AddMatch(index, nestedName, new ArchiveSampleMatch(
                                    archivePath, archiveType, entry.Key, nestedEntry.Size, nestedEntry.Key));
                            }
                        }
                    }
                    catch { }
                }
            }
        }
        catch
        {
            // Skip unreadable/corrupt/encrypted archives without blocking project load.
        }
    }

    private static void AddMatch(Dictionary<string, List<ArchiveSampleMatch>> index, string fileName, ArchiveSampleMatch match)
    {
        if (!index.TryGetValue(fileName, out var list))
        {
            list = new List<ArchiveSampleMatch>();
            index[fileName] = list;
        }
        list.Add(match);
    }

    /// <summary>
    /// Finds a matching sample inside the indexed archives by relative path suffix or filename.
    /// </summary>
    public static ArchiveSampleMatch? FindSampleInArchives(
        Dictionary<string, List<ArchiveSampleMatch>> index,
        string samplePath)
    {
        if (index.Count == 0 || string.IsNullOrWhiteSpace(samplePath))
            return null;

        string normalizedSample = samplePath.Replace('\\', '/');
        string fileName = Path.GetFileName(normalizedSample);
        if (string.IsNullOrWhiteSpace(fileName) || !index.TryGetValue(fileName, out var matches) || matches.Count == 0)
            return null;

        if (matches.Count == 1)
            return matches[0];

        // Prefer an entry whose normalized path ends with the sample's relative path.
        foreach (ArchiveSampleMatch match in matches)
        {
            string normalizedKey = match.EntryKey.Replace('\\', '/');
            if (normalizedKey.EndsWith(normalizedSample, StringComparison.OrdinalIgnoreCase))
                return match;
        }

        return matches[0];
    }

    /// <summary>
    /// Extracts a single entry (or nested .zip entry) from an archive to the given destination file path.
    /// </summary>
    public static void ExtractEntryToFile(string archivePath, string entryKey, string destinationPath, string? nestedEntryKey = null)
    {
        using IArchive archive = ArchiveFactory.OpenArchive(archivePath);
        foreach (IArchiveEntry entry in archive.Entries)
        {
            if (entry.IsDirectory || string.IsNullOrWhiteSpace(entry.Key))
                continue;

            if (string.Equals(entry.Key, entryKey, StringComparison.OrdinalIgnoreCase))
            {
                using Stream entryStream = entry.OpenEntryStream();
                if (string.IsNullOrEmpty(nestedEntryKey))
                {
                    using FileStream fileStream = File.Create(destinationPath);
                    entryStream.CopyTo(fileStream);
                    return;
                }

                using var mem = new MemoryStream();
                entryStream.CopyTo(mem);
                mem.Position = 0;
                using IArchive nestedZip = ArchiveFactory.OpenArchive(mem);
                foreach (IArchiveEntry nestedEntry in nestedZip.Entries)
                {
                    if (!nestedEntry.IsDirectory && string.Equals(nestedEntry.Key, nestedEntryKey, StringComparison.OrdinalIgnoreCase))
                    {
                        using Stream nestedStream = nestedEntry.OpenEntryStream();
                        using FileStream fileStream = File.Create(destinationPath);
                        nestedStream.CopyTo(fileStream);
                        return;
                    }
                }
            }
        }

        throw new FileNotFoundException($"Entry \"{nestedEntryKey ?? entryKey}\" not found in archive \"{Path.GetFileName(archivePath)}\".");
    }

    /// <summary>
    /// Extracts the archive to a unique temporary directory and returns all .flp projects found inside.
    /// </summary>
    public static ExtractedFlpProject[] ExtractFlpProjects(string archivePath)
    {
        if (!File.Exists(archivePath))
            throw new FileNotFoundException("Archive file not found.", archivePath);

        string archiveType = Path.GetExtension(archivePath).TrimStart('.').ToUpperInvariant();
        string folderName = $"{SanitizeName(Path.GetFileNameWithoutExtension(archivePath))}_{Guid.NewGuid():N}";
        string targetDir = Path.Combine(CacheRoot, folderName);
        Directory.CreateDirectory(targetDir);

        ExtractArchiveSafe(archivePath, targetDir);

        // If the archive (e.g. a .rar) contains nested .zip packages, unpack them one level deep.
        foreach (string nestedZip in Directory.GetFiles(targetDir, "*.zip", SearchOption.AllDirectories))
        {
            string nestedDir = Path.Combine(
                Path.GetDirectoryName(nestedZip) ?? targetDir,
                SanitizeName(Path.GetFileNameWithoutExtension(nestedZip)) + "_unzipped");
            Directory.CreateDirectory(nestedDir);
            ExtractArchiveSafe(nestedZip, nestedDir);
        }

        string[] flpFiles = Directory.GetFiles(targetDir, "*.flp", SearchOption.AllDirectories);
        if (flpFiles.Length == 0)
            throw new InvalidDataException($"No .flp project found inside \"{Path.GetFileName(archivePath)}\".");

        return flpFiles
            .Select(f => new ExtractedFlpProject(f, archiveType, archivePath))
            .ToArray();
    }

    private static void ExtractArchiveSafe(string archivePath, string targetDir)
    {
        string fullTargetRoot = Path.GetFullPath(targetDir) + Path.DirectorySeparatorChar;

        using IArchive archive = ArchiveFactory.OpenArchive(archivePath);
        foreach (IArchiveEntry entry in archive.Entries)
        {
            if (entry.IsDirectory || string.IsNullOrWhiteSpace(entry.Key))
                continue;

            string sanitizedRelative = entry.Key.Replace('/', Path.DirectorySeparatorChar)
                                                .Replace('\\', Path.DirectorySeparatorChar)
                                                .TrimStart(Path.DirectorySeparatorChar);

            string destinationPath = Path.GetFullPath(Path.Combine(targetDir, sanitizedRelative));
            if (!destinationPath.StartsWith(fullTargetRoot, StringComparison.OrdinalIgnoreCase))
                continue; // Reject path traversal (Zip-Slip).

            string? destDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(destDir))
                Directory.CreateDirectory(destDir);

            using Stream entryStream = entry.OpenEntryStream();
            using FileStream fileStream = File.Create(destinationPath);
            entryStream.CopyTo(fileStream);
        }
    }

    private static string SanitizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Archive";
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Trim();
    }
}
