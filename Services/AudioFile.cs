namespace FlpExtractor.Services;

/// <summary>Shared helpers for recognizing audio sample files.</summary>
public static class AudioFile
{
    private static readonly string[] Extensions =
    {
        ".wav", ".mp3", ".flac", ".ogg", ".aif", ".aiff", ".opus", ".wma",
        ".m4a", ".mid", ".midi", ".snd", ".au", ".mp2", ".mp4", ".aac",
        ".ac3", ".raw", ".rex", ".rx2", ".loop"
    };

    public static bool IsAudio(string pathOrName) =>
        Extensions.Any(ext => pathOrName.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
}
