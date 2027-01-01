using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using SetupKit.Core;
using SetupKit.Windows;

namespace SetupKit.App;

public partial class MainWindow : Window
{
    readonly ISettings system;
    readonly Action<Entry> openPage;
    readonly Func<GuideContext> readContext;
    readonly Func<CancellationToken, ComputerInfo> graphicsInfo;
    readonly Engine engine;
    readonly PresetLibrary library;
    readonly string statePath;
    readonly Row[] rows;
    List<HistoryLine> history = [];
    Profile profile = new();
    string page = nameof(AllPage);
    readonly string preferencesDirectory;
    bool ready;
    bool savingAllowed = true;
    string? warningKey;
    object[] warningDetails = [];
    bool InPresets => page == nameof(PresetsPage);
    bool InDiagnostics => page == nameof(DiagnosticsPage);
    bool InDrivers => page == nameof(DriversPage);
    bool InSetup => page == nameof(SetupPage);
    bool InBackup => page == nameof(BackupPage);
    bool InHistory => page == nameof(HistoryPage);
    bool InList => page == nameof(ListPage);
    public record Session(string Profile, string[] Done);
    public record Section(string Name, Row[] Rows, bool ShowHeading) { public int Count => Rows.Length; }

    public MainWindow() : this(new WindowsSettings(), DisplayPreferences.DataDirectory)
    { }

    public MainWindow(ISettings settings, string directory, IWinGet? packages = null,
        Func<CancellationToken, ComputerInfo>? detect = null, IDriverPlatform? drivers = null,
        Action<Entry>? openPage = null, Func<GuideContext>? readContext = null,
        IOptionalTools? optional = null)
    {
        rows = Catalog.All.Select(e => new Row(e, optional)).ToArray();
        this.openPage = openPage ?? WindowsSettings.OpenPage;
        this.readContext = readContext ?? WindowsSettings.ReadGuideContext;
        preferencesDirectory = directory;
        var preferences = DisplayPreferences.Load(directory, out bool invalid);
        L.IsEnglish = preferences.Language == "en";
        InitializeComponent();
        VersionLabel.Text = "Win11 Setup Kit   ·   v" + ReleaseInfo.Version;
        LanguagePicker.SelectedIndex = L.IsEnglish ? 1 : 0;
        ThemePicker.SelectedIndex = preferences.Theme == "dark" ? 1 : 0;
        ApplyLanguage();
        ApplyTheme();
        Backup.Initialize(directory);
        graphicsInfo = detect ?? SetupPlatform.Computer;
        Setup.Configure(directory, packages, detect);
        Setup.ShowPreview += () => Search.Text = "A02";
        Drivers.Initialize(directory, drivers);
        Diagnostics.Configure(new DiagnosticPlatform(directory), () =>
        {
            var context = this.readContext();
            return new Compatibility(context.Build, System.Runtime.InteropServices.RuntimeInformation.OSArchitecture,
                WindowsSettings.HasBattery(), DiagnosticPlatform.HasWifi(), context.DisplayCount,
                rows.Count(r => r.Info.Automatic && r.Available), rows.Count(r => r.Info.Automatic),
                rows.Where(r => context.Blocked(r.Info)).Select(r => context.PageFor(r.Info)).Distinct().Count(),
                (packages ?? new WinGet()).Available);
        });
        Drivers.OfficialDrivers += () =>
        {
            SetupPage.IsChecked = true;
            Search.Text = "D04";
        };
        Closing += (_, e) =>
        {
            if (!Backup.Running && !Setup.Running && !Drivers.Running && !Diagnostics.Running) return;
            if (Diagnostics.Running) Diagnostics.Stop();
            e.Cancel = true;
            if (Backup.Running) Backup.Stop();
            if (Setup.Running) Setup.Stop();
            if (Drivers.Running) Drivers.Stop();
        };
        if (invalid) warningKey = "BadPreferences";
        system = settings;
        library = new PresetLibrary(Path.Combine(directory, "Presets"));
        engine = new(system, Path.Combine(directory, "History"));
        statePath = Path.Combine(directory, "session.json");
        Height = Math.Clamp(SystemParameters.WorkArea.Height, MinHeight, Height);
        string[] completed = [];
        if (File.Exists(statePath))
        {
            try
            {
                var session = JsonSerializer.Deserialize<Session>(File.ReadAllText(statePath), Storage.Json)!;
                profile = Profile.Parse(session.Profile, out _);
                completed = session.Done ?? [];
            }
            catch
            {
                savingAllowed = false;
                warningKey = "SessionError";
            }
        }
        UpdateGuidance();
        foreach (var row in rows)
        {
            row.Refresh(system, profile, true, completed.Contains(row.Info.Id));
            row.Changed += SelectionChanged;
        }
        LoadHistory();
        AllPage.IsChecked = true;
        ready = true;
        Render();
        PreviewKeyDown += Shortcut;
        Activated += (_, _) => Setup.Returned();
        Activated += (_, _) => { foreach (var r in rows.Where(r => r.IsFolder && r.Expanded)) r.Refresh(system, profile); };
    }

