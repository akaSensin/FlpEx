using System.IO;

namespace FlpExtractor.Services;

/// <summary>
/// Dispatches to the parser for supported project formats.
/// </summary>
public static class ProjectParser
{
    public static FlpParseResult Parse(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".flp" => FlpParser.Parse(path),
            _ => throw new InvalidDataException("Unsupported project format.")
        };
    }
}
