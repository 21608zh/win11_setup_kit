using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SetupKit.App;
using SetupKit.Core;
using SetupKit.Windows;

internal static partial class Program
{
    sealed class FakeDrivers : IDriverPlatform
    {
        public static DeviceInfo Adapter => new("Wi-Fi 6 AX Adapter", "Net", @"PCI\VEN_1234&DEV_5678", 0, true, "1.0.0", "oem4.inf");
        int scans;
        public LocalDevice[] Scan(CancellationToken token)
        {
            bool first = ++scans == 1;
            return [new("test-01", "Example", first ? Adapter : Adapter with { Version = "2.1.0", Code = 10 })];
        }
        public InfCheck Inspect(string file, string instance) => new(DriverIssue.None, "Example Signer", "Example", "1.0.0");
        public int Submit(string file) => throw new Exception("Unexpected install");
        public bool Active(string published, string hash) => false;
        public bool Staged(string hash) => false;
        public bool RestartedSince(DateTimeOffset started) => false;
    }

    static void CheckDrivers(MainWindow window, TextBox search, ComboBox language, ComboBox theme, string directory, Action<string> draw)
    {
        var panel = (DriverPanel)window.FindName("Drivers");
        T Control<T>(string name) where T : FrameworkElement => (T)panel.FindName(name);
        void Pump(Action start)
        {
            var context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(window.Dispatcher));
            try { start(); }
            finally { SynchronizationContext.SetSynchronizationContext(context); }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (panel.Running && watch.Elapsed.TotalSeconds < 10)
            {
                Thread.Sleep(5);
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            }
            if (panel.Running) throw new Exception("Driver operation timed out");
            window.UpdateLayout();
        }
        search.Text = "restore point";
        window.UpdateLayout();
        var results = (ItemsControl)window.FindName("BackupResults");
        Descendants<Button>(results).Single(b => b.DataContext is BackupTopic { Code: "B03" })
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
        if (!panel.IsVisible || !Control<Border>("B03").IsVisible || Control<Border>("D05").IsVisible)
            throw new Exception($"Driver search navigation {search.Text} {panel.Visibility} {Control<Border>("B03").Visibility} {Control<Border>("D05").Visibility}");
        search.Clear();
        draw("drivers");
        if (Control<Button>("CompareButton").IsEnabled) throw new Exception("Missing baseline");
        Pump(() => Control<Button>("CaptureButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        Pump(() => Control<Button>("CompareButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        var row = (DriverPanel.ChangeLine)Control<ListBox>("History").Items[0];
        if (!row.Detail.Contains("2.1.0") || !row.Detail.Contains("1.0.0")) throw new Exception("Comparison");
        draw("driver-compare");
        var root = BackupFiles.Create(directory);
        var folder = Directory.CreateDirectory(Path.Combine(root, "Drivers")).FullName;
        var inf = Path.Combine(folder, "network.inf");
        File.WriteAllText(inf, "[Version]");
        BackupFiles.Save(root, new()
        {
            Devices = [FakeDrivers.Adapter],
            Drivers = [new("Drivers/network.inf", BackupFiles.Hash(inf), "oem4.inf", "1.0.0")]
        });
        search.Text = "离线 Wi-Fi";
        Pump(() => _ = panel.LoadBackup(Path.Combine(root, BackupFiles.Manifest)));
        var list = Control<ListBox>("Choices");
        if (!list.IsVisible || list.Items.Count != 1) throw new Exception("Missing driver candidate");
        list.SelectedIndex = 0;
        var submit = Control<Button>("SubmitButton");
        if (submit.IsVisible != WindowsDrivers.ValidationMode || submit.IsEnabled)
            throw new Exception("Install must require validation mode and source confirmation");
        if (WindowsDrivers.ValidationMode)
        {
            var trust = Control<CheckBox>("Trust");
            trust.IsChecked = true;
            trust.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!submit.IsEnabled) throw new Exception("Trusted test selection");
            list.SelectedIndex = -1;
            if (submit.IsEnabled || trust.IsChecked == true) throw new Exception("Trust must reset when selection changes");
            list.SelectedIndex = 0;
        }
        draw(WindowsDrivers.ValidationMode ? "driver-validation" : "driver-verify");
        language.SelectedIndex = 1;
        theme.SelectedIndex = 1;
        draw(WindowsDrivers.ValidationMode ? "driver-validation-en" : "driver-verify-en");
        if (!((DriverPanel.Choice)list.SelectedItem).Description.Contains("Verified"))
            throw new Exception("English candidate details");
        search.Text = "驱动回退 rollback";
        draw("driver-compare-en");
        if (!Control<Border>("D06").IsVisible || Control<Border>("B03").IsVisible) throw new Exception("Mixed driver search");
        language.SelectedIndex = 0;
        theme.SelectedIndex = 0;
        ((RadioButton)window.FindName("AllPage")).IsChecked = true;
    }
}
