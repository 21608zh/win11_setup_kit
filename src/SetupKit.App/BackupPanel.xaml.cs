using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SetupKit.Core;
using SetupKit.Windows;

namespace SetupKit.App;

public partial class BackupPanel : UserControl
{
    readonly IBackupPlatform platform = new BackupPlatform();
    BackupBundle local = new();
    BackupBundle? offline;
    BackupBundle Data => offline ?? local;
    string? root, opened, preferences;
    HashSet<string> verified = [];
    CancellationTokenSource? work;
    bool updating, scanError;
    string status = "", detail = "";
    string filter = "";
    PackageRow[] packages = [];
    public bool Running => work != null;
    public bool NoResults { get; private set; }
    public record PackageRow(string Inf, string Label, bool Selectable)
    {
        public bool Selected { get; set; }
        public bool ReadOnly => !Selectable;
    }
    public record AppRow(InstalledApp App, string Label);
    public record Draft(BackupChecks Checks, string[] Portable);

    public BackupPanel()
    {
        InitializeComponent();
        Partition.ItemsSource = DriveInfo.GetDrives().Select(d => d.Name).ToArray();
        Partition.SelectedItem = Path.GetPathRoot(Environment.SystemDirectory);
    }

    public void Initialize(string directory)
    {
        preferences = Path.Combine(directory, "backup-checks.json");
        try
        {
            if (File.Exists(preferences))
            {
                var draft = JsonSerializer.Deserialize<Draft>(File.ReadAllText(preferences), Storage.Json)!;
                if (draft.Checks == null || !Enum.IsDefined(draft.Checks.Recovery) || draft.Portable.Any(string.IsNullOrWhiteSpace))
                    throw new InvalidDataException();
                local = local with { Checks = draft.Checks, Software = draft.Portable.Select(n => new InstalledApp(n, "", Portable: true)).ToArray() };
            }
        }
        catch { status = "Invalid"; }
    }

    static string T(string key) => L.Get("Backup." + key);
    static string F(string key, params object[] values) => L.Format("Backup." + key, values);
    static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    public void Render(string query)
    {
        filter = query;
        bool edit = offline == null;
        var data = Data;
        var c = data.Checks;
        updating = true;
        Personal.IsChecked = c.Personal;
        GamesSave.IsChecked = c.Games;
        BrowserData.IsChecked = c.Browser;
        SoftwareList.IsChecked = c.Apps;
        DriverList.IsChecked = c.Drivers;
        Recovery.SelectedIndex = (int)c.Recovery;
        updating = false;
        CheckedCount.Text = F("Progress", Checks.Children.OfType<CheckBox>().Count(b => b.IsChecked == true));
        Checks.IsEnabled = Recovery.IsEnabled = edit;
        DriveControls.Visibility = DriverActions.Visibility = ScanButton.Visibility = Manager.Visibility =
            SoftwareActions.Visibility = Show(edit);
        LocationTitle.Text = edit ? L.Get("Ui.PrepareDrive") : T("Offline");
        PathText.Text = opened ?? root ?? T("Blank");
        OpenButton.Content = L.Get(edit ? "Ui.OpenBundle" : "Ui.CloseBundle");
        Risk.Text = T("Risk");
        PartitionChanged(this, null!);
        Message.Text = (status.Length == 0 ? "" : T(status)) + detail;
        Message.Visibility = Show(Message.Text.Length != 0);

        var cards = BackupTopic.All.Where(t => t.Matches(query)).Select(t => t.Code).ToHashSet();
        foreach (var card in new[] { B01, B02, D01, D02, A01 }) card.Visibility = Show(cards.Contains(card.Name));
        NoResults = cards.Count == 0;
        var devices = data.Devices;
        int Count(string kind) => devices.Count(d => d.Status == kind);
        DeviceCount.Text = scanError && edit ? T("ScanError") : !data.Scanned ? T("None") :
            F("Detected", devices.Length, Count("MissingDriver"), Count("Problem"), Count("Disconnected"), Count("UnknownDevice"));
        Devices.ItemsSource = devices.Where(d => d.Status != "Healthy" || ShowAll.IsChecked == true)
            .Select(d => $"{T(d.Status)}   ·   {T("Code")} {d.Code?.ToString() ?? "?"}   ·   {d.Category}   {d.Name}   {d.Version}   {d.Inf}   {d.Hardware}").ToArray();
        Devices.Visibility = Show(Devices.Items.Count > 0);
        RenderPackages(data, edit);

        int manual = data.Software.Count(a => a.Id == "");
        AppCount.Text = F("AppStats", data.Software.Length - manual, manual) +
            (!data.AppsScanned ? "   " + T("NoApps") : data.WinGetExported ? "" : "\n" + T("WingetMissing")) +
            (data.InventoryIncomplete ? "\n" + T("Partial") : "");
        Apps.ItemsSource = data.Software.Where(a => Manual.IsChecked != true || a.Id.Length == 0)
            .OrderByDescending(a => a.Portable).ThenBy(a => a.Id.Length > 0).ThenBy(a => a.Name)
            .Select(a => new AppRow(a, $"{(a.Portable ? T("Portable") : a.Id == "" ? T("Manual") : a.Source + " · " + a.Id)}     {a.Name}   {a.Version}")).ToArray();
        Apps.Visibility = Show(Apps.Items.Count > 0);
    }

