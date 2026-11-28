using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using FlpExtractor.Models;
using FlpExtractor.Services;
using FlpExtractor.Windows;
using Microsoft.Win32;

namespace FlpExtractor;

public partial class MainWindow : Window
{
    private readonly HistoryService _history = new();
    private readonly ObservableCollection<SampleItem> DisplayedSamples = new();

    private List<SampleItem> _allSamples = new();
    private readonly Dictionary<string, (string ProjectName, Dictionary<string, ReportLine> Lines)> _results = new(StringComparer.OrdinalIgnoreCase);

    private string? _currentFlpPath;
    private string _currentFlpName = "";
    private string? _sampleFolder;

    // ===== Bulk Info Panel Fields =====
    private readonly ObservableCollection<BulkSampleItem> BulkDisplayedSamples = new();
    private readonly List<BulkProjectSummary> BulkLoadedProjects = new();
    private readonly List<BulkSampleItem> BulkAllSamples = new();

    public MainWindow()
    {
        InitializeComponent();
        ResultsList.ItemsSource = DisplayedSamples;
        BulkResultsList.ItemsSource = BulkDisplayedSamples;
        _history.Load();
        UpdateCountLabel();
        UpdateBulkCountLabel();
    }

    // ===== Single Project View =====
    private void BulkInfo_Click(object sender, RoutedEventArgs e)
    {
        MainPanelView.Visibility = Visibility.Collapsed;
        BulkInfoPanelView.Visibility = Visibility.Visible;
    }

    private void Graph_Click(object sender, RoutedEventArgs e)
    {
        string bulkInfoDir = System.IO.Path.Combine(AppContext.BaseDirectory, "Bulk Info");

        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select Sample Packs Info Report",
            Filter = "Sample Packs Info Reports (sample_packs_info_*.txt)|sample_packs_info_*.txt|Text files (*.txt)|*.txt|All files (*.*)|*.*",
            InitialDirectory = System.IO.Directory.Exists(bulkInfoDir) ? bulkInfoDir : AppContext.BaseDirectory
        };

