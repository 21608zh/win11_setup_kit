using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SetupKit.App;
using SetupKit.Core;
using System.Runtime.InteropServices;

internal static partial class Program
{
    sealed class TestDiagnostics : IDiagnosticPlatform
    {
        public int Reports;
        public Utility? Tool;
        public DiagnosticResult Run(Diagnostic kind, CancellationToken token) => kind switch
        {
            Diagnostic.Battery => new(Finding.Ready, Battery: new([new(54000, 50300)],
                [new(54000, 51200, "2026-09-01"), new(54000, 50750, "2026-10-01"), new(54000, 50300, "2026-11-01")])),
            Diagnostic.Requests => new(Finding.Ready, @"SYSTEM: [PROCESS] C:\Users\private-example\video.exe"),
            Diagnostic.LastWake => new(Finding.NoData),
            Diagnostic.Timers => new(Finding.Denied),
            Diagnostic.Wifi => new(Finding.Ready, ReportAvailable: true),
            Diagnostic.Storage => new(Finding.Partial, Space:
                [new(SpaceKind.Temp, Finding.Ready, 150994944), new(SpaceKind.Downloads, Finding.Ready, 838860800),
                 new(SpaceKind.Previous, Finding.Partial, 12000000000)]),
            _ => throw new Exception("unknown action")
        };
        public void OpenReport(Diagnostic kind) { if (kind == Diagnostic.Wifi) Reports++; }
        public void Launch(Utility tool) => Tool = tool;
    }

