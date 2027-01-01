using Microsoft.Win32;
using SetupKit.Core;
using SetupKit.Windows;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SetupKit.App;

public partial class MigrationWindow : Window
{
    readonly FolderMigration migration;
    readonly IFolderPlatform platform;
    readonly string id;
    MigrationRecord? history;
    MigrationPlan? preview;
    CancellationTokenSource? operation;
    bool ready;

    public MigrationWindow(Window owner, string id, IFolderPlatform platform, string logDirectory)
    {
        this.platform = platform;
        this.id = id;
        migration = new(platform, logDirectory);
        InitializeComponent();
        Owner = owner;
        Language = owner.Language;
#pragma warning disable WPF0001
        ThemeMode = owner.ThemeMode;
#pragma warning restore WPF0001
        foreach (string key in L.InterfaceKeys) Resources[key] = L.Get(key);
        Height = Math.Clamp(SystemParameters.WorkArea.Height, MinHeight, Height);
        Title = Heading.Text = $"{L.Get(id)}  ·  {L.Get("Ui.Wizard")}";
        ready = true;
        ResetPreview();
        Reload();
        Closing += (_, e) =>
        {
            if (operation == null) return;
            e.Cancel = true;
            Stop();
        };
    }

    void Reload()
    {
        History.Visibility = Visibility.Collapsed;
        try
        {
            string path = platform.Current(id);
            Current.Text = L.Format("Move.From", path);
            history = migration.Last(id);
            if (history == null) return;
            Previous.Text = L.Get("Move." + history.Stage) + "   " + L.Format("Move.History", history.Source, history.Target);
            string log = migration.Report(history.Run);
            if (history.Copy && File.Exists(log))
            {
                int count = File.ReadLines(log).Count(s => s.StartsWith("copied\t", StringComparison.Ordinal));
                Previous.Text += "\n" + L.Format("Move.Count", count, history.Total - count, history.Existing);
            }
            bool atTarget = StringComparer.OrdinalIgnoreCase.Equals(path, history.Target);
            Back.Visibility = ReturnFiles.Visibility = atTarget ? Visibility.Visible : Visibility.Collapsed;
            Resume.Visibility = history.Stage != MigrationStage.Complete &&
                StringComparer.OrdinalIgnoreCase.Equals(path, history.Source) ? Visibility.Visible : Visibility.Collapsed;
            History.Visibility = Visibility.Visible;
        }
        catch (Exception ex) { Status.Text += "\n" + ex.Message; }
    }

