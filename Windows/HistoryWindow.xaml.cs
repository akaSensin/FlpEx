using System.Text;
using System.Windows;
using System.Windows.Controls;
using FlpExtractor.Services;

namespace FlpExtractor.Windows;

public partial class HistoryWindow : Window
{
    private readonly HistoryService _history;

    public HistoryWindow(HistoryService history)
    {
        InitializeComponent();
        _history = history;
        Refresh();
    }

    private void HistorySearchBox_TextChanged(object sender, TextChangedEventArgs e)
        => Refresh();

    private void Refresh()
    {
        string query = HistorySearchBox.Text?.Trim() ?? "";
        HistoryText.Text = BuildHistoryText(query);
        HistoryCount.Text = _history.Entries.Count > 0
            ? $"{_history.Entries.Count} event(s)"
            : "No history";
    }

    /// <summary>
    /// Builds the grouped, readable history log (same format used for export),
    /// applying the optional search filter.
    /// </summary>
    private string BuildHistoryText(string query)
    {
        string full = _history.BuildGroupedText();
        if (full == "No history yet.") return full;
        if (string.IsNullOrEmpty(query)) return full;

        // Filter lines by the query, keeping separators and headers.
        var sb = new StringBuilder();
        int shown = 0;
        foreach (var line in full.Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            bool isSeparator = trimmed.Length > 0 && trimmed.All(c => c == '_' || c == '-' || c == ' ');
            if (isSeparator || ((trimmed.StartsWith("PROJECT", StringComparison.OrdinalIgnoreCase)
                                 || trimmed.StartsWith("[")) && shown > 0)
                || Matches(query, trimmed))
            {
                sb.AppendLine(trimmed);
                if (!trimmed.StartsWith("PROJECT", StringComparison.OrdinalIgnoreCase) && trimmed.StartsWith("["))
                    shown++;
            }
        }
        HistoryCount.Text = shown + " line(s)";
        return sb.ToString();
    }

    private static bool Matches(string query, string line)
        => query.Length == 0 || line.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
}
