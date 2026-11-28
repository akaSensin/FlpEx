using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace FlpExtractor.Services;

public static class AppearanceSettings
{
    private static readonly string SettingsPath = Path.Combine(AppContext.BaseDirectory, "appearance.json");
    private static readonly string LegacySettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Flpex",
        "appearance.json");

    private static readonly Color DefaultColor = Color.FromRgb(242, 244, 248);

    private sealed class StoredColors
    {
        public string Text { get; set; } = "#F2F4F8";
        public string Accent { get; set; } = "#F2F4F8";
    }

    public static void Load(ResourceDictionary resources)
    {
        StoredColors colors;
        try
        {
            string? path = File.Exists(SettingsPath)
                ? SettingsPath
                : File.Exists(LegacySettingsPath) ? LegacySettingsPath : null;
            colors = path != null
                ? JsonSerializer.Deserialize<StoredColors>(File.ReadAllText(path)) ?? new StoredColors()
                : new StoredColors();
        }
        catch
        {
            colors = new StoredColors();
        }

        if (TryParseColor(colors.Text, out Color textColor))
            ApplyColor(resources, "TextColor", "TextBrush", textColor);
        if (TryParseColor(colors.Accent, out Color accentColor))
            ApplyAccent(resources, accentColor);

        if (!File.Exists(SettingsPath) && File.Exists(LegacySettingsPath))
            Save(resources);
    }

    public static Color GetColor(ResourceDictionary resources, string key)
        => (Color)(FindResource(resources, key) ?? throw new KeyNotFoundException(key));

    public static Color GetDefaultColor(string key)
    {
        if (key is "TextColor" or "AccentColor")
            return DefaultColor;
        throw new ArgumentOutOfRangeException(nameof(key));
    }

    public static void SetColor(ResourceDictionary resources, string key, Color color)
    {
        if (key == "TextColor")
            ApplyColor(resources, "TextColor", "TextBrush", color);
        else if (key == "AccentColor")
            ApplyAccent(resources, color);
        else
            throw new ArgumentOutOfRangeException(nameof(key));

        Save(resources);
    }

    public static bool TryParseColor(string? value, out Color color)
    {
        color = Colors.Transparent;
        if (string.IsNullOrWhiteSpace(value)) return false;
        string hex = value.Trim();
        if (!hex.StartsWith('#')) hex = "#" + hex;
        if (hex.Length != 7 && hex.Length != 9) return false;

        try
        {
            color = (Color)ColorConverter.ConvertFromString(hex)!;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void ApplyAccent(ResourceDictionary resources, Color color)
    {
        ApplyColor(resources, "AccentColor", "AccentBrush", color);
        Color hover = Color.FromRgb(
            (byte)Math.Min(255, color.R + 40),
            (byte)Math.Min(255, color.G + 40),
            (byte)Math.Min(255, color.B + 40));
        resources["AccentHoverColor"] = hover;
        resources["AccentHoverBrush"] = new SolidColorBrush(hover);
    }

    private static void ApplyColor(ResourceDictionary resources, string colorKey, string brushKey, Color color)
    {
        resources[colorKey] = color;
        resources[brushKey] = new SolidColorBrush(color);
    }

    private static object? FindResource(ResourceDictionary resources, string key)
    {
        if (resources.Contains(key)) return resources[key];
        for (int i = resources.MergedDictionaries.Count - 1; i >= 0; i--)
        {
            object? value = FindResource(resources.MergedDictionaries[i], key);
            if (value != null) return value;
        }
        return null;
    }

    private static void Save(ResourceDictionary resources)
    {
        var colors = new StoredColors
        {
            Text = GetColor(resources, "TextColor").ToString(),
            Accent = GetColor(resources, "AccentColor").ToString()
        };

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(colors));
        }
        catch
        {
            // Keep the current appearance for this session if settings cannot be saved.
        }
    }
}