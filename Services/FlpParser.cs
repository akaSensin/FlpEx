using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace FlpExtractor.Services;

public class FlpParseResult
{
    public List<string> SamplePaths { get; }
    public string? SampleFolder { get; }

    public FlpParseResult(List<string> samplePaths, string? sampleFolder)
    {
        SamplePaths = samplePaths;
        SampleFolder = sampleFolder;
    }
}

public static class FlpParser
{
    private const int MinStringLength = 3;

    private static readonly System.Text.RegularExpressions.Regex RootedPath =
        new(@"^[A-Za-z]:[\\/]", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static FlpParseResult Parse(string flpPath)
    {
        if (string.IsNullOrWhiteSpace(flpPath) || !File.Exists(flpPath))
            throw new FileNotFoundException("FLP file not found.", flpPath);

        byte[] data = File.ReadAllBytes(flpPath);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Structured FLP Event Parsing (Handles FL Studio binary event stream)
        ParseFlpEvents(data, paths, folders);

        // 2. Fallback / supplementary string extraction (ASCII & UTF-16LE scanning)
        ExtractAsciiStrings(data, paths, folders);
        ExtractUtf16Strings(data, paths, folders);

        return new FlpParseResult(paths.ToList(), folders.FirstOrDefault());
    }

    private static bool IsAudioFile(string s) =>
        AudioFile.IsAudio(s);

    private static void Consider(string raw, HashSet<string> paths, HashSet<string> folders)
    {
        // BUG FIX #5: Strip null/control chars, enforce minimum meaningful path length
        string s = raw.Trim('\0', ' ', '\r', '\n', '\t');

        // Remove embedded null chars that can appear in UTF-16 decoded binary junk
        if (s.IndexOf('\0') >= 0)
            s = s.Replace("\0", "");

        // Must be at least 8 chars and contain a path separator or dot to be a real path
        if (s.Length < 8) return;

        if (IsAudioFile(s) && (s.Contains('\\') || s.Contains('/') || s.Contains('.')))
        {
            // Extra guard: reject strings with obvious binary garbage chars
            if (!s.Any(c => c < 0x09 || (c > 0x0D && c < 0x20)))
                paths.Add(s);
        }

        if (RootedPath.IsMatch(s) && (s.EndsWith('\\') || s.EndsWith('/')))
            folders.Add(s);
    }

    private static void ParseFlpEvents(byte[] b, HashSet<string> paths, HashSet<string> folders)
    {
        int flhdIdx = -1;
        for (int k = 0; k <= b.Length - 4; k++)
        {
            if (b[k] == 'F' && b[k + 1] == 'L' && b[k + 2] == 'h' && b[k + 3] == 'd')
            {
                flhdIdx = k;
                break;
            }
        }
        if (flhdIdx < 0) return;

        if (flhdIdx > b.Length - 8)
            return;

        int headerLen = BitConverter.ToInt32(b, flhdIdx + 4);
        long fldtOffset = (long)flhdIdx + 8 + headerLen;
        if (headerLen < 0 || fldtOffset > b.Length - 8)
            return;

        int fldtIdx = (int)fldtOffset;
        if (b[fldtIdx] != 'F' || b[fldtIdx + 1] != 'L' || b[fldtIdx + 2] != 'd' || b[fldtIdx + 3] != 't')
            return;

        int streamStart = fldtIdx + 8;
        int i = streamStart, n = b.Length;

        while (i < n)
        {
            int ev = b[i++];
            if (ev < 0x40) i += 1;
            else if (ev < 0x80) i += 2;
            else if (ev < 0xC0) i += 4;
            else
            {
                int dataLen = 0;
                int shift = 0;
                bool validVarInt = true;
                while (i < n)
                {
                    int c = b[i++];
                    if (shift >= 28)
                    {
                        validVarInt = false;
                        break;
                    }
                    dataLen |= (c & 0x7f) << shift;
                    if ((c & 0x80) == 0) break;
                    shift += 7;
                }

                if (!validVarInt || dataLen < 0 || dataLen > n - i)
                    break;

                byte[] raw = new byte[dataLen];
                Array.Copy(b, i, raw, 0, dataLen);
                i += dataLen;

                // UTF-8 / ASCII string
                string asciiStr = Encoding.UTF8.GetString(raw);
                Consider(asciiStr, paths, folders);

                // UTF-16LE string
                if (dataLen >= 2)
                {
                    string utf16Str = Encoding.Unicode.GetString(raw);
                    Consider(utf16Str, paths, folders);
                }
            }
        }
    }

    private static void ExtractAsciiStrings(byte[] data, HashSet<string> paths, HashSet<string> folders)
    {
        int n = data.Length;
        int i = 0;
        while (i < n)
        {
            if (data[i] >= 0x20 && data[i] <= 0x7e)
            {
                int start = i;
                while (i < n && data[i] >= 0x20 && data[i] <= 0x7e) i++;
                if (i - start >= MinStringLength)
                    Consider(Encoding.ASCII.GetString(data, start, i - start), paths, folders);
            }
            else
            {
                i++;
            }
        }
    }

    private static void ExtractUtf16Strings(byte[] data, HashSet<string> paths, HashSet<string> folders)
    {
        int n = data.Length;
        int i = 0;
        while (i < n - 1)
        {
            if (data[i] >= 0x20 && data[i] <= 0x7e && data[i + 1] == 0x00)
            {
                int start = i;
                while (i + 1 < n && data[i] >= 0x20 && data[i] <= 0x7e && data[i + 1] == 0x00) i += 2;
                int len = i - start;
                if (len >= MinStringLength * 2)
                {
                    var sb = new StringBuilder(len / 2);
                    for (int k = start; k < i; k += 2) sb.Append((char)data[k]);
                    Consider(sb.ToString(), paths, folders);
                }
            }
            else
            {
                i++;
            }
        }
    }
}