    static string ReadLog(string file)
    {
        var state = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in File.ReadLines(file).Skip(1))
        {
            int tab = line.IndexOf('\t');
            if (tab <= 0) continue;
            string key = line[..tab] switch
            {
                "pending" => "Pending",
                "identical" => "Same",
                "retained" => "Retained",
                "copied" => "Copied",
                _ => "Preparing"
            };
            state[line[(tab + 1)..]] = L.Get("Move." + key);
        }
        return string.Join(Environment.NewLine, state.Select(pair => $"{pair.Value}\t{pair.Key}"));
    }

    void ViewLog(object sender, RoutedEventArgs e)
    {
        if (history == null) return;
        try
        {
            new Window
            {
                Owner = this, Title = L.Get("Move.Log"), Width = 580, Height = 460,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new TextBox { Text = ReadLog(migration.Report(history.Run)), IsReadOnly = true,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto }
            }.ShowDialog();
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    void Recover(object sender, RoutedEventArgs e)
    {
        if (history == null) return;
        ResetPreview();
        bool reverse = sender != Resume;
        try
        {
            migration.CheckHistory(history, reverse);
            if (reverse ? sender == ReturnFiles : history.Copy) Copy.IsChecked = true;
            else Link.IsChecked = true;
            Destination.Text = reverse ? history.Source : history.Target;
            PreviewClick(sender, e);
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    void Browse(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = L.Get("Ui.Destination") };
        if (picker.ShowDialog(this) == true)
        {
            Destination.Text = picker.FolderName;
            Destination.CaretIndex = Destination.Text.Length;
            Destination.ScrollToEnd();
        }
    }

    void Changed(object sender, RoutedEventArgs e)
    {
        if (ready) ResetPreview();
    }

    void ResetPreview()
    {
        preview = null;
        Consent.IsChecked = false;
        Status.Text = "";
        Help.Text = L.Get(Copy.IsChecked == true ? "Move.CopyHelp" : "Move.LinkHelp");
        ApplyButton.Visibility = Consent.Visibility = Details.Visibility = Visibility.Collapsed;
        Files.ItemsSource = null;
        PreviewButton.IsEnabled = !string.IsNullOrWhiteSpace(Destination.Text);
    }

    void Accept(object sender, RoutedEventArgs e) => ApplyButton.IsEnabled = Consent.IsChecked == true;

    static string Size(long bytes)
    {
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB"];
        int i = 0;
        double size = bytes;
        while (size >= 1024 && i < units.Length - 1) { i++; size /= 1024; }
        return $"{size:0.##} {units[i]}";
    }

    static string Describe(FolderTree tree) => L.Format("Move.Drive", tree.Path,
        tree.Volume.Label.Length == 0 ? L.Get("Move.NoLabel") : tree.Volume.Label,
        tree.Volume.Serial, tree.Files, Size(tree.Bytes), Size(tree.Volume.Free));

    static (string[] Lines, int Identical) Entries(MigrationPlan plan)
    {
        var pending = plan.Pending.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var conflicts = plan.Conflicts.ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> lines = [];
        void Add(string key, string name) => lines.Add($"{L.Get("Move." + key)}     {name}");
        foreach (var name in conflicts) Add("Clash", name);
        foreach (var (name, item) in plan.Source.Items)
        {
            if (conflicts.Contains(name)) continue;
            string key = !plan.Copy || item.Directory ? "Left" : pending.Contains(name) ? "Pending" : "Same";
            Add(key, name);
        }
        foreach (string name in plan.Target.Items.Keys)
            if (!plan.Copy || !plan.Source.Items.ContainsKey(name)) Add("Right", name);
        return (lines.ToArray(), plan.Source.Items.Values.Count(i => !i.Directory &&
            plan.Target.Items.ContainsKey(i.Name) && !conflicts.Contains(i.Name)));
    }

    async void PreviewClick(object sender, RoutedEventArgs e)
    {
        if (operation != null) return;
        ResetPreview();
        string path = Destination.Text;
        bool copy = Copy.IsChecked == true;
        await Busy("Move.Scanning", async token =>
        {
            var plan = await Task.Run(() => migration.Preview(id, path, copy, token));
            Current.Text = L.Format("Move.From", plan.Source.Path);
            var entries = await Task.Run(() => Entries(plan), token);
            token.ThrowIfCancellationRequested();
            From.Text = L.Get("Move.Left") + "   " + Describe(plan.Source);
            To.Text = L.Get("Move.Right") + "   " + Describe(plan.Target);
            Summary.Text = copy ? L.Format("Move.Stats", plan.Pending.Length, Size(plan.Required),
                entries.Identical, plan.Conflicts.Length)
                : L.Format("Move.Keep", plan.Source.Files);
            Files.ItemsSource = entries.Lines;
            Details.Visibility = Visibility.Visible;
            Status.Text = plan.Conflicts.Length != 0 ? L.Get("Move.Conflict") :
                plan.Required > plan.Target.Volume.Free ? L.Get("Move.Space") : "";
            if (!plan.Ready) return;
            preview = plan;
            Consent.Visibility = ApplyButton.Visibility = Visibility.Visible;
        });
    }

    async void ApplyClick(object sender, RoutedEventArgs e)
    {
        if (preview is not { Ready: true } plan || operation != null || Consent.IsChecked != true) return;
        string question = L.Format("Move.Question", L.Get(id)) + "\n\n" + From.Text + "\n→ " + To.Text +
            "\n\n" + Summary.Text + "\n" + Help.Text;
        if (MessageBox.Show(this, question, Title, MessageBoxButton.YesNo, MessageBoxImage.Warning,
            MessageBoxResult.No) != MessageBoxResult.Yes) return;
        ResetPreview();
        await Busy("Move.Working", async token =>
        {
            var progress = new Progress<MigrationProgress>(p =>
            {
                if (token.IsCancellationRequested || operation?.Token != token) return;
                Progress.IsIndeterminate = p.Done == p.Total;
                Progress.Maximum = p.Total;
                Progress.Value = p.Done;
                Status.Text = p.Done == p.Total ? L.Get("Move.Working") : $"{p.Done} / {p.Total}   {p.Name}";
            });
            await Task.Run(() => migration.Apply(plan, progress, token));
            Destination.Clear();
            Status.Text = L.Get("Move.Success");
        });
        Reload();
    }

    async Task Busy(string key, Func<CancellationToken, Task> work)
    {
        using var source = operation = new CancellationTokenSource();
        Inputs.IsEnabled = History.IsEnabled = PreviewButton.IsEnabled = ApplyButton.IsEnabled = false;
        Cancel.Content = L.Get("Ui.Stop");
        Status.Text = L.Get(key);
        Progress.IsIndeterminate = true;
        Progress.Visibility = Visibility.Visible;
        try { await work(source.Token); }
        catch (OperationCanceledException) { Status.Text = L.Get("Move.Cancelled"); }
        catch (Exception ex) { Status.Text = L.Get("Move.Error") + "  " + ex.Message; }
        finally
        {
            operation = null;
            Progress.Visibility = Visibility.Collapsed;
            Inputs.IsEnabled = History.IsEnabled = true;
            PreviewButton.IsEnabled = !string.IsNullOrWhiteSpace(Destination.Text);
            Cancel.Content = L.Get("Ui.CloseMove");
        }
    }

    void Stop()
    {
        operation?.Cancel();
        Status.Text = L.Get("Move.Stop");
    }

    void CloseOrStop(object sender, RoutedEventArgs e)
    {
        if (operation == null) Close();
        else Stop();
    }
}
