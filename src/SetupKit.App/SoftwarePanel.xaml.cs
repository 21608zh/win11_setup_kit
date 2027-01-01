using Microsoft.Win32;
using SetupKit.Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SetupKit.App;

public partial class SoftwarePanel : UserControl
{
    public sealed class Candidate(InstalledApp app, bool picked)
    {
        public InstalledApp App { get; } = app;
        public bool Picked { get; set; } = picked;
        public string Details => $"{App.Source}  ·  {App.Id}  ·  {(App.Version == "" ? L.Get("Lists.Latest") : App.Version)}";
    }

    readonly Dictionary<SoftwareGroup, SoftwareList> lists = [];
    readonly HashSet<SoftwareGroup> invalid = [];
    readonly List<Candidate> draft = [];
    readonly CheckBox[] toggles;
    PackageDifference[] differences = [];
    string directory = "";
    string status = "";
    int skipped;
    public event Action<SoftwareList>? Preview;
    SoftwareGroup Slot => (SoftwareGroup)Destination.SelectedIndex;
    string FileFor(SoftwareGroup slot) => Path.Combine(directory, slot + ".json");
    static string Label(SoftwareGroup group) => L.Get("Ui.List" + group);

    public SoftwarePanel()
    {
        InitializeComponent();
        toggles = [Gaming, Office, Development];
        Destination.SelectionChanged += (_, _) => { status = draft.Count > 0 ? "Draft" : ""; Render(); };
    }

    public void Initialize(string root)
    {
        directory = Path.Combine(root, "SoftwareLists");
        foreach (var slot in Enum.GetValues<SoftwareGroup>())
        {
            var path = FileFor(slot);
            if (!File.Exists(path)) continue;
            try { lists[slot] = SoftwareList.Read(path); }
            catch { invalid.Add(slot); }
        }
        Render();
    }

