using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SetupKit.Core;
using SetupKit.Windows;

namespace SetupKit.App;

public partial class DriverPanel : UserControl
{
    DriverRecovery service = null!;
    DriverReport? report;
    DriverCandidate[]? candidates;
    CancellationTokenSource? work;
    string query = "", status = "", action = "";
    bool submitting, rendering;
    public bool Running => work != null;
    public bool NoResults { get; private set; }
    public event Action? OfficialDrivers;

    static string T(string key) => L.Get("Driver." + key);
    static string F(string key, params object[] args) => L.Format("Driver." + key, args);
    static string Value(string text) => string.IsNullOrWhiteSpace(text) ? T("Unknown") : text;
    static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    public DriverPanel() => InitializeComponent();

    internal void Initialize(string directory, IDriverPlatform? platform)
    {
        service = new(platform ?? new WindowsDrivers(), directory);
        try { report = service.Last(); }
        catch { status = "Corrupt"; }
    }

    public record ChangeLine(string Title, string Detail);
    public record Choice(DriverCandidate Candidate)
    {
        public string Description
        {
            get
            {
                var info = Candidate.Check;
                if (info.Issue != DriverIssue.None) return T(info.Issue.ToString());
                return $"{T("None")}   ·   {Value(info.Provider)}   {Value(info.Version)}   ·   {T("Signatory")}   {info.Signer}";
            }
        }
    }

    static string Describe(DriverState? item)
    {
        if (item == null) return T("Missing");
        var device = item.Info;
        return $"{T("Provider")}  {Value(item.Provider)}   ·   {T("Version")}  {Value(device.Version)}   ·   " +
            $"{L.Get("Backup." + device.Status)}   ·   {L.Get("Backup.Code")} {device.Code?.ToString() ?? "?"}   {device.Inf}";
    }

    void ShowReport()
    {
        CompareButton.IsEnabled = report != null;
        Report.Visibility = Show(report != null);
        ChangesOnly.Visibility = Show(report?.After != null);
        if (report == null) { History.Visibility = Visibility.Collapsed; return; }
        string time = report.Started.LocalDateTime.ToString("g");
        var rows = DriverChange.Compare(report);
        bool compared = report.After != null;
        Report.Text = compared ? F("Compared", rows.Count(c => c.Changed), time, report.Completed?.LocalDateTime.ToString("g") ?? "") :
            F("Captured", rows.Length, time);
        var visible = compared && ChangesOnly.IsChecked == true ? rows.Where(r => r.Changed) : rows;
        History.ItemsSource = visible.Select(row =>
        {
            var d = (row.After ?? row.Before)!.Info;
            string detail = T("Before") + "   " + Describe(row.Before);
            if (compared) detail += "\n" + T("After") + "   " + Describe(row.After);
            return new ChangeLine($"{d.Category}    {d.Name}", detail);
        }).ToArray();
        History.Visibility = Show(History.Items.Count > 0);
    }

    void ShowCandidates()
    {
        bool validation = WindowsDrivers.ValidationMode;
        Mode.Text = T(validation ? "TestMode" : "Validation");
        var old = (Choices.SelectedItem as Choice)?.Candidate;
        rendering = true;
        var items = candidates?.Select(c => new Choice(c)).ToArray() ?? [];
        Choices.ItemsSource = items;
        Choices.SelectedItem = items.FirstOrDefault(c => c.Candidate == old);
        rendering = false;
        Choices.Visibility = Show(items.Length > 0);
        SubmitControls.Visibility = Show(validation && items.Length > 0);
        PackageSummary.Visibility = Show(candidates != null);
        PackageSummary.Text = items.Length == 0 ? T("NotFound") :
            F("Checked", items.Count(i => i.Candidate.Check.Issue == DriverIssue.None), items.Length,
                items[0].Candidate.Architecture, RuntimeInformation.OSArchitecture);
        UpdateApproval();
    }

    public void Render(string filter)
    {
        query = filter;
        var cards = BackupTopic.Drivers.Where(t => t.Matches(filter)).Select(t => t.Code).ToHashSet();
        foreach (var card in new[] { B03, D05, D06 }) card.Visibility = Show(cards.Contains(card.Name));
        NoResults = cards.Count == 0;
        string message = status.Length == 0 ? "" : T(status);
        if (report?.Attempt is { } attempt)
        {
            var device = report.Before.FirstOrDefault(d => d.Key == attempt.DeviceKey);
            if (message.Length != 0) message += "\n";
            message += $"{device?.Info.Name}   {T(attempt.Outcome.ToString())}";
            if (attempt.Exit is int code) message += $"  ({code})";
        }
        Notice.Text = message;
        Notice.Visibility = Show(message.Length > 0);
        if (action.Length != 0) Progress.Text = T(action);
        ShowReport();
        ShowCandidates();
    }