    void RenderPackages(BackupBundle data, bool edit)
    {
        var selected = packages.Where(p => p.Selected).Select(p => p.Inf).ToHashSet();
        List<PackageRow> lines = [];
        var used = new HashSet<string>();
        int network = 0, backed = 0;
        foreach (var group in data.Devices.OrderBy(d => d.Kind == "Other")
            .ThenBy(d => d.Status == "Disconnected").GroupBy(d => d.Inf, StringComparer.OrdinalIgnoreCase))
        {
            bool oem = BackupFiles.IsOem(group.Key);
            var file = data.Drivers.FirstOrDefault(f => oem && f.PublishedInf.Equals(group.Key, StringComparison.OrdinalIgnoreCase));
            bool good = file != null && verified.Contains(file.RelativePath);
            if (file != null) used.Add(file.RelativePath);
            var linked = group.Where(d => d.Kind != "Other").ToArray();
            network += linked.Length;
            if (good) backed += linked.Length;
            string state = T(!oem ? "NoOEM" : file == null ? "Missing" : good ? "Good" : "Bad");
            if (oem)
            {
                string devices = string.Join(" / ", group.Select(d => $"{T(d.Kind)} · {d.Name} {d.Version}").Distinct());
                lines.Add(new(group.Key, $"{state}   {group.Key}   {devices}   {file?.RelativePath}", edit)
                    { Selected = edit && selected.Contains(group.Key) });
            }
            else foreach (var d in group)
                lines.Add(new("", $"{state}   {T(d.Kind)} · {d.Name}  {d.Inf}", false));
        }
        foreach (var file in data.Drivers.Where(d => !used.Contains(d.RelativePath)))
            lines.Add(new("", $"{T(verified.Contains(file.RelativePath) ? "Good" : "Bad")}   {T("Unassigned")}   {file.Version}  {file.RelativePath}", false));
        foreach (string failed in data.FailedPackages)
            lines.Insert(0, new("", T("ExportErrors") + "   " + failed, false));
        packages = lines.ToArray();
        Packages.ItemsSource = packages;
        Packages.Visibility = Show(packages.Length != 0);
        DriverCount.Text = !data.Scanned && edit ? T("None") :
            F("DriverCount", data.Architecture, verified.Count, backed, network, data.Drivers.Length - verified.Count);
        Every.IsEnabled = data.Scanned;
        Some.IsEnabled = packages.Any(p => p.Selected);
    }

    void SelectDriver(object sender, RoutedEventArgs e) => Some.IsEnabled = packages.Any(p => p.Selected);
    void Filter(object sender, RoutedEventArgs e) => Render(filter);
    void PartitionChanged(object sender, SelectionChangedEventArgs e)
    {
        Risk.Visibility = Show((opened ?? root) is string folder && Partition.SelectedItem is string drive &&
            BackupFiles.SamePartition(folder, drive));
    }