    public void Render()
    {
        EditButton.IsEnabled = ExportButton.IsEnabled = lists.ContainsKey(Slot);
        SaveList.Content = L.Format("Ui.ListSave", Label(Slot));
        Draft.Visibility = draft.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Candidates.ItemsSource == null) Candidates.ItemsSource = draft;
        else Candidates.Items.Refresh();
        foreach (var slot in Enum.GetValues<SoftwareGroup>())
        {
            var toggle = toggles[(int)slot];
            toggle.IsEnabled = lists.TryGetValue(slot, out var list);
            toggle.Content = $"{Label(slot)}  ({list?.Packages.Length ?? 0})";
        }
        var message = status == "" && invalid.Contains(Slot) ? "Invalid" : status;
        Notice.Text = message == "" ? "" : L.Format("Lists." + message, skipped);
        Notice.Visibility = message == "" ? Visibility.Collapsed : Visibility.Visible;
        Comparison.ItemsSource = null;
        Comparison.ItemsSource = differences;
        Comparison.Visibility = differences.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateCounts();
    }

    void UpdateCounts()
    {
        int unique = differences.Length;
        int common = differences.Count(d => d.Versions.SelectMany(v => v.Groups).Distinct().Count() > 1);
        int unresolved = differences.Count(d => d.Selected == null);
        Counts.Text = unique == 0 ? L.Get("Lists.Empty") : L.Format("Lists.Counts", unique, common, unique - common, unresolved);
        Prepare.IsEnabled = unique > 0 && unresolved == 0;
    }

    void Compare()
    {
        differences = PackageDifference.Compare(lists.Where(kv => toggles[(int)kv.Key].IsChecked == true));
        Render();
    }

    void Choose(object sender, RoutedEventArgs e) => Compare();

    void Resolve(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { DataContext: PackageDifference item, SelectedItem: PackageVersion version }
            && item.Versions.Contains(version))
        {
            item.Selected = version;
            UpdateCounts();
        }
    }

    void Append(IEnumerable<InstalledApp> items, bool pick)
    {
        var known = draft.ToDictionary(r => (r.App.Source.ToUpperInvariant(), r.App.Id.ToUpperInvariant(), r.App.Version));
        skipped = 0;
        foreach (var app in items)
        {
            if (!SoftwareList.Supported(app)) { skipped++; continue; }
            var key = (app.Source.ToUpperInvariant(), app.Id.ToUpperInvariant(), app.Version);
            if (known.TryGetValue(key, out var row)) { if (pick) row.Picked = true; continue; }
            var added = new Candidate(app, pick);
            draft.Add(added);
            known.Add(key, added);
        }
        status = skipped > 0 ? "Skipped" : "Draft";
        Render();
    }

    internal void StagePowerToys()
    {
        Append([OptionalTools.PowerToys], true);
        var candidate = draft.First(r => r.App.Id.Equals(OptionalTools.PowerToys.Id, StringComparison.OrdinalIgnoreCase)
            && r.App.Source.Equals("winget", StringComparison.OrdinalIgnoreCase) && r.App.Version.Length == 0);
        Candidates.ScrollIntoView(candidate);
        status = "PowerToys";
        Notice.Text = L.Get("Lists.PowerToys");
    }

    void Add(object sender, RoutedEventArgs e)
    {
        var id = PackageId.Text.Trim();
        var item = new InstalledApp(id, VersionField.Text.Trim(), id, PackageSource.Text.Trim());
        if (!SoftwareList.Supported(item)) { status = "BadPackage"; Render(); return; }
        Append([item], true);
        PackageId.Clear();
        VersionField.Clear();
    }

    void Edit(object sender, RoutedEventArgs e)
    {
        if (!lists.TryGetValue(Slot, out var list)) return;
        draft.Clear();
        Append(list.Packages, true);
    }

    void MarkDraft(object sender, RoutedEventArgs e)
    {
        status = "Draft";
        Notice.Text = L.Get("Lists.Draft");
        Notice.Visibility = Visibility.Visible;
    }

    void Clear(object sender, RoutedEventArgs e)
    {
        foreach (var row in draft) row.Picked = false;
        status = "Draft";
        Render();
    }

    void ResetDraft(object sender, RoutedEventArgs e)
    {
        draft.Clear();
        status = "";
        Render();
    }

    void Save(object sender, RoutedEventArgs e)
    {
        if (!draft.Any(r => r.Picked)) { status = "Select"; Render(); return; }
        var slot = Slot;
        if (File.Exists(FileFor(slot)) && MessageBox.Show(Window.GetWindow(this),
            L.Format("Lists.Replace", Label(slot)), L.Get("Ui.A03"), MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            var list = SoftwareList.Create(draft.Where(r => r.Picked).Select(r => r.App));
            list.Save(FileFor(slot));
            lists[slot] = list;
            invalid.Remove(slot);
            toggles[(int)slot].IsChecked = true;
            status = "Saved";
            Compare();
        }
        catch { status = "SaveFailed"; Render(); }
    }

    void PickBackup(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Setup Kit|SetupKit-backup.json|JSON|*.json" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) LoadItems(dialog.FileName, true);
    }

    void Import(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Setup Kit|*.json" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) LoadItems(dialog.FileName, false);
    }

    public void LoadItems(string file, bool backup)
    {
        try
        {
            if (backup) Append(BackupFiles.Read(file).Software, false);
            else Append(SoftwareList.Read(file).Packages, true);
        }
        catch { status = "Invalid"; Render(); }
    }

    void Export(object sender, RoutedEventArgs e)
    {
        if (!lists.TryGetValue(Slot, out var list)) return;
        var dialog = new SaveFileDialog { Filter = "Setup Kit|*.json", FileName = $"SetupKit-{Slot}.json" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try { list.Save(dialog.FileName); status = "Exported"; }
        catch { status = "SaveFailed"; }
        Render();
    }

    void Transfer(object sender, RoutedEventArgs e)
    {
        if (!Prepare.IsEnabled) return;
        try { Preview?.Invoke(PackageDifference.Merge(differences)); }
        catch { status = "MergeFailed"; Render(); }
    }
}
