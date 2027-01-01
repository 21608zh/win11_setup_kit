using Microsoft.Win32;
using SetupKit.Core;
using SetupKit.Windows;
using System.Windows;
using System.Windows.Controls;

namespace SetupKit.App;

public partial class DiagnosticsPanel : UserControl
{
    readonly Dictionary<Diagnostic, DiagnosticResult> results = [];
    readonly Dictionary<Diagnostic, TextBox> outputs;
    IDiagnosticPlatform platform = null!;
    Func<SetupKit.Core.Compatibility> compatibility = null!;
    CancellationTokenSource? work;
    string query = "";
    string? snapshot;
    PackageCheck? package;
    public ReleaseInfo EnvironmentInfo { get; set; } = ReleasePlatform.Read();
    SpaceRow[] space = [];
    public bool Running => work != null;
    public bool NoResults { get; private set; }

    public sealed class SpaceRow(SpaceEstimate item)
    {
        public bool Selected { get; set; }
        public string Title => L.Get("Diag." + item.Kind);
        public bool Available => item.Measured;
        public string Size => item.Size;
        public long Bytes => item.Bytes;
    }

    public record Bar(Capacity Point, long Max)
    {
        public GridLength Filled => new(Point.Full!.Value, GridUnitType.Star);
        public GridLength Space => new(Max - Point.Full!.Value, GridUnitType.Star);
        public string Full => Point.Full!.Value.ToString("N0");
        public string Design => Point.Design?.ToString("N0") ?? "—";
    }

    public DiagnosticsPanel()
    {
        InitializeComponent();
        outputs = new()
        {
            [Diagnostic.Battery] = BatteryResult, [Diagnostic.Requests] = RequestsResult,
            [Diagnostic.LastWake] = LastWakeResult, [Diagnostic.Timers] = TimersResult,
            [Diagnostic.Wifi] = WifiResult, [Diagnostic.Storage] = StorageResult
        };
    }

    public void Configure(IDiagnosticPlatform system, Func<SetupKit.Core.Compatibility> summary)
    {
        platform = system;
        compatibility = summary;
    }

    public void InvalidatePreview()
    {
        snapshot = null;
        Report.Clear();
        Report.Visibility = ExportButton.Visibility = Visibility.Collapsed;
    }

    static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    public void Render(string filter)
    {
        query = filter;
        var hits = BackupTopic.Diagnostics.Where(t => t.Matches(query)).Select(t => t.Code).ToHashSet();
        foreach (var card in new[] { T01, T02, T05, T06, Tools, Release, CheckZip, Compatibility })
            card.Visibility = Show(hits.Contains(card.Name));
        NoResults = hits.Count == 0;
        BuildSummary.Text = EnvironmentInfo.Summary;
        ScopeStatus.Text = EnvironmentInfo.Status;
        ZipResult.Text = package?.Summary ?? "";
        ZipResult.Visibility = Show(package != null);
        foreach (var (kind, box) in outputs)
        {
            box.Visibility = Show(results.ContainsKey(kind));
            if (!results.TryGetValue(kind, out var value)) continue;
            var extra = (kind, value.State) switch
            {
                (Diagnostic.Battery, Finding.Unsupported) => L.Get("Diag.NoBattery"),
                (Diagnostic.Wifi, Finding.Unsupported) => L.Get("Diag.NoWifi"),
                (Diagnostic.Wifi, Finding.Ready) => L.Get("Diag.Sessions"),
                (Diagnostic.Requests or Diagnostic.LastWake or Diagnostic.Timers, Finding.Denied)
                    => L.Format("Diag.Admin", WindowsCommand(kind)),
                (Diagnostic.Storage, _) => L.Get("Diag.Logical"),
                _ => ""
            };
            box.Text = L.Get("Diag." + kind) + "   ·   " + value.Display + (extra == "" ? "" : "\n" + extra);
        }
        ElevateRequests.Visibility = Show(results.GetValueOrDefault(Diagnostic.Requests)?.State == Finding.Denied);
        ElevateTimers.Visibility = Show(results.GetValueOrDefault(Diagnostic.Timers)?.State == Finding.Denied);
        var history = results.GetValueOrDefault(Diagnostic.Battery)?.Battery?.History ?? [];
        Chart.Visibility = Show(history.Length > 0);
        var max = history.Select(p => Math.Max(p.Full!.Value, p.Design ?? 0)).DefaultIfEmpty().Max();
        Bars.ItemsSource = history.Select(p => new Bar(p, max)).ToArray();
        ViewReport.Visibility = Show(results.GetValueOrDefault(Diagnostic.Wifi)?.ReportAvailable == true);
        SpaceRows.ItemsSource = null;
        SpaceRows.ItemsSource = space;
        UpdateTotal();
    }