        if (dlg.ShowDialog(this) == true)
        {
            var graphWin = new GraphWindow(dlg.FileName) { Owner = this };
            graphWin.Show();
        }
    }

    private void SelectProject_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select project(s) or archive(s)",
            Filter = "FL Studio Projects & Archives (*.flp;*.zip;*.rar)|*.flp;*.zip;*.rar|FL Studio Projects (*.flp)|*.flp|Archives (*.zip;*.rar)|*.zip;*.rar|All files (*.*)|*.*",
            Multiselect = true
        };

        if (dlg.ShowDialog(this) == true && dlg.FileNames.Length > 0)
            OpenProjectInputs(dlg.FileNames, forceBulk: false);
    }

    private static string[] ExpandDroppedPaths(string[] rawPaths)
    {
        var expanded = new List<string>();
        foreach (string path in rawPaths)
        {
            if (string.IsNullOrWhiteSpace(path))
                continue;

            if (Directory.Exists(path))
            {
                try
                {
                    expanded.AddRange(Directory.EnumerateFiles(path, "*.*", SearchOption.TopDirectoryOnly)
                        .Where(IsSupportedFile));
                }
                catch { }
            }
            else if (IsSupportedFile(path))
            {
                expanded.Add(path);
            }
        }
        return expanded.ToArray();
    }

    private void OpenProjectInputs(string[] rawInputPaths, bool forceBulk)
    {
        string[] inputPaths = ExpandDroppedPaths(rawInputPaths);
        if (inputPaths.Length == 0)
            return;

        var resolvedFlps = new List<ExtractedFlpProject>();
        var companionArchives = new List<string>();
        var errors = new List<string>();

        foreach (string path in inputPaths)
        {
            try
            {
                if (ArchiveExtractor.IsSupportedArchive(path))
                {
                    companionArchives.Add(path);
                    resolvedFlps.AddRange(ArchiveExtractor.ExtractFlpProjects(path));
                }
                else
                {
                    resolvedFlps.Add(new ExtractedFlpProject(path, "FLP", path));
                }
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(path)}: {ex.Message}");
            }
        }

        if (resolvedFlps.Count == 0)
        {
            string msg = errors.Count > 0 ? string.Join("\n", errors) : "No valid .flp projects found.";
            MessageBox.Show(this, $"Could not open project:\n{msg}",
                            "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (forceBulk)
        {
            MainPanelView.Visibility = Visibility.Collapsed;
            BulkInfoPanelView.Visibility = Visibility.Visible;
            LoadBulkProjects(resolvedFlps.ToArray(), companionArchives);
        }
        else
        {
            try
            {
                LoadProjects(resolvedFlps.ToArray(), companionArchives);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not open project:\n{ex.Message}",
                                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private static bool IsSupportedFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return false;

        return path.EndsWith(".flp", StringComparison.OrdinalIgnoreCase)
            || ArchiveExtractor.IsSupportedArchive(path);
    }

    private static bool IsSupportedInputPath(string path)
        => !string.IsNullOrWhiteSpace(path) && (Directory.Exists(path) || IsSupportedFile(path));

    private static string[] GetDroppedSupportedFiles(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop))
            return Array.Empty<string>();

        if (data.GetData(DataFormats.FileDrop) is not string[] paths)
            return Array.Empty<string>();

        return paths.Where(IsSupportedInputPath).ToArray();
    }

    private void Window_PreviewDragOver(object sender, DragEventArgs e)
    {
        string[] files = GetDroppedSupportedFiles(e.Data);
        if (files.Length > 0)
        {
            e.Effects = DragDropEffects.Copy;
            DropOverlayTitle.Text = files.Length == 1
                ? $"Drop {Path.GetFileName(files[0])} to load"
                : $"Drop {files.Length} files to load";
            DropOverlay.Visibility = Visibility.Visible;
        }
        else
        {
            e.Effects = DragDropEffects.None;
            DropOverlay.Visibility = Visibility.Collapsed;
        }

        e.Handled = true;
    }

    private void Window_PreviewDragLeave(object sender, DragEventArgs e)
    {
        Point pos = e.GetPosition(this);
        if (pos.X <= 0 || pos.Y <= 0 || pos.X >= ActualWidth || pos.Y >= ActualHeight)
            DropOverlay.Visibility = Visibility.Collapsed;
    }

    private void Window_PreviewDrop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        string[] files = GetDroppedSupportedFiles(e.Data);
        if (files.Length == 0)
            return;

        e.Handled = true;
        OpenProjectInputs(files, forceBulk: BulkInfoPanelView.Visibility == Visibility.Visible);
    }

    private void LoadProjects(ExtractedFlpProject[] projects, IEnumerable<string>? extraArchivePaths = null)
    {
        var allSamples = new List<SampleItem>();
        var skippedProjects = new List<string>();
        var loadedNames = new List<string>();
        bool showPrefix = projects.Length > 1;
        string[] extraArchives = extraArchivePaths?.ToArray() ?? Array.Empty<string>();

        foreach (ExtractedFlpProject proj in projects)
        {
            try
            {
                FlpParseResult parsed = ProjectParser.Parse(proj.FlpPath);
                string projName = Path.GetFileNameWithoutExtension(proj.FlpPath);
                string flpDir = Path.GetDirectoryName(proj.FlpPath) ?? "";
                var archiveIndex = ArchiveExtractor.IndexArchivesInFolders(flpDir, parsed.SampleFolder, extraArchives);

                _currentFlpPath = proj.FlpPath;
                _currentFlpName = projName;
                _sampleFolder = parsed.SampleFolder;
                loadedNames.Add(Path.GetFileName(proj.OriginalArchivePath));

                foreach (string p in parsed.SamplePaths)
                {
                    string? source = Extractor.ResolveSource(p, parsed.SampleFolder, flpDir);
                    bool exists = source != null && File.Exists(source);
                    long size = 0;
                    if (exists)
                    {
                        try { size = new FileInfo(source!).Length; } catch { }
                    }

                    ArchiveSampleMatch? archiveMatch = !exists
                        ? ArchiveExtractor.FindSampleInArchives(archiveIndex, p)
                        : null;

                    if (!exists && archiveMatch != null)
                        size = archiveMatch.SizeBytes;

                    string badgeType = exists
                        ? proj.ArchiveType
                        : archiveMatch?.ArchiveType ?? "";

                    allSamples.Add(new SampleItem
                    {
                        Path = p,
                        Exists = exists,
                        SizeBytes = size,
                        SizeText = (exists || archiveMatch != null) ? ReportWriter.FormatBytes(size) : "N/A",
                        Status = archiveMatch != null
                            ? $"In {archiveMatch.ArchiveType}: {Path.GetFileName(archiveMatch.ArchivePath)}"
                            : "",
                        ArchiveType = badgeType,
                        ArchivePath = exists ? proj.OriginalArchivePath : archiveMatch?.ArchivePath,
                        ArchiveEntryKey = archiveMatch?.EntryKey,
                        ArchiveNestedEntryKey = archiveMatch?.NestedEntryKey,
                        ProjectName = projName,
                        ProjectPath = proj.FlpPath,
                        SampleFolder = parsed.SampleFolder,
                        ShowProjectPrefix = showPrefix
                    });
                }

                _history.Add(new HistoryEntry
                {
                    Timestamp = DateTime.Now,
                    Type = HistoryEventType.ProjectOpened,
                    FlpPath = proj.FlpPath,
                    Success = true,
                    Message = $"Opened project with {parsed.SamplePaths.Count} sample(s) found."
                });
            }
            catch (Exception ex)
            {
                skippedProjects.Add($"{Path.GetFileName(proj.FlpPath)}: {ex.Message}");
            }
        }

        if (loadedNames.Count == 0)
        {
            string details = string.Join("\n", skippedProjects);
            throw new InvalidDataException(string.IsNullOrEmpty(details) ? "No projects could be parsed." : details);
        }

        _allSamples = allSamples;
        _results.Clear();

        ProjectLabel.Text = projects.Length == 1
            ? projects[0].OriginalArchivePath
            : $"{loadedNames.Count} projects loaded: {string.Join(", ", loadedNames.Distinct(StringComparer.OrdinalIgnoreCase))}";
        ExtractAllButton.IsEnabled = _allSamples.Count > 0;

        ApplyFilter();

        long totalBytes = _allSamples.Where(s => s.Exists || s.InArchive).Sum(s => s.SizeBytes);
        TotalSizeLabel.Text = $"Total size: {ReportWriter.FormatBytes(totalBytes)}";

        SetStatus(projects.Length == 1
            ? $"Loaded {_allSamples.Count} sample(s) from {_currentFlpName}."
            : $"Loaded {_allSamples.Count} sample(s) from {loadedNames.Count} project(s).");

        if (skippedProjects.Count > 0)
        {
            MessageBox.Show(this,
                $"Some projects could not be opened:\n\n{string.Join("\n", skippedProjects)}",
                "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ===== Search / Filter =====
    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        => ApplyFilter();

    private void ApplyFilter()
    {
        string q = SearchBox.Text?.Trim() ?? "";
        DisplayedSamples.Clear();
        foreach (var item in _allSamples)
        {
            if (q.Length == 0 ||
                item.Path.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                item.ProjectName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                DisplayedSamples.Add(item);
        }
        UpdateCountLabel();
    }

    private void UpdateCountLabel()
    {
        if (_allSamples.Count == 0)
        {
            CountLabel.Text = "No samples";
        }
        else
        {
            CountLabel.Text = $"{DisplayedSamples.Count} / {_allSamples.Count} samples";
        }
    }

    // ===== Extraction =====
    private void RowExtract_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SampleItem item })
        {
            ExtractOne(item);
        }
    }

    private void RowCopyName_Click(object sender, RoutedEventArgs e)
    {
        string? rawPath = (sender as FrameworkElement)?.DataContext switch
        {
            SampleItem item => item.Path,
            BulkSampleItem bulkItem => bulkItem.Path,
            _ => null
        };

        if (string.IsNullOrWhiteSpace(rawPath))
            return;

        string sampleName = Path.GetFileName(rawPath);
        if (string.IsNullOrEmpty(sampleName))
            sampleName = rawPath;

        try
        {
            Clipboard.SetDataObject(sampleName, true);
            if (BulkInfoPanelView.Visibility == Visibility.Visible)
                BulkStatusText.Text = $"Copied: {sampleName}";
            else
                SetStatus($"Copied: {sampleName}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not copy to clipboard:\n{ex.Message}",
                            "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private ExtractResult CopySampleOrArchive(SampleItem item)
    {
        string projName = string.IsNullOrEmpty(item.ProjectName) ? _currentFlpName : item.ProjectName;
        string flpDir = !string.IsNullOrEmpty(item.ProjectPath)
            ? Path.GetDirectoryName(item.ProjectPath) ?? ""
            : (_currentFlpPath != null ? Path.GetDirectoryName(_currentFlpPath)! : "");
        string? sampleFolder = item.SampleFolder ?? _sampleFolder;

        if (!item.Exists && item.InArchive && item.ArchivePath != null && item.ArchiveEntryKey != null)
            return Extractor.CopySampleFromArchive(item.ArchivePath, item.ArchiveEntryKey, projName, item.ArchiveNestedEntryKey);

        return Extractor.CopySample(item.Path, sampleFolder, projName, flpDir);
    }

    private void ExtractOne(SampleItem item)
    {
        ExtractResult result = CopySampleOrArchive(item);
        string projName = string.IsNullOrEmpty(item.ProjectName) ? _currentFlpName : item.ProjectName;
        string projPath = string.IsNullOrEmpty(item.ProjectPath) ? (_currentFlpPath ?? "") : item.ProjectPath;

        ApplyResult(item, result);
        WriteReport(isExtractAll: false, projPath, projName);
        RecordHistory(HistoryEventType.SampleExtracted, item.Path, result.Success, result.Message, projPath);
        SetStatus(result.Success
            ? $"Extracted: {item.Path}"
            : $"Failed: {item.Path} — {result.Message}");
    }

    private void ExtractAll_Click(object sender, RoutedEventArgs e)
    {
        if (_allSamples.Count == 0) return;

        int ok = 0, failed = 0;

        foreach (var item in _allSamples)
        {
            ExtractResult result = CopySampleOrArchive(item);
            string projPath = string.IsNullOrEmpty(item.ProjectPath) ? (_currentFlpPath ?? "") : item.ProjectPath;
            ApplyResult(item, result);
            RecordHistory(HistoryEventType.SampleExtracted, item.Path, result.Success, result.Message, projPath);
            if (result.Success) ok++; else failed++;
        }

        WriteReport(isExtractAll: true);

        _history.Add(new HistoryEntry
        {
            Timestamp = DateTime.Now,
            Type = HistoryEventType.ExtractAll,
            FlpPath = _currentFlpPath ?? "",
            Success = failed == 0,
            Message = $"Extract All: {ok} OK, {failed} failed."
        });

        SetStatus($"Extract All finished — {ok} OK, {failed} failed.");
        MessageBox.Show(this,
            failed > 0
                ? $"Extract All finished.\nOK: {ok}\nFailed: {failed}"
                : $"Extract All finished successfully.\nCopied: {ok} sample(s).",
            "Extract All", MessageBoxButton.OK,
            failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    private void ApplyResult(SampleItem item, ExtractResult result)
    {
        item.HasFailed = !result.Success;
        item.Extracted = result.Success;
        item.Status = result.Success
            ? $"✓ Copied to {result.DestinationPath}"
            : $"✗ {result.Message}";

        string projPath = string.IsNullOrEmpty(item.ProjectPath) ? (_currentFlpPath ?? "") : item.ProjectPath;
        string projName = string.IsNullOrEmpty(item.ProjectName) ? _currentFlpName : item.ProjectName;
        if (!_results.TryGetValue(projPath, out var projectResults))
        {
            projectResults = (projName, new Dictionary<string, ReportLine>(StringComparer.OrdinalIgnoreCase));
            _results[projPath] = projectResults;
        }

        projectResults.Lines[item.Path] = new ReportLine
        {
            Sample = item.Path,
            Success = result.Success,
            Message = result.Message,
            Destination = result.DestinationPath,
            SizeBytes = item.SizeBytes,
            SizeText = item.SizeText
        };
    }

    private void WriteReport(bool isExtractAll = false, string? flpPath = null, string? flpName = null)
    {
        if (!string.IsNullOrEmpty(flpPath))
        {
            if (_results.TryGetValue(flpPath, out var single))
            {
                string destFolder = Extractor.GetProjectFolder(single.ProjectName);
                ReportWriter.WriteReport(flpPath, single.ProjectName, single.Lines.Values.ToList(), destFolder, isExtractAll);
            }
            return;
        }

        foreach (var (path, entry) in _results)
        {
            string destFolder = Extractor.GetProjectFolder(entry.ProjectName);
            ReportWriter.WriteReport(path, entry.ProjectName, entry.Lines.Values.ToList(), destFolder, isExtractAll);
        }
    }

    private void RecordHistory(HistoryEventType type, string? samplePath, bool success, string message, string? flpPath = null)
    {
        _history.Add(new HistoryEntry
        {
            Timestamp = DateTime.Now,
            Type = type,
            FlpPath = string.IsNullOrEmpty(flpPath) ? (_currentFlpPath ?? "") : flpPath,
            SamplePath = samplePath,
            Success = success,
            Message = message
        });
    }

    private void SetStatus(string text)
        => StatusText.Text = text;

    // ===== Settings menu =====
    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsMenu != null)
        {
            SettingsMenu.PlacementTarget = SettingsButton;
            SettingsMenu.IsOpen = true;
        }
    }

    private void TextColorMenu_Click(object sender, RoutedEventArgs e)
        => ChooseColor("Text color", "TextColor");

    private void AccentColorMenu_Click(object sender, RoutedEventArgs e)
        => ChooseColor("Accent color", "AccentColor");

    private void ChooseColor(string title, string resourceKey)
    {
        var picker = new ColorPickerWindow(title,
            AppearanceSettings.GetColor(Application.Current.Resources, resourceKey),
            AppearanceSettings.GetDefaultColor(resourceKey))
        {
            Owner = this
        };

        if (picker.ShowDialog() == true)
            AppearanceSettings.SetColor(Application.Current.Resources, resourceKey, picker.SelectedColor);
    }

    private void HistoryMenu_Click(object sender, RoutedEventArgs e)
    {
        var win = new HistoryWindow(_history) { Owner = this };
        win.ShowDialog();
    }

    private void ExportMenu_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Export history",
            Filter = "Text file (*.txt)|*.txt|History file (*.json)|*.json|All files (*.*)|*.*",
            FileName = $"history_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
        };

        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                if (string.Equals(Path.GetExtension(dlg.FileName), ".json", StringComparison.OrdinalIgnoreCase))
                    _history.Export(dlg.FileName);
                else
                    File.WriteAllText(dlg.FileName, _history.BuildGroupedText());
                SetStatus($"History exported to {dlg.FileName}");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Export failed:\n{ex.Message}", "Error",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ImportMenu_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Import history",
            Filter = "History file (*.json)|*.json|All files (*.*)|*.*"
        };

        if (dlg.ShowDialog(this) == true)
        {
            var confirm = MessageBox.Show(this,
                "Importing will REPLACE the current history. Continue?",
                "Import History", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                _history.Import(dlg.FileName);
                SetStatus($"History imported from {dlg.FileName}");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Import failed:\n{ex.Message}", "Error",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    // ====================================================================
    // IN-APP BULK INFO PANEL LOGIC (NO POPUP WINDOW)
    // ====================================================================
    private void BulkBack_Click(object sender, RoutedEventArgs e)
    {
        BulkInfoPanelView.Visibility = Visibility.Collapsed;
        MainPanelView.Visibility = Visibility.Visible;
    }

    private void BulkSelectProjects_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select projects or archives for Bulk Info",
            Filter = "FL Studio Projects & Archives (*.flp;*.zip;*.rar)|*.flp;*.zip;*.rar|FL Studio Projects (*.flp)|*.flp|Archives (*.zip;*.rar)|*.zip;*.rar|All files (*.*)|*.*",
            Multiselect = true
        };

        if (dlg.ShowDialog(this) == true && dlg.FileNames.Length > 0)
        {
            OpenProjectInputs(dlg.FileNames, forceBulk: true);
        }
    }

    private void LoadBulkProjects(ExtractedFlpProject[] projects, IEnumerable<string>? extraArchivePaths = null)
    {
        BulkLoadedProjects.Clear();
        BulkAllSamples.Clear();
        var skippedProjects = new List<string>();

        foreach (ExtractedFlpProject proj in projects)
        {
            string file = proj.FlpPath;
            try
            {
                FlpParseResult parsed = ProjectParser.Parse(file);
                string projName = Path.GetFileName(file);
                string flpDir = Path.GetDirectoryName(file) ?? "";
                string ext = Path.GetExtension(file);
                var archiveIndex = ArchiveExtractor.IndexArchivesInFolders(flpDir, parsed.SampleFolder, extraArchivePaths);

                var summary = new BulkProjectSummary
                {
                    ProjectName = projName,
                    ProjectPath = file,
                    Extension = ext
                };

                foreach (string samplePath in parsed.SamplePaths)
                {
                    string? source = Extractor.ResolveSource(samplePath, parsed.SampleFolder, flpDir);
                    bool exists = source != null && File.Exists(source);
                    long size = 0;
                    if (exists)
                    {
                        try { size = new FileInfo(source!).Length; } catch { }
                    }

                    ArchiveSampleMatch? archiveMatch = !exists
                        ? ArchiveExtractor.FindSampleInArchives(archiveIndex, samplePath)
                        : null;

                    if (!exists && archiveMatch != null)
                        size = archiveMatch.SizeBytes;

                    string badgeType = exists
                        ? proj.ArchiveType
                        : archiveMatch?.ArchiveType ?? "";

                    var item = new BulkSampleItem
                    {
                        ProjectName = projName,
                        ProjectPath = file,
                        Path = samplePath,
                        ResolvedPath = source,
                        Exists = exists,
                        SizeBytes = size,
                        SizeText = (exists || archiveMatch != null) ? ReportWriter.FormatBytes(size) : "N/A",
                        Status = exists
                            ? $"✓ Location: {source}"
                            : archiveMatch != null
                                ? $"In {archiveMatch.ArchiveType}: {Path.GetFileName(archiveMatch.ArchivePath)}"
                                : "✗ Missing source file",
                        ArchiveType = badgeType,
                        ArchivePath = exists ? proj.OriginalArchivePath : archiveMatch?.ArchivePath
                    };

                    summary.Samples.Add(item);
                    if (exists || archiveMatch != null)
                    {
                        summary.FoundCount++;
                        summary.TotalSizeBytes += size;
                    }
                    else
                    {
                        summary.MissingCount++;
                    }

                    BulkAllSamples.Add(item);
                }

                BulkLoadedProjects.Add(summary);
            }
            catch (Exception ex)
            {
                skippedProjects.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }
        }

        long globalBytes = BulkAllSamples.Where(s => s.Exists || s.InArchive).Sum(s => s.SizeBytes);
        BulkTotalSizeLabelTop.Text = $"Total Samples Size: {ReportWriter.FormatBytes(globalBytes)}";
        BulkProjectLabel.Text = $"Loaded {BulkLoadedProjects.Count} project(s), {BulkAllSamples.Count} sample(s) total.";
        BulkExportReportButton.IsEnabled = BulkLoadedProjects.Count > 0;
        SamplePacksInfoButton.IsEnabled = BulkLoadedProjects.Count > 0;

        ApplyBulkFilter();
        BulkStatusText.Text = $"Loaded {BulkLoadedProjects.Count} project(s) containing {BulkAllSamples.Count} total sample(s)." +
                              (skippedProjects.Count > 0 ? $" Skipped {skippedProjects.Count}." : "");

        if (skippedProjects.Count > 0)
        {
            const int maxDetails = 8;
            string details = string.Join(Environment.NewLine, skippedProjects.Take(maxDetails));
            if (skippedProjects.Count > maxDetails)
                details += Environment.NewLine + $"...and {skippedProjects.Count - maxDetails} more.";

            MessageBox.Show(this,
                $"Loaded {BulkLoadedProjects.Count} project(s); {skippedProjects.Count} selected project(s) could not be loaded:\n\n{details}",
                "Some Projects Were Skipped", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BulkSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        => ApplyBulkFilter();

    private void ApplyBulkFilter()
    {
        string q = BulkSearchBox.Text?.Trim() ?? "";
        BulkDisplayedSamples.Clear();

        foreach (var item in BulkAllSamples)
        {
            if (q.Length == 0 ||
                item.ProjectName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                item.Path.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                BulkDisplayedSamples.Add(item);
            }
        }

        UpdateBulkCountLabel();
    }

    private void UpdateBulkCountLabel()
    {
        if (BulkAllSamples.Count == 0)
        {
            BulkCountLabel.Text = "No samples";
        }
        else
        {
            BulkCountLabel.Text = $"Showing {BulkDisplayedSamples.Count} / {BulkAllSamples.Count} samples across {BulkLoadedProjects.Count} project(s)";
        }
    }

    private void BulkExportReport_Click(object sender, RoutedEventArgs e)
    {
        if (BulkLoadedProjects.Count == 0) return;

        try
        {
            string bulkDir = Path.Combine(AppContext.BaseDirectory, "Bulk Info");
            Directory.CreateDirectory(bulkDir);

            string timeStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string reportPath = Path.Combine(bulkDir, $"bulk_report_{timeStamp}.txt");

            var sb = new StringBuilder();
            sb.AppendLine("================================================================");
            sb.AppendLine("                     BULK EXTRACTION REPORT");
            sb.AppendLine("================================================================");
            sb.AppendLine($"Date / Time        : {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Total Projects     : {BulkLoadedProjects.Count}");
            sb.AppendLine($"Total Samples      : {BulkAllSamples.Count}");
            long globalBytes = BulkAllSamples.Where(s => s.Exists).Sum(s => s.SizeBytes);
            sb.AppendLine($"Total Samples Size : {ReportWriter.FormatBytes(globalBytes)}");
            int totalFound = BulkAllSamples.Count(s => s.Exists);
            int totalMissing = BulkAllSamples.Count(s => !s.Exists);
            sb.AppendLine($"Found (OK)         : {totalFound}");
            sb.AppendLine($"Missing            : {totalMissing}");
            sb.AppendLine($"Report File        : {reportPath}");
            sb.AppendLine("----------------------------------------------------------------");
            sb.AppendLine();

            foreach (var proj in BulkLoadedProjects)
            {
                sb.AppendLine("================================================================");
                sb.AppendLine($"PROJECT: {proj.ProjectName}");
                sb.AppendLine($"Path   : {proj.ProjectPath}");
                sb.AppendLine($"Stats  : {proj.Samples.Count} sample(s) | Found: {proj.FoundCount} | Missing: {proj.MissingCount} | Project Total Size: {ReportWriter.FormatBytes(proj.TotalSizeBytes)}");
                sb.AppendLine("----------------------------------------------------------------");

                if (proj.Samples.Count == 0)
                {
                    sb.AppendLine("  No samples found in project.");
                }
                else
                {
                    foreach (var s in proj.Samples)
                    {
                        if (s.Exists)
                        {
                            sb.AppendLine($"  [  OK  ] {s.Path} ({s.SizeText})");
                            sb.AppendLine($"           -> Location: {s.ResolvedPath}");
                        }
                        else
                        {
                            sb.AppendLine($"  [MISSING] {s.Path} ({s.SizeText})");
                            sb.AppendLine($"           -> Status: Source file not found.");
                        }
                    }
                }
                sb.AppendLine();
            }

            File.WriteAllText(reportPath, sb.ToString());

            MessageBox.Show(this,
                $"Bulk report exported successfully!\n\n" +
                $"Projects: {BulkLoadedProjects.Count}\n" +
                $"Total Samples: {BulkAllSamples.Count}\n" +
                $"Total Size: {ReportWriter.FormatBytes(globalBytes)}\n\n" +
                $"Saved to:\n{reportPath}",
                "Export Report", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to export bulk report:\n{ex.Message}",
                            "Export Report", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SamplePacksInfo_Click(object sender, RoutedEventArgs e)
    {
        if (BulkLoadedProjects.Count == 0)
        {
            MessageBox.Show(this, "Please select at least 1 project first before running Sample Packs Info.",
                            "Sample Packs Info", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new OpenFolderDialog
        {
            Title = "Select Root Sample Packs Folder"
        };

        if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            try
            {
                BulkStatusText.Text = "Scanning sample packs directory...";
                string reportPath = SamplePackAnalyzer.AnalyzeAndReport(dlg.FolderName, BulkLoadedProjects, BulkAllSamples);
                BulkStatusText.Text = $"Sample Packs Info report generated at {reportPath}";

                MessageBox.Show(this,
                    $"Sample Packs Info report generated successfully!\n\n" +
                    $"Sample Packs Root:\n{dlg.FolderName}\n\n" +
                    $"Saved to:\n{reportPath}",
                    "Sample Packs Info", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Sample Packs Info analysis failed:\n{ex.Message}",
                                "Sample Packs Info", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _history.Save();
        base.OnClosed(e);
    }
}