    void Edit(object sender, RoutedEventArgs e)
    {
        if (updating || offline != null || preferences == null) return;
        local = local with { Checks = new(Personal.IsChecked == true, GamesSave.IsChecked == true, BrowserData.IsChecked == true,
            SoftwareList.IsChecked == true, DriverList.IsChecked == true, (RecoveryCheck)Recovery.SelectedIndex) };
        try
        {
            var draft = new Draft(local.Checks, local.Software.Where(a => a.Portable).Select(a => a.Name).ToArray());
            Storage.Write(preferences, JsonSerializer.Serialize(draft, Storage.Json));
            Notify("Unsaved");
        }
        catch (Exception ex) { Notify("Error", ex); }
    }

    void AppSelected(object sender, SelectionChangedEventArgs e) =>
        RemovePortable.Visibility = Show(offline == null && Apps.SelectedItem is AppRow { App.Portable: true });

    void RemoveApp(object sender, RoutedEventArgs e)
    {
        if (offline != null || Apps.SelectedItem is not AppRow { App.Portable: true } row) return;
        local = local with { Software = local.Software.Where(app => app != row.App).ToArray() };
        Edit(sender, e);
    }

    void Add(object sender, RoutedEventArgs e)
    {
        string name = Portable.Text.Trim();
        if (name.Length == 0 || local.Software.Any(a => a.Portable && a.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
        local = local with { Software = [.. local.Software, new(name, "", Portable: true)] };
        Portable.Clear();
        Edit(sender, e);
    }

    void Guide(object sender, RoutedEventArgs e)
    {
        try
        {
            if (sender == Manager)
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "mmc.exe"))
                    { ArgumentList = { Path.Combine(Environment.SystemDirectory, "devmgmt.msc") } });
            else
            {
                string url = "https://support.microsoft.com/" + (L.IsEnglish ? "en-us" : "zh-cn") + "/windows/" +
                    (sender == KeyGuide ? "security/encryption/back-up-your-bitlocker-recovery-key" :
                    "experience/backup-recovery/back-up-and-restore-with-windows-backup");
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
        }
        catch (Exception ex) { Notify("Error", ex); }
    }

    void Notify(string key, Exception? ex = null)
    {
        status = key;
        detail = ex == null ? "" : "  " + ex.Message;
        Render(filter);
    }