    static string WindowsCommand(Diagnostic kind) =>
        "powercfg " + DiagnosticPlatform.PowerCommand(kind).ArgumentList[0];

    void Selection(object sender, RoutedEventArgs e) => UpdateTotal();
    void UpdateTotal()
    {
        SelectedTotal.Visibility = Show(space.Length > 0);
        SelectedTotal.Text = L.Format("Diag.Selected", space.Where(s => s.Selected).Sum(s => s.Bytes) / 1048576d);
    }

    async void Inspect(object sender, RoutedEventArgs e)
    {
        if (Running) return;
        var kind = Enum.Parse<Diagnostic>((string)((Button)sender).Tag);
        InvalidatePreview();
        using var source = work = new();
        Body.IsEnabled = false;
        Activity.Visibility = Visibility.Visible;
        Activity.BringIntoView();
        try
        {
            var result = await Task.Run(() => platform.Run(kind, source.Token));
            results[kind] = source.IsCancellationRequested ? new(Finding.Cancelled) : result;
        }
        catch (OperationCanceledException) { results[kind] = new(Finding.Cancelled); }
        catch (UnauthorizedAccessException) { results[kind] = new(Finding.Denied); }
        catch { results[kind] = new(Finding.Failed); }
        finally
        {
            work = null;
            Body.IsEnabled = true;
            Activity.Visibility = Visibility.Collapsed;
        }
        if (kind == Diagnostic.Storage) space = (results[kind].Space ?? []).Select(item => new SpaceRow(item)).ToArray();
        Render(query);
        if (outputs[kind].IsVisible) outputs[kind].BringIntoView();
    }

    async void PickZip(object sender, RoutedEventArgs e)
    {
        if (Running) return;
        var dialog = new OpenFileDialog { Title = L.Get("Ui.ChooseZip"), Filter = "ZIP|*.zip" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            await VerifyPackageAsync(dialog.FileName);
    }

    public async Task VerifyPackageAsync(string path)
    {
        if (Running) return;
        package = null;
        ZipResult.Clear();
        ZipResult.Visibility = Visibility.Collapsed;
        using var source = work = new();
        Body.IsEnabled = false;
        Activity.Visibility = Visibility.Visible;
        Activity.BringIntoView();
        try
        {
            var result = await Task.Run(() => PackageCheck.VerifyAsync(path, source.Token));
            package = source.IsCancellationRequested ? new(PackageState.Cancelled) : result;
        }
        catch { package = new(PackageState.Unreadable); }
        finally
        {
            work = null;
            Body.IsEnabled = true;
            Activity.Visibility = Visibility.Collapsed;
        }
        Render(query);
        if (ZipResult.IsVisible) ZipResult.BringIntoView();
    }

    public void Stop() => work?.Cancel();
    void Cancel(object sender, RoutedEventArgs e) => Stop();

    void Admin(object sender, RoutedEventArgs e)
    {
        var kind = Enum.Parse<Diagnostic>((string)((Button)sender).Tag);
        if (results.GetValueOrDefault(kind)?.State != Finding.Denied) return;
        try { platform.Launch(kind == Diagnostic.Requests ? Utility.AdminRequests : Utility.AdminTimers); }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { Alert("Diag.Cancelled"); }
        catch { Alert("Diag.OpenFailed"); }
    }

    void Tool(object sender, RoutedEventArgs e)
    {
        try { platform.Launch(Enum.Parse<Utility>((string)((Button)sender).Tag)); }
        catch { Alert("Diag.OpenFailed"); }
    }

    void OpenReport(object sender, RoutedEventArgs e)
    {
        try { platform.OpenReport(Diagnostic.Wifi); }
        catch { Alert("Diag.ReportMissing"); }
    }

    void Preview(object sender, RoutedEventArgs e)
    {
        InvalidatePreview();
        try
        {
            snapshot = compatibility().Preview(results.Select(p => KeyValuePair.Create(p.Key, p.Value.State)));
            Report.Text = snapshot;
            Report.Visibility = ExportButton.Visibility = Visibility.Visible;
            Report.BringIntoView();
        }
        catch { Alert("Diag.Failed"); }
    }

    void Export(object sender, RoutedEventArgs e)
    {
        if (snapshot == null || !Report.IsVisible) return;
        var dialog = new SaveFileDialog { FileName = "SetupKit-compatibility.txt", Filter = "TXT|*.txt" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try { SetupKit.Core.Storage.Write(dialog.FileName, snapshot); }
        catch { Alert("Diag.ExportFailed"); }
    }

    void Alert(string key) => MessageBox.Show(Window.GetWindow(this), L.Get(key), "Win11 Setup Kit",
        MessageBoxButton.OK, MessageBoxImage.Information);
}
