using Microsoft.Win32;
using SetupKit.Core;
using SetupKit.Windows;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SetupKit.App;

public partial class SetupPanel : UserControl
{
    AppRestore restore = new(new WinGet());
    Func<CancellationToken, ComputerInfo> identify = SetupPlatform.Computer;

    public event Action? ShowPreview;
    internal void Configure(string directory, IWinGet? packages, Func<CancellationToken, ComputerInfo>? detect)
    {
        Software.Initialize(directory);
        Software.Preview += list =>
        {
            if (Running) return;
            path = null;
            bundle = null;
            rows = AppRestore.Import(new BackupBundle { Software = list.Packages }).Select(item => new RestoreRow(item)).ToArray();
            appStatus = "Merged";
            ShowPreview?.Invoke();
            Render(query);
            A02.BringIntoView();
        };
        if (packages != null) restore = new(packages);
        if (detect != null) identify = detect;
    }
    DeviceInfo[]? devices;
    ComputerInfo? computer;
    BackupBundle? bundle;
    string? path;
    string pcStatus = "", deviceStatus = "", appStatus = "", query = "";
    bool rescan;
    CancellationTokenSource? work;
    RestoreRow[] rows = [];
    public bool Running => work != null;
    public bool NoResults { get; private set; }

    public sealed class RestoreRow(RestoreItem item)
    {
        public RestoreItem Item { get; set; } = item;
        public bool Selected { get; set; }
        public bool Ready => Item.State == RestoreState.Ready;
        public string Status => T(Item.State.ToString()) + "  " + Item.Detail;
        public string Package => Item.App.Id.Length == 0 ? Item.App.Version :
            $"{Item.App.Id}   ·   {Item.App.Source}   ·   {(Item.App.Version.Length == 0 ? T("Latest") : Item.App.Version)}";
    }

    public SetupPanel() => InitializeComponent();

    static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    static string T(string key) => key.Length == 0 ? "" : L.Get("Setup." + key);
    static string F(string key, params object[] args) => L.Format("Setup." + key, args);
    static string Display(string value) => string.IsNullOrWhiteSpace(value) ? T("Unknown") : value;
    static void Status(TextBlock text, string value)
    {
        text.Text = value;
        text.Visibility = Show(value.Length > 0);
        text.Margin = new Thickness(0, 8, 0, 0);
    }

    public void Render(string filter)
    {
        query = filter;
        var cards = BackupTopic.Setup.Where(t => t.Matches(query)).Select(t => t.Code).ToHashSet();
        foreach (var card in new[] { D03, D04, A02, A03, A04, A05 }) card.Visibility = Show(cards.Contains(card.Name));
        NoResults = cards.Count == 0;
        if (cards.Contains("A03")) Software.Render();
        if (cards.Contains("A04")) RenderRuntime();
        if (cards.Contains("A05")) RenderDirectX();
        Status(Baseline, bundle?.Scanned == true ? F("Baseline", bundle.Devices.Length,
            bundle.Devices.Count(d => d.Status is "MissingDriver" or "Problem")) : "");
        if (devices != null && deviceStatus == "")
        {
            int Count(string status) => devices.Count(d => d.Status == status);
            Status(DeviceReport, L.Format("Backup.Detected", devices.Length, Count("MissingDriver"), Count("Problem"),
                Count("Disconnected"), Count("UnknownDevice")));
            Issues.ItemsSource = devices.Where(d => d.Status is "MissingDriver" or "Problem" or "UnknownDevice")
                .Select(d => $"{L.Get("Backup." + d.Status)}   ·   {L.Get("Backup.Code")} {d.Code?.ToString() ?? "?"}   {d.Category}   {d.Name}   {d.Version}").ToArray();
            Issues.Visibility = Show(Issues.Items.Count > 0);
        }
        else
        {
            Status(DeviceReport, deviceStatus == "" ? "" : L.Get(deviceStatus));
            Issues.Visibility = Visibility.Collapsed;
        }
        Specs.Visibility = Show(computer != null);
        Copy.Visibility = Show(!string.IsNullOrWhiteSpace(computer?.Model));
        Support.Visibility = Show(computer?.SupportSite != null);
        if (computer != null)
        {
            Model.Text = $"{T("Model")}     {Display(computer.Manufacturer)}   {Display(computer.Model)}";
            Graphics.Text = T("Graphics") + "     " + Display(string.Join("   ·   ", computer.Graphics));
            Manual.Text = T("UnknownBrand");
            Manual.Visibility = Show(computer.SupportSite == null);
            Support.ToolTip = computer.SupportSite;
        }
        Status(PcMessage, T(pcStatus));
        Status(FileText, path == null ? "" : F("Loaded", Path.GetFileName(path), rows.Length));
        Status(Message, T(appStatus));
        CheckButton.IsEnabled = rows.Any(r => r.Item.State is not (RestoreState.Manual or RestoreState.Conflict));
        Apps.Visibility = Counts.Visibility = Show(rows.Length != 0);
        if (Apps.ItemsSource != rows) Apps.ItemsSource = rows;
        else Apps.Items.Refresh();
        Summary();
    }

