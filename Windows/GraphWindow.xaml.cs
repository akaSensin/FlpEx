using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using FlpExtractor.Services;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace FlpExtractor.Windows;

public partial class GraphWindow : Window
{
    private GraphReportData? _data;
    private bool _showingPacks = true;

    public GraphWindow()
    {
        InitializeComponent();
        Loaded += OnWindowLoaded;
        SizeChanged += OnWindowSizeChanged;
    }

    public GraphWindow(string reportFilePath) : this()
    {
        // Store path; render happens after Loaded fires
        _pendingReportPath = reportFilePath;
    }

    private string? _pendingReportPath;

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (_pendingReportPath != null)
        {
            LoadFromFile(_pendingReportPath);
            _pendingReportPath = null;
        }
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_data != null)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, RefreshChart);
    }

    private void LoadReport_Click(object sender, RoutedEventArgs e)
    {
        string bulkInfoDir = IOPath.Combine(AppContext.BaseDirectory, "Bulk Info");
        var dlg = new OpenFileDialog
        {
            Title = "Select Sample Packs Info Report",
            Filter = "Sample Packs Info Reports (sample_packs_info_*.txt)|sample_packs_info_*.txt|Text files (*.txt)|*.txt|All files (*.*)|*.*",
            InitialDirectory = Directory.Exists(bulkInfoDir) ? bulkInfoDir : AppContext.BaseDirectory
        };
        if (dlg.ShowDialog(this) == true)
            LoadFromFile(dlg.FileName);
    }

    private void LoadFromFile(string filePath)
    {
        try
        {
            _data = ReportGraphParser.Parse(filePath);
            ReportFileLabel.Text = IOPath.GetFileName(filePath);
            MetaLabel.Text = $"Generated: {_data.GeneratedAt}   |   Projects: {_data.TotalProjects}" +
                             $"   |   Pack Folders: {_data.Packs.Count}   |   Unique Samples: {_data.Samples.Count}";
            _showingPacks = true;
            SetTab(packsActive: true);
            RefreshChart();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to load report:\n{ex.Message}", "Graph Error",
                            MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void TabPacks_Click(object sender, RoutedEventArgs e)
    {
        if (_data == null) return;
        _showingPacks = true;
        SetTab(packsActive: true);
        RefreshChart();
    }

    private void TabSamples_Click(object sender, RoutedEventArgs e)
    {
        if (_data == null) return;
        _showingPacks = false;
        SetTab(packsActive: false);
        RefreshChart();
    }

    private void SetTab(bool packsActive)
    {
        TabPacksBtn.Style = packsActive
            ? (Style)FindResource("TabBtnActive")
            : (Style)FindResource("TabBtnInactive");
        TabSamplesBtn.Style = !packsActive
            ? (Style)FindResource("TabBtnActive")
            : (Style)FindResource("TabBtnInactive");
    }

    private void RefreshChart()
    {
        if (_showingPacks) RenderPacksChart();
        else RenderSamplesChart();
    }

    private void RenderPacksChart()
    {
        ChartStack.Children.Clear();
        if (_data == null) return;

        var packs = _data.Packs
            .Where(p => p.UsedFiles > 0)
            .OrderByDescending(p => p.UsagePercent)
            .ToList();

        if (packs.Count == 0)
        {
            ChartSubtitle.Text = "No matched pack folders — run Sample Packs Info first";
            StatusLabel.Text = "No sample pack usage data found in this report.";
            ChartStack.Children.Add(MakeEmptyNote("No matched sample pack folders found in this report.\nMake sure you selected projects in Bulk Info before generating the report."));
            return;
        }

        ChartSubtitle.Text = $"Showing all {packs.Count} matched pack(s) — sorted by usage rate";

        double maxPct = packs.Max(p => p.UsagePercent);
        if (maxPct <= 0) maxPct = 1;

        for (int i = 0; i < packs.Count; i++)
        {
            var p = packs[i];
            Color barColor = AppearanceSettings.GetColor(Application.Current.Resources, "AccentColor");
            // Normalise bar width relative to the highest usage pack (so highest is always 100%)
            double barFraction = p.UsagePercent / maxPct;

            var row = MakeBarRow(
                label: p.Name,
                barFraction: barFraction,
                barColor: barColor,
                primaryLabel: $"{p.UsagePercent:F1}%",
                secondaryLabel: $"{p.UsedFiles}/{p.TotalFiles} files   {p.UsedSizeText}",
                tooltip: $"{p.Name}\nUsed: {p.UsedFiles} of {p.TotalFiles} total files ({p.UsagePercent:F1}%)\nUsed size: {p.UsedSizeText}"
            );
            ChartStack.Children.Add(row);
        }

        var top = packs[0];
        StatusLabel.Text = $"Most used: \"{top.Name}\" — {top.UsagePercent:F1}% usage rate ({top.UsedFiles} of {top.TotalFiles} files)";
    }

    private void RenderSamplesChart()
    {
        ChartStack.Children.Clear();
        if (_data == null) return;

        var samples = _data.Samples
            .OrderByDescending(s => s.UsageCount)
            .ToList(); // Show ALL samples from report, no artificial limit

        if (samples.Count == 0)
        {
            ChartSubtitle.Text = "No sample usage data found";
            StatusLabel.Text = "No sample usage data in this report.";
            ChartStack.Children.Add(MakeEmptyNote("No sample usage data found in this report."));
            return;
        }

        ChartSubtitle.Text = $"Showing all {samples.Count} sample(s) — sorted by usage count";

        int maxCount = samples.Max(s => s.UsageCount);
        if (maxCount <= 0) maxCount = 1;

        for (int i = 0; i < samples.Count; i++)
        {
            var s = samples[i];
            Color barColor = AppearanceSettings.GetColor(Application.Current.Resources, "AccentColor");
            double barFraction = (double)s.UsageCount / maxCount;

            var row = MakeBarRow(
                label: s.Name,
                barFraction: barFraction,
                barColor: barColor,
                primaryLabel: $"{s.UsageCount}×",
                secondaryLabel: s.SizeText,
                tooltip: $"{s.Name}\nUsed in {s.UsageCount} project(s)\nSize: {s.SizeText}\nPath: {s.SamplePath}"
            );
            ChartStack.Children.Add(row);
        }

        var top = samples[0];
        StatusLabel.Text = $"Most used: \"{top.Name}\" — used in {top.UsageCount} project(s)";
    }

    /// <summary>
    /// Builds a single chart bar row as a Grid with:
    ///   [Col 0 - 200px]: Label
    ///   [Col 1 - *]:     Bar (track + animated fill using width-proportional Grid columns)
    ///   [Col 2 - 90px]:  Primary % / count label + secondary info
    /// </summary>
    private UIElement MakeBarRow(string label, double barFraction, Color barColor,
                                  string primaryLabel, string secondaryLabel, string tooltip)
    {
        var rowGrid = new Grid { Margin = new Thickness(0, 0, 0, 12), ToolTip = tooltip };
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });

        // Name label
        var nameText = new TextBlock
        {
            Text = label,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 14, 0),
            ToolTip = label
        };
        nameText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        Grid.SetColumn(nameText, 0);
        rowGrid.Children.Add(nameText);

        // Bar container: track background + fill via proportional sub-grid
        var barContainer = new Grid { VerticalAlignment = VerticalAlignment.Center, Height = 22 };

        // Track background
        var track = new Rectangle
        {
            RadiusX = 5, RadiusY = 5,
            Fill = Application.Current.FindResource("Panel2Brush") as Brush
        };
        barContainer.Children.Add(track);

        // Fill bar using proportional columns (scales automatically with container)
        var barInnerGrid = new Grid();
        // Filled column: barFraction of total
        barInnerGrid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(barFraction, GridUnitType.Star)
        });
        // Empty column: remaining
        barInnerGrid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1.0 - barFraction, GridUnitType.Star)
        });

        var fillRect = new Rectangle
        {
            RadiusX = 5, RadiusY = 5,
        };
        fillRect.SetResourceReference(Shape.FillProperty, "AccentBrush");
        Grid.SetColumn(fillRect, 0);
        barInnerGrid.Children.Add(fillRect);

        // Animate the fill column width from 0 to barFraction
        AnimateBarIn(fillRect, barColor);

        barContainer.Children.Add(barInnerGrid);
        Grid.SetColumn(barContainer, 1);
        rowGrid.Children.Add(barContainer);

        // Right labels
        var labelPanel = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0)
        };
        var primaryText = new TextBlock
        {
            Text = primaryLabel,
            FontSize = 13,
            FontWeight = FontWeights.Bold
        };
        primaryText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        labelPanel.Children.Add(primaryText);
        if (!string.IsNullOrWhiteSpace(secondaryLabel))
        {
            labelPanel.Children.Add(new TextBlock
            {
                Text = secondaryLabel,
                FontSize = 10,
                Foreground = Application.Current.FindResource("TextMutedBrush") as Brush,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
        }
        Grid.SetColumn(labelPanel, 2);
        rowGrid.Children.Add(labelPanel);

        return rowGrid;
    }

    /// <summary>Animates the fill bar from opacity 0 to 1 and a subtle scale-in effect.</summary>
    private static void AnimateBarIn(UIElement element, Color color)
    {
        element.Opacity = 0;
        var anim = new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(400)))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            BeginTime = TimeSpan.FromMilliseconds(50)
        };
        element.BeginAnimation(OpacityProperty, anim);
    }

    private static UIElement MakeEmptyNote(string message)
    {
        return new TextBlock
        {
            Text = message,
            FontSize = 13,
            Foreground = Application.Current.FindResource("TextMutedBrush") as Brush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 20, 0, 0)
        };
    }
}
