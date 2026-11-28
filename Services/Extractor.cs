using System.IO;

namespace FlpExtractor.Services;

/// <summary>Outcome of copying a single sample.</summary>
public class ExtractResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public string? DestinationPath { get; set; }
}

/// <summary>
/// Handles copying sample files. SAFETY GUARANTEES:
///  - READ-ONLY over the source: sources are only read, never modified.
///  - COPY-ONLY: sources are never cut, moved or deleted.
///  - Writes happen ONLY inside the app's own "Extract" folder.
///  - No File.Delete / Directory.Delete / File.Move is ever used.
///  - Existing destination files are never overwritten (a unique name is used).
/// </summary>
public static class Extractor
{
    /// <summary>Root "Extract" folder, located next to the app (created lazily on first extract).</summary>
    public static string GetExtractRoot()
        => Path.Combine(AppContext.BaseDirectory, "Extract");

    /// <summary>Folder for a specific FLP project inside the Extract root.</summary>
    public static string GetProjectFolder(string flpName)
        => Path.Combine(GetExtractRoot(), SanitizeName(flpName));

    /// <summary>
    /// Resolves a sample reference to an existing file, trying:
    /// 1) the path as-is,
    /// 2) relative to sampleFolder / flpDir (when unrooted),
    /// 3) by filename inside flpDir / sampleFolder (including subdirectories for unpacked archives).
    /// </summary>
    public static string? ResolveSource(string samplePath, string? sampleFolder, string flpDir)
    {
        try
        {
            if (File.Exists(samplePath)) return samplePath;

            var candidates = new[] { sampleFolder, flpDir };

            if (!Path.IsPathRooted(samplePath))
            {
                foreach (var folder in candidates)
                {
                    if (string.IsNullOrEmpty(folder)) continue;
                    string candidate = Path.Combine(folder, samplePath);
                    if (File.Exists(candidate)) return candidate;
                }
            }

            string fileName = Path.GetFileName(samplePath.Replace('\\', Path.DirectorySeparatorChar));
            if (!string.IsNullOrWhiteSpace(fileName))
            {
                foreach (var folder in candidates)
                {
                    if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
                    string direct = Path.Combine(folder, fileName);
                    if (File.Exists(direct)) return direct;
                }

                // If the FLP is inside an unpacked archive folder, search the entire unpacked archive root too.
                string? cacheRoot = !string.IsNullOrEmpty(flpDir) ? ArchiveExtractor.GetCacheArchiveRoot(flpDir) : null;
                if (cacheRoot != null && Directory.Exists(cacheRoot))
                {
                    string? match = Directory.EnumerateFiles(cacheRoot, fileName, SearchOption.AllDirectories).FirstOrDefault();
                    if (match != null) return match;
                }
            }
        }
        catch
        {
            // Malformed path -> treat as unresolvable.
        }
        return null;
    }

    /// <summary>Copies a single sample into the project's extract folder. Returns a result, never throws.</summary>
    public static ExtractResult CopySample(string samplePath, string? sampleFolder, string flpName, string flpDir)
    {
        try
        {
            string? source = ResolveSource(samplePath, sampleFolder, flpDir);
            if (source == null)
                return new ExtractResult { Success = false, Message = "Source file not found." };

            string projectFolder = EnsureInsideExtractRoot(GetProjectFolder(flpName));
            Directory.CreateDirectory(projectFolder);

            string dest = GetUniqueDestination(projectFolder, Path.GetFileName(source));
            File.Copy(source, dest, overwrite: false); // never overwrite an existing file

            return new ExtractResult { Success = true, Message = "Copied", DestinationPath = dest };
        }
        catch (Exception ex)
        {
            return new ExtractResult { Success = false, Message = ex.Message };
        }
    }

    /// <summary>Extracts a single sample from an archive entry into the project's extract folder.</summary>
    public static ExtractResult CopySampleFromArchive(
        string archivePath,
        string entryKey,
        string flpName,
        string? nestedEntryKey = null)
    {
        try
        {
            string projectFolder = EnsureInsideExtractRoot(GetProjectFolder(flpName));
            Directory.CreateDirectory(projectFolder);

            string effectiveKey = nestedEntryKey ?? entryKey;
            string fileName = Path.GetFileName(effectiveKey.Replace('\\', '/'));
            string dest = GetUniqueDestination(projectFolder, fileName);
            ArchiveExtractor.ExtractEntryToFile(archivePath, entryKey, dest, nestedEntryKey);

            return new ExtractResult { Success = true, Message = "Extracted from archive", DestinationPath = dest };
        }
        catch (Exception ex)
        {
            return new ExtractResult { Success = false, Message = ex.Message };
        }
    }

    /// <summary>
    /// Guarantees the given folder is inside the app's Extract root, so the app
    /// can never write outside of its own folder. Throws otherwise.
    /// </summary>
    private static string EnsureInsideExtractRoot(string folder)
    {
        string root = Path.GetFullPath(GetExtractRoot());
        string full = Path.GetFullPath(folder);
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Refusing to write outside the app's Extract folder.");
        return full;
    }

    private static string SanitizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Project";
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Trim();
    }

    private static string GetUniqueDestination(string folder, string fileName)
    {
        string dest = Path.Combine(folder, fileName);
        if (!File.Exists(dest)) return dest;

        string name = Path.GetFileNameWithoutExtension(fileName);
        string ext = Path.GetExtension(fileName);
        int i = 1;
        while (File.Exists(Path.Combine(folder, $"{name}_{i}{ext}"))) i++;
        return Path.Combine(folder, $"{name}_{i}{ext}");
    }
}