    void OpenSystem(object sender, RoutedEventArgs e)
    {
        try
        {
            string file = sender == DeviceManager ? "mmc.exe" : "SystemPropertiesProtection.exe";
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, file)) { UseShellExecute = true };
            if (sender == DeviceManager) start.ArgumentList.Add(Path.Combine(Environment.SystemDirectory, "devmgmt.msc"));
            Process.Start(start);
        }
        catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, L.Get("Ui.DriversPage")); }
    }

    void OpenOem(object sender, RoutedEventArgs e) => OfficialDrivers?.Invoke();
    void Filter(object sender, RoutedEventArgs e) => ShowReport();
    void Selected(object sender, SelectionChangedEventArgs e)
    {
        if (rendering) return;
        Trust.IsChecked = false;
        UpdateApproval();
    }

    void UpdateApproval()
    {
        Trust.IsEnabled = WindowsDrivers.ValidationMode &&
            Choices.SelectedItem is Choice { Candidate.Check.Issue: DriverIssue.None };
        SubmitButton.IsEnabled = Trust.IsEnabled && Trust.IsChecked == true;
    }

    void Trusted(object sender, RoutedEventArgs e) => UpdateApproval();
    bool Confirm(string question) => MessageBox.Show(Window.GetWindow(this), question, L.Get("Ui.DriversPage"),
        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    async void Capture(object sender, RoutedEventArgs e)
    {
        if (report != null && !Confirm(T("Replace"))) return;
        await Run("Working", token => report = service.Capture(token));
    }

    async void Compare(object sender, RoutedEventArgs e)
    {
        if (report is { } previous)
            await Run("Working", token => report = service.Compare(previous, token));
    }

    async void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Setup Kit|SetupKit-backup.json|JSON|*.json" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await LoadBackup(dialog.FileName);
    }

    public Task LoadBackup(string file)
    {
        Trust.IsChecked = false;
        Choices.SelectedItem = null;
        candidates = null;
        return Run("Inspecting", token => candidates = service.Preview(file, token));
    }

    async void Install(object sender, RoutedEventArgs e)
    {
        if (Running || !WindowsDrivers.ValidationMode || Trust.IsChecked != true ||
            Choices.SelectedItem is not Choice { Candidate.Check.Issue: DriverIssue.None } choice) return;
        var row = choice.Candidate;
        string details = $"{row.Name}\n{row.Hardware}\n{choice.Description}\n{row.FileName}\nSHA-256   {row.Package.Hash}";
        if (!Confirm(T("Review") + "\n\n" + details)) return;
        Trust.IsChecked = false;
        candidates = null;
        await Run("Installing", token => report = service.Install(row, true, true, token));
    }

    async Task Run(string key, Action<CancellationToken> job)
    {
        if (Running) return;
        using var cancel = work = new CancellationTokenSource();
        submitting = key == "Installing";
        StopButton.Visibility = Show(!submitting);
        Activity.Visibility = Visibility.Visible;
        Body.IsEnabled = false;
        action = key;
        Progress.Text = T(key);
        status = "";
        Notice.Visibility = Visibility.Collapsed;
        Activity.BringIntoView();
        try { await Task.Run(() => job(cancel.Token), cancel.Token); }
        catch (OperationCanceledException) { status = "Canceled"; }
        catch (Exception ex)
        {
            status = ex.Message == T("Changed") ? "Changed" : "Error";
            if (submitting)
            {
                try { report = service.Last(); }
                catch { status = "Corrupt"; }
            }
        }
        finally
        {
            action = "";
            submitting = false;
            work = null;
            Body.IsEnabled = true;
            Activity.Visibility = Visibility.Collapsed;
            Render(query);
            if (Notice.IsVisible) Notice.BringIntoView();
            else if (key == "Inspecting" && PackageSummary.IsVisible) PackageSummary.BringIntoView();
        }
    }

    public void Stop()
    {
        if (!submitting) work?.Cancel();
    }
    void Cancel(object sender, RoutedEventArgs e) => Stop();
}