    bool Confirm(string text) => MessageBox.Show(Window.GetWindow(this), text, L.Get("Ui.BackupPage"),
        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    bool Pick()
    {
        var dialog = new OpenFolderDialog { Title = L.Get("Ui.PickBackup") };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return false;
        if (Partition.SelectedItem is string drive && BackupFiles.SamePartition(dialog.FolderName, drive) && !Confirm(T("Risk")))
            return false;
        if (local.Drivers.Length > 0 && !Confirm(T("Refresh"))) return false;
        try
        {
            root = BackupFiles.Create(dialog.FolderName);
            local = local with { Drivers = [], FailedPackages = [] };
            verified.Clear();
            Notify("Unsaved");
            return true;
        }
        catch (Exception ex) { Notify("Error", ex); return false; }
    }

    void Choose(object sender, RoutedEventArgs e) => Pick();
    bool EnsureRoot() => root != null || Pick();

    void Save(object sender, RoutedEventArgs e)
    {
        if (!EnsureRoot()) return;
        try { BackupFiles.Save(root!, local); Notify("Saved"); }
        catch (Exception ex) { Notify("Error", ex); }
    }

    public void Stop() => Stop(this, new RoutedEventArgs());
    void Stop(object sender, RoutedEventArgs e)
    {
        work?.Cancel();
        ActivityText.Text = T("Stopping");
    }

    async Task Run(Func<CancellationToken, Task> action, string failure = "Error")
    {
        if (work != null) return;
        using var cancel = work = new CancellationTokenSource();
        Body.IsEnabled = false;
        Activity.Visibility = Visibility.Visible;
        ActivityText.Text = T("Working");
        Activity.BringIntoView();
        try { await action(cancel.Token); }
        catch (OperationCanceledException) { Notify("Cancel"); }
        catch (Exception ex) { Notify(failure, ex); }
        finally
        {
            work = null;
            Body.IsEnabled = true;
            Activity.Visibility = Visibility.Collapsed;
            if (Message.IsVisible && status is "Error" or "ScanError" or "Invalid" or "Cancel" or "ExportErrors") Message.BringIntoView();
        }
    }

    static HashSet<string> Verify(string directory, BackupBundle bundle, CancellationToken token)
    {
        HashSet<string> result = [];
        foreach (var file in bundle.Drivers)
        {
            token.ThrowIfCancellationRequested();
            if (BackupFiles.Verify(directory, file)) result.Add(file.RelativePath);
        }
        return result;
    }

    public Task OpenFile(string path) => Run(async token =>
    {
        var directory = Path.GetDirectoryName(path)!;
        var bundle = await Task.Run(() => BackupFiles.Read(path), token);
        var valid = await Task.Run(() => Verify(directory, bundle, token), token);
        token.ThrowIfCancellationRequested();
        offline = bundle;
        opened = directory;
        verified = valid;
        Notify("Recheck");
    }, "Invalid");

    async void Open(object sender, RoutedEventArgs e)
    {
        if (offline != null)
        {
            await Run(async token =>
            {
                verified = root == null ? [] : await Task.Run(() => Verify(root, local, token), token);
                offline = null;
                opened = null;
                Notify("");
            });
            return;
        }
        var dialog = new OpenFileDialog { Filter = "Setup Kit|SetupKit-backup.json|JSON|*.json" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await OpenFile(dialog.FileName);
    }

    async void Scan(object sender, RoutedEventArgs e)
    {
        await Run(async token =>
        {
            try
            {
                var devices = await Task.Run(() => platform.Devices(token), token);
                // An OEM name can be reused after an update. Only retain links to identical installed INFs.
                var linked = await Task.Run(() => local.Drivers.Select(file =>
                {
                    if (!BackupFiles.IsOem(file.PublishedInf)) return file;
                    try { if (platform.PublishedHash(file.PublishedInf) == file.Hash) return file; }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { }
                    return file with { PublishedInf = "" };
                }).ToArray(), token);
                local = local with { Devices = devices, Drivers = linked, Scanned = true };
                scanError = false;
                Notify("Unsaved");
            }
            catch (OperationCanceledException) { throw; }
            catch
            {
                scanError = true;
                local = local with { Scanned = false, Devices = [] };
                throw;
            }
        }, "ScanError");
    }

    async void ExportApps(object sender, RoutedEventArgs e)
    {
        if (!EnsureRoot() || !Confirm(T("AppConfirm"))) return;
        await Run(async token =>
        {
            local = await Task.Run(() => platform.ScanApps(local, root!, token), token);
            BackupFiles.Save(root!, local);
            Notify("Saved");
        });
    }

    async void Export(object sender, RoutedEventArgs e)
    {
        var selection = packages.Where(p => p.Selected).Select(p => p.Inf).ToArray();
        bool all = sender == Every;
        if (!EnsureRoot() || !Confirm(T("ExportConfirm") + "\n\n" + root + "\n" +
            (all ? L.Get("Ui.ExportEvery") : string.Join(", ", selection)))) return;
        await Run(async token =>
        {
            var progress = new Progress<string>(package =>
            {
                if (work != null && !token.IsCancellationRequested) ActivityText.Text = T("Working") + "   " + package;
            });
            BackupFiles.Save(root!, local);
            try
            {
                local = await Task.Run(() => new DriverBackup(platform).Export(local, root!, selection, all, progress, token));
            }
            catch (OperationCanceledException)
            {
                local = BackupFiles.Read(Path.Combine(root!, BackupFiles.Manifest));
                throw;
            }
            finally { verified = await Task.Run(() => Verify(root!, local, CancellationToken.None)); }
            Notify(local.FailedPackages.Length == 0 ? "Saved" : "ExportErrors");
        });
    }
}