    void ApplyLanguage()
    {
        L.IsEnglish = LanguagePicker.SelectedIndex == 1;
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(L.IsEnglish ? "en-US" : "zh-CN");
        foreach (var key in L.InterfaceKeys) Resources[key] = L.Get(key);
    }

    void ApplyTheme()
    {
        bool dark = ThemePicker.SelectedIndex == 1;
        ((App)Application.Current).SetPalette(dark);
#pragma warning disable WPF0001
        ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
    }

    void PreferenceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ready) return;
        if (sender == LanguagePicker)
        {
            ApplyLanguage();
            Diagnostics.InvalidatePreview();
            History.ItemsSource = null;
            Render();
        }
        else ApplyTheme();

        var preferences = new DisplayPreferences(L.IsEnglish ? "en" : "zh-CN",
            ThemePicker.SelectedIndex == 1 ? "dark" : "light");
        try
        {
            preferences.Save(preferencesDirectory);
            if (warningKey == "BadPreferences") warningKey = null;
            Footer();
        }
        catch (Exception ex) { Alert(L.Get("SavePreferences") + "\n" + ex.Message); }
    }

    void Shortcut(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5) RefreshData();
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && !InHistory)
        { Search.Focus(); Search.SelectAll(); e.Handled = true; }
        if (e.Key == Key.Escape && Search.IsFocused) Search.Clear();
    }
    void GoBackup(object sender, RoutedEventArgs e)
    {
        var topic = (BackupTopic)((Button)sender).DataContext;
        (topic.DiagnosticPage ? DiagnosticsPage : topic.DriverPage ? DriversPage : topic.AfterReinstall ? SetupPage : BackupPage).IsChecked = true;
        Search.Text = topic.Code;
    }

    void Navigate(object sender, RoutedEventArgs e)
    {
        if (!ready || e.OriginalSource is not RadioButton nav) return;
        page = nav.Name;
        Search.Clear();
        if (InHistory) LoadHistory();
        Render();
        Scroll.ScrollToHome();
    }
    void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!ready) return;
        Render();
        Scroll.ScrollToHome();
    }

    void LoadHistory()
    {
        try
        {
            history = engine.History().Select(s => new HistoryLine(s.Status is Status.Pending or Status.Restoring ?
                engine.Verify(s) : s)).ToList();
            if (engine.InvalidRecords > 0) { warningKey = "Skipped"; warningDetails = [engine.InvalidRecords]; }
        }
        catch (Exception ex) { warningKey = "ReadHistory"; warningDetails = [ex.Message]; }
    }
    void RefreshClick(object sender, RoutedEventArgs e) => RefreshData();
    void UpdateGuidance()
    {
        var context = readContext();
        foreach (var row in rows.Where(r => r.Info.Guided)) row.SetContext(context);
    }
    void RefreshData()
    {
        Diagnostics.InvalidatePreview();
        UpdateGuidance();
        foreach (var row in rows) row.Refresh(system, profile);
        LoadHistory();
        Render();
    }
    void Render()
    {
        var filter = Search.Text.Trim();
        Watermark.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchBox.Visibility = InHistory ? Visibility.Collapsed : Visibility.Visible;
        Heading.Text = L.Get("Ui." + page);
        Backup.Visibility = InBackup ? Visibility.Visible : Visibility.Collapsed;
        Setup.Visibility = InSetup ? Visibility.Visible : Visibility.Collapsed;
        if (InSetup) Setup.Render(filter);
        Diagnostics.Visibility = InDiagnostics ? Visibility.Visible : Visibility.Collapsed;
        if (InDiagnostics) Diagnostics.Render(filter);
        Drivers.Visibility = InDrivers ? Visibility.Visible : Visibility.Collapsed;
        if (InDrivers) Drivers.Render(filter);
        BottomBar.Visibility = InBackup || InSetup || InDrivers ? Visibility.Collapsed : Visibility.Visible;
        if (InBackup) Backup.Render(filter);
        var hits = page == nameof(AllPage) && filter.Length > 0 ?
            BackupTopic.All.Concat(BackupTopic.Setup).Concat(BackupTopic.Drivers).Concat(BackupTopic.Diagnostics).Where(t => t.Matches(filter)).ToArray() : [];
        BackupResults.ItemsSource = hits;
        Subtitle.Text = InDiagnostics ? L.Get("Ui.DiagnosticsIntro") : InDrivers ? L.Get("Ui.DriversIntro") : InSetup ? L.Get("Ui.SetupIntro") : InBackup ? L.Get("Ui.BackupIntro") : InPresets ? L.Get("Ui.PresetIntro") : InHistory ? L.Get("HistoryHint") :
            InList ? L.ChecklistName(profile.Name) + "  ·  " + L.Get("ListHint") : L.Get("Intro");
        var presets = InPresets
            ? Enum.GetValues<Scene>().Select(library.Load).Where(p => p.Matches(filter)).ToArray()
            : Array.Empty<Preset>();
        Presets.ItemsSource = presets;
        var groups = rows.Where(r => !InDrivers && !InSetup && !InBackup && !InHistory && !InPresets && (InList ? r.Selected : page == nameof(AllPage) || page == r.Info.GroupKey)
            && r.Info.Matches(filter)).GroupBy(r => r.Info.Group).Select(g => new Section(g.Key, g.ToArray(), page == nameof(AllPage) || InList)).ToArray();
        Sections.ItemsSource = groups;
        History.ItemsSource = InHistory ? history : null;
        Empty.Text = InHistory ? L.Get("NoHistory") : filter.Length > 0 ? L.Get("NoMatches") :
            L.Get("NoList");
        Empty.Visibility = (InDiagnostics ? Diagnostics.NoResults && groups.Length == 0 : InDrivers ? Drivers.NoResults : InSetup ? Setup.NoResults : InBackup ? Backup.NoResults : InPresets ? presets.Length == 0 : InHistory ? history.Count == 0 : groups.Length == 0 && hits.Length == 0) ? Visibility.Visible : Visibility.Collapsed;
        Footer();
    }
    Change[] Changes() => rows.Select(r => r.Plan()).OfType<Change>().ToArray();
    void Footer()
    {
        var n = Changes().Length;
        int total = rows.Count(r => r.Selected), done = rows.Count(r => r.IsComplete);
        var canUndo = history.Any(h => h.CanUndo);
        Summary.Text = InHistory ? L.Format("HistoryCount", history.Count) : L.Format("Progress", done, total);
        Footnote.Text = warningKey != null ? L.Format(warningKey, warningDetails) :
            InPresets ? L.Get("Ui.PresetHelp") : (InHistory ? L.Get("UndoHint") :
            total == 0 ? L.Get("AutosaveHint") : L.Format("PendingCount", n, total - done - n));
        ApplyButton.Visibility = InPresets ? Visibility.Collapsed : Visibility.Visible;
        ApplyButton.Content = InHistory ? L.Get("UndoBatch") : L.Get("Ui.Preview") + (n == 0 ? "" : $"  ({n})");
        ApplyButton.IsEnabled = InHistory ? canUndo : n > 0;
    }
    void SelectionChanged()
    {
        if (!ready) return;
        SaveSession();
        Footer();
        if (InList && rows.Count(x => x.Selected) < Sections.Items.Cast<Section>().Sum(s => s.Count))
            Dispatcher.InvokeAsync(Render);
    }
    Profile Capture()
    {
        var p = new Profile { Name = profile.Name };
        foreach (var row in rows.Where(r => r.Selected))
        {
            if (row.Target != null) p.Set(row.Info.Id, row.Target);
            else p.Checklist.Add(row.Info.Id);
            if (row.IsFolder) foreach (var pair in profile.FolderHints) p.FolderHints.Add(pair.Key, pair.Value);
        }
        return p;
    }
    void SaveSession()
    {
        if (!savingAllowed) return;
        try
        {
            var session = new Session(Capture().Export(), rows.Where(r => r.Done).Select(r => r.Info.Id).ToArray());
            Storage.Write(statePath, JsonSerializer.Serialize(session, Storage.Json));
        }
        catch (Exception ex) { warningKey = "AutosaveError"; warningDetails = [ex.Message]; }
    }

    void Expand(object sender, RoutedEventArgs e)
    {
        var row = (Row)((Button)sender).DataContext;
        if (row.IsFolder) row.Refresh(system, profile);
        row.Expanded = !row.Expanded;
    }
    void OpenSettings(object sender, RoutedEventArgs e)
    {
        var row = (Row)((Button)sender).DataContext;
        try { row.Visit(openPage); }
        catch (Exception ex) { Alert((row.Info.Guided ? L.Get("Guide.LaunchError") + "\n" : "") + ex.Message); }
    }
    void RefreshTool(object sender, RoutedEventArgs e) =>
        ((ToolReview)((Button)sender).DataContext).Reload();

    void SkipTool(object sender, RoutedEventArgs e)
    {
        var review = (ToolReview)((Button)sender).DataContext;
        var row = rows.Single(r => r.Review == review);
        row.Expanded = row.Selected = false;
    }

    void Calibrate(object sender, RoutedEventArgs e)
    {
        var review = (HdrReview)((Button)sender).DataContext;
        try
        {
            if (!review.Open()) return;
            var row = rows.Single(r => r.Review == review);
            row.Selected = true;
            row.Done = false;
        }
        catch { Alert(L.Get("Hdr.OpenFailed")); }
    }

    void AddPowerToys(object sender, RoutedEventArgs e)
    {
        var review = (WorkspaceReview)((Button)sender).DataContext;
        review.Reload();
        if (!review.Missing) return;
        if (Setup.Running) { Alert(L.Get("Workspace.Busy")); return; }
        SetupPage.IsChecked = true;
        Search.Text = "A03";
        Setup.StagePowerToys();
    }

    void GameDetails(object sender, RoutedEventArgs e)
    {
        var row = (Row)((Button)sender).DataContext;
        if (new GameWindow(this, new GameLibrary(preferencesDirectory), row.Info, graphicsInfo).ShowDialog() != true) return;
        row.Selected = true;
        row.Done = false;
    }
    void SaveTime(object sender, RoutedEventArgs e) => ((Row)((Button)sender).DataContext).SaveTime();
    void Migrate(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not FolderLine line || !line.CanMigrate) return;
        new MigrationWindow(this, line.Folder.Id, new FolderPlatform(),
            Path.Combine(preferencesDirectory, "Migrations")).ShowDialog();
        rows.Single(r => r.IsFolder).Refresh(system, profile);
    }

    void OpenFolder(object sender, RoutedEventArgs e)
    {
        try { ((FolderLine)((Button)sender).DataContext).Folder.Open(); }
        catch (Exception ex) { Alert(ex.Message); }
    }
    void ReplaceChecklist(Profile replacement)
    {
        profile = replacement;
        foreach (var row in rows) row.Refresh(system, profile, true);
        SaveSession();
        Search.Clear();
        ListPage.IsChecked = true;
        Render();
        Scroll.ScrollToHome();
    }

    void LoadPreset(object sender, RoutedEventArgs e)
    {
        var preset = (Preset)((Button)sender).DataContext;
        if (rows.Any(r => r.Selected) && !Confirm(L.Get("Ui.LoadPreset"), L.Format("PresetReplace", preset.Title)))
            return;
        ReplaceChecklist(preset.Profile);
    }

    void SavePreset(object sender, RoutedEventArgs e)
    {
        var preset = (Preset)((Button)sender).DataContext;
        int count = rows.Count(r => r.Selected);
        if (count == 0) { Alert(L.Get("PickFirst")); return; }
        if (!Confirm(L.Get("Ui.SavePreset"), L.Format("PresetOverwrite", count, preset.Title))) return;
        try
        {
            library.Save(preset.Scene, Capture());
            Search.Clear();
            Render();
        }
        catch (Exception ex) { Alert(ex.Message); }
    }

    void ResetPreset(object sender, RoutedEventArgs e)
    {
        var preset = (Preset)((Button)sender).DataContext;
        if (!Confirm(L.Get("Ui.ResetPreset"), L.Format("PresetReset", preset.Title))) return;
        try
        {
            library.Reset(preset.Scene);
            Search.Clear();
            Render();
        }
        catch (Exception ex) { Alert(ex.Message); }
    }

    void Import(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = L.Get("FileType") + "|*.json", Title = L.Get("Ui.Import") };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > 65536) throw new InvalidDataException(L.Get("SizeLimit"));
            var p = Profile.Parse(File.ReadAllText(dialog.FileName), out var skipped);
            int count = p.Preferences.Keys.Union(p.Checklist).Count();
            if (count == 0) throw new InvalidDataException(L.Get("NoItems"));
            var text = L.Format("ImportConfirm", L.ChecklistName(p.Name), count, skipped.Count);
            if (!Confirm(L.Get("Ui.Import"), text)) return;
            ReplaceChecklist(p);
        }
        catch (Exception ex) { Alert(L.Get("ImportError") + "\n" + ex.Message); }
    }
    void Export(object sender, RoutedEventArgs e)
    {
        var p = Capture();
        if (p.Checklist.Count + p.Preferences.Count == 0) { Alert(L.Get("PickFirst")); return; }
        if (p.Checklist.Contains(Catalog.Folders))
        {
            if (Confirm(L.Get("PathsTitle"), L.Get("PathsConfirm")))
            {
                foreach (var folder in KnownFolder.All)
                    if (folder.Location() is string path) p.FolderHints.TryAdd(folder.Id, path);
            }
            else p.FolderHints.Clear();
        }
        var dialog = new SaveFileDialog { Filter = L.Get("FileType") + "|*.json", FileName = "Win11-Setup.json", Title = L.Get("ExportTitle") };
        if (dialog.ShowDialog(this) != true) return;
        try { Storage.Write(dialog.FileName, p.Export()); }
        catch (Exception ex) { Alert(L.Get("ExportError") + "\n" + ex.Message); }
    }

    void Preview(object sender, RoutedEventArgs e)
    {
        if (InHistory)
        {
            var batch = history.FirstOrDefault(h => h.CanUndo)?.Record.Batch;
            if (batch != null) Restore(history.Where(h => h.CanUndo && h.Record.Batch == batch).Select(h => h.Record).ToArray());
            return;
        }
        var changes = Changes();
        if (changes.Length == 0) return;
        string detail = string.Join("\n", changes.Select(c => c.Summary));
        if (!Confirm(L.Format("ApplyTitle", changes.Length), detail + "\n\n" + L.Get("ApplyHint"))) return;
        var id = Guid.NewGuid();
        Report(changes.Select(c => (c.Title, (Func<Snapshot>)(() => engine.Apply(c, id)))), Status.Applied);
    }
    void Undo(object sender, RoutedEventArgs e) => Restore([((HistoryLine)((Button)sender).DataContext).Record]);
    void Restore(Snapshot[] records)
    {
        string detail = string.Join("\n", records.Select(r => $"{r.Change.Title}　{r.Change.After.Label} → {r.Change.Before.Label}"));
        if (!Confirm(L.Get("UndoTitle"), detail + "\n\n" + L.Get("UndoConfirm"))) return;
        Report(records.Select(r => (r.Change.Title, (Func<Snapshot>)(() => engine.Undo(r)))), Status.Restored);
    }
    void Report(IEnumerable<(string Name, Func<Snapshot> Run)> actions, Status success)
    {
        List<string> results = [];
        foreach (var (name, run) in actions)
        {
            try
            {
                var record = run();
                results.Add($"{name}　{(record.Status == success ? "✓ " : "")}{record.Message}");
            }
            catch (Exception ex) { results.Add($"{name}　{ex.Message}"); }
        }
        RefreshData();
        MessageBox.Show(this, string.Join("\n", results), L.Get("Results"), MessageBoxButton.OK, MessageBoxImage.Information);
    }
    bool Confirm(string title, string text) => MessageBox.Show(this, text, title, MessageBoxButton.YesNo,
        MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    void Alert(string text) => MessageBox.Show(this, text, "Win11 Setup Kit", MessageBoxButton.OK, MessageBoxImage.Warning);
}