    internal void StagePowerToys() => Software.StagePowerToys();

    string directXError = "";
    bool LegacyDependency => Dependency.SelectedIndex is 1 or 2 or 3;
    void RenderDirectX()
    {
        DependencyHint.Text = L.Get(Dependency.SelectedIndex switch
        {
            1 => "DirectX.D3DX",
            2 => "DirectX.Input",
            3 => "DirectX.Audio",
            4 => "DirectX.Modern",
            _ => "DirectX.Unknown"
        });
        DxDownload.Visibility = Show(LegacyDependency);
        Status(DxError, T(directXError));
    }

    void DependencyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DxConfirmed == null) return;
        DxConfirmed.IsChecked = false;
        directXError = "";
        RenderDirectX();
    }

    void OpenDirectX(object sender, RoutedEventArgs e)
    {
        if (!LegacyDependency || DxConfirmed.IsChecked != true) return;
        directXError = "";
        try { visit(OptionalTools.DirectX); }
        catch { directXError = "JumpFailed"; }
        RenderDirectX();
    }

    void Summary()
    {
        int ok = rows.Count(r => r.Item.State is RestoreState.Installed or RestoreState.Restored);
        int ready = rows.Count(r => r.Ready);
        int selected = rows.Count(r => r.Selected && r.Ready);
        Counts.Text = F("Total", ok, ready, rows.Length - ok - ready, selected);
        InstallButton.IsEnabled = selected > 0;
    }

    void Updates(object sender, RoutedEventArgs e)
    {
        rescan = true;
        try { SetupPlatform.Updates(sender == Advanced, SetupPlatform.Open); }
        catch
        {
            rescan = false;
            deviceStatus = "Setup.JumpFailed";
            Render(query);
        }
    }

    public void Returned()
    {
        if (rescan && !Running) Scan(this, new RoutedEventArgs());
    }

    async void Scan(object sender, RoutedEventArgs e)
    {
        rescan = false;
        await Run("Scanning", async token =>
        {
            devices = await Task.Run(() => new BackupPlatform().Devices(token), token);
            deviceStatus = "";
        }, key => deviceStatus = key == "Stopped" ? "Setup.Stopped" : "Backup.ScanError");
    }

    async void Detect(object sender, RoutedEventArgs e)
    {
        await Run("Detecting", async token =>
        {
            computer = await Task.Run(() => identify(token), token);
            pcStatus = "";
        }, key => pcStatus = key == "Stopped" ? key : "DetectFailed");
    }

    void CopyModel(object sender, RoutedEventArgs e)
    {
        if (computer == null) return;
        try { Clipboard.SetText(computer.Model); pcStatus = "Copied"; }
        catch { pcStatus = "ClipboardError"; }
        Render(query);
    }

    void OpenSite(object sender, RoutedEventArgs e)
    {
        string? site = sender == Support ? computer?.SupportSite : ComputerInfo.Component((string)((Button)sender).Tag);
        if (site == null) return;
        try { SetupPlatform.Open(site); }
        catch { pcStatus = "JumpFailed"; Render(query); }
    }

    async void Open(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Setup Kit|SetupKit-backup.json|JSON|*.json" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await LoadBackup(dialog.FileName);
    }

    public Task LoadBackup(string file) => Run("Loading", async token =>
    {
        bundle = null;
        path = null;
        rows = [];
        var loaded = await Task.Run(() => BackupFiles.Read(file), token);
        token.ThrowIfCancellationRequested();
        rows = AppRestore.Import(loaded).Select(i => new RestoreRow(i)).ToArray();
        bundle = loaded;
        path = file;
        appStatus = rows.Length == 0 ? "Empty" : "";
    }, key => appStatus = key == "Stopped" ? key : "Invalid");

    void Chosen(object sender, RoutedEventArgs e) => Summary();

    async void Check(object sender, RoutedEventArgs e)
    {
        var candidates = rows.Where(r => r.Item.State is not (RestoreState.Manual or RestoreState.Conflict)).ToArray();
        foreach (var row in candidates)
        {
            row.Selected = false;
            row.Item = new(row.Item.App, RestoreState.Pending);
        }
        await ProcessRows(candidates, false);
    }

    async void Install(object sender, RoutedEventArgs e) =>
        await Review(rows.Where(r => r.Ready && r.Selected).ToArray());

    async void Retry(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is RestoreRow row && row.Item.Retryable) await Review([row]);
    }

    async Task Review(RestoreRow[] chosen)
    {
        if (Running || chosen.Length == 0) return;
        var owner = Window.GetWindow(this);
        var dialog = new Window
        {
            Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Title = L.Get("Ui.ConfirmRestore"), Width = 610, Height = 400, MinWidth = 420, MinHeight = 300,
            Background = owner.Background, Foreground = owner.Foreground, FontSize = 14
        };
        var panel = new DockPanel { Margin = new Thickness(20) };
        dialog.Content = panel;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var confirm = new Button { Content = L.Get("Ui.ConfirmRestore"), Padding = new Thickness(20, 8, 20, 8), Style = (Style)FindResource("Primary") };
        confirm.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(new Button { Content = L.Get("Ui.CloseRestore"), IsCancel = true, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) });
        buttons.Children.Add(confirm);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        var prompt = new TextBlock { Text = T("Review"), TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(prompt, Dock.Top);
        panel.Children.Add(prompt);
        panel.Children.Add(new TextBox
        {
            Text = string.Join(Environment.NewLine, chosen.Select(row => row.Package)),
            Margin = new Thickness(0, 16, 0, 16), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        if (dialog.ShowDialog() == true) await ProcessRows(chosen, true);
    }

    async Task ProcessRows(RestoreRow[] chosen, bool install)
    {
        string action = install ? "Installing" : "Checking";
        await Run(action, async token =>
        {
            Progress.IsIndeterminate = false;
            var check = restore.BeginPreview();
            Progress.Maximum = chosen.Length;
            Progress.Value = 0;
            foreach (var row in chosen)
            {
                token.ThrowIfCancellationRequested();
                ProgressText.Text = $"{T(action)}   {Progress.Value + 1}/{chosen.Length}   {row.Item.App.Id}";
                row.Item = await Task.Run(() => install ? restore.Install(row.Item, token) : check(row.Item, token), token);
                row.Selected = false;
                Progress.Value++;
            }
            appStatus = install ? "Finished" : rows.Any(r => r.Ready) ? "Checked" : "";
        }, key => appStatus = key);
    }

    async Task Run(string status, Func<CancellationToken, Task> job, Action<string> report)
    {
        if (Running) return;
        using var cancel = work = new CancellationTokenSource();
        Body.IsEnabled = false;
        Activity.Visibility = Visibility.Visible;
        Progress.IsIndeterminate = true;
        ProgressText.Text = T(status);
        Activity.BringIntoView();
        try { await job(cancel.Token); }
        catch (OperationCanceledException) { report("Stopped"); }
        catch (Exception) { report("FailedOperation"); }
        finally
        {
            work = null;
            Activity.Visibility = Visibility.Collapsed;
            Body.IsEnabled = true;
            Render(query);
            if (status is "Checking" or "Installing" or "Loading" && Message.IsVisible) Message.BringIntoView();
            Returned();
        }
    }

    public void Stop()
    {
        work?.Cancel();
        ProgressText.Text = T("Stopping");
    }

    void StopClick(object sender, RoutedEventArgs e) => Stop();
}