    static void CheckDiagnostics(MainWindow window, TextBox search, ComboBox language, ComboBox theme, Action<string> draw)
    {
        var panel = (DiagnosticsPanel)window.FindName("Diagnostics");
        var platform = new TestDiagnostics();
        panel.Configure(platform, () => new Compatibility(26100, Architecture.X64, true, true, 2, 7, 7, 0, true));
        T Get<T>(string name) where T : FrameworkElement => (T)panel.FindName(name);
        void Pump()
        {
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
        }
        void Click(string button)
        {
            Pump();
            var control = Get<Button>(button);
            if (!control.IsEnabled || !control.IsVisible) throw new Exception("inactive " + button);
            var old = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(window.Dispatcher));
            try { control.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            finally { SynchronizationContext.SetSynchronizationContext(old); }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (panel.Running && watch.Elapsed.TotalSeconds < 5) { Thread.Sleep(5); Pump(); }
            if (panel.Running) throw new Exception("diagnostic timeout");
            Pump();
        }
        search.Text = "容量 batteryreport";
        Pump();
        var hits = (ItemsControl)window.FindName("BackupResults");
        Descendants<Button>(hits).Single(b => b.DataContext is BackupTopic { Code: "T01" })
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (search.Text != "T01" || !panel.IsVisible) throw new Exception("diagnostic navigation");
        search.Clear();
        draw("diagnostics");
        search.Text = "电池 battery";
        Click("Battery");
        draw("battery");
        if (Get<ItemsControl>("Bars").Items.Count != 3) throw new Exception("battery history");
        if (!Get<TextBox>("BatteryResult").Text.Contains("-900")) throw new Exception("capacity trend");
        search.Text = "睡眠 POWERCFG";
        Click("Requests");
        Click("LastWake");
        Click("Timers");
        if (!Get<TextBox>("TimersResult").Text.Contains("/waketimers") ||
            !Get<TextBox>("LastWakeResult").Text.Contains(L.Get("Diag.NoData"))) throw new Exception("power diagnostics");
        Click("ElevateTimers");
        if (platform.Tool != Utility.AdminTimers || Get<Button>("ElevateRequests").IsVisible)
            throw new Exception("unexpected admin action");
        search.Text = "T05";
        Click("Wifi");
        if (platform.Reports != 0) throw new Exception("unexpected report launch");
        Click("ViewReport");
        if (platform.Reports != 1) throw new Exception("missing report");
        search.Text = "清理建议 Windows.old";
        Click("Storage");
        var sizes = Get<ItemsControl>("SpaceRows");
        var checks = Descendants<CheckBox>(sizes).ToArray();
        if (checks.Length != 3 || checks.Any(c => c.IsChecked == true)) throw new Exception("unexpected cleanup selection");
        checks[0].IsChecked = true;
        checks[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        draw("cleanup");
        window.Width = 880;
        language.SelectedIndex = theme.SelectedIndex = 1;
        draw("cleanup-en");
        if (!Get<TextBlock>("SelectedTotal").Text.Contains("144") ||
            Descendants<CheckBox>(sizes).Count(c => c.IsChecked == true) != 1) throw new Exception("preview lost");
        Click("Cleanup");
        if (platform.Tool != Utility.Cleanup) throw new Exception("wrong storage page");
        window.Width = 1060;
        search.Text = "兼容性 report";
        Pump();
        if (Get<Button>("ExportButton").IsVisible) throw new Exception("preview required");
        Click("PreviewButton");
        draw("compatibility-en");
        var preview = Get<TextBox>("Report");
        if (!Get<Button>("ExportButton").IsVisible || !preview.Text.Contains("26100") ||
            preview.Text.Contains("private-example") || !preview.IsReadOnly) throw new Exception("export privacy");
        language.SelectedIndex = theme.SelectedIndex = 0;
        Pump();
        if (Get<Button>("ExportButton").IsVisible) throw new Exception("stale snapshot");
        search.Text = "T04";
        var sections = (ItemsControl)window.FindName("Sections");
        var rows = sections.Items.Cast<MainWindow.Section>().SelectMany(s => s.Rows).ToArray();
        if (rows.Length != 3) throw new Exception("update settings missing");
        rows[1].Expanded = true;
        rows[1].ManualGoal = "Diag.Manual";
        if (rows.Count(r => r.Selected) != 1 || rows.Any(r => r.Plan() != null)) throw new Exception("linked changes");
        draw("updates");
        rows[1].Selected = rows[1].Expanded = false;
        ((RadioButton)window.FindName("AllPage")).IsChecked = true;
        panel.EnvironmentInfo = new(26100, Architecture.X64, Architecture.X64, true);
        search.Text = "稳定版 architecture";
        Pump();
        Descendants<Button>(hits).Single(b => b.DataContext is BackupTopic { Code: "Release" })
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump();
        if (!Get<Border>("Release").IsVisible || !Get<TextBlock>("BuildSummary").Text.Contains(ReleaseInfo.Version) ||
            !((TextBlock)window.FindName("VersionLabel")).Text.Contains(ReleaseInfo.Version))
            throw new Exception("release info");
        search.Text = "便携包";
        Pump();
        var sample = Directory.CreateTempSubdirectory();
        try
        {
            string zip = Path.Combine(sample.FullName, "SetupKit-sample.zip");
            using (var file = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
                file.CreateEntry("sample");
            string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(zip)));
            File.WriteAllText(zip + ".sha256", hash + "  SetupKit-sample.zip");
            void Verify()
            {
                var old = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(window.Dispatcher));
                Task task;
                try { task = panel.VerifyPackageAsync(zip); }
                finally { SynchronizationContext.SetSynchronizationContext(old); }
                var timer = System.Diagnostics.Stopwatch.StartNew();
                while (!task.IsCompleted && timer.Elapsed.TotalSeconds < 5) { Thread.Sleep(5); Pump(); }
                if (!task.IsCompletedSuccessfully || panel.Running) throw new Exception("ZIP verification");
                Pump();
            }
            Verify();
            var output = Get<TextBox>("ZipResult");
            if (!output.IsVisible || !output.Text.Contains(L.Get("Package.Match")) ||
                !Get<Border>("Release").IsVisible) throw new Exception("local SHA-256");
            draw("release");
            language.SelectedIndex = theme.SelectedIndex = 1;
            window.Width = 880;
            draw("release-en");
            if (!output.Text.Contains("checksum matches") || !Get<TextBlock>("ScopeStatus").Text.Contains("target"))
                throw new Exception("localized verification");
            search.Text = "校验 SHA256";
            File.AppendAllText(zip, "changed");
            Verify();
            if (!output.Text.Contains(L.Get("Package.Mismatch")) || Get<Border>("Release").IsVisible)
                throw new Exception("stale match");
            window.Width = 1060;
            language.SelectedIndex = theme.SelectedIndex = 0;
        }
        finally { sample.Delete(true); }
        ((RadioButton)window.FindName("AllPage")).IsChecked = true;
    }
}
