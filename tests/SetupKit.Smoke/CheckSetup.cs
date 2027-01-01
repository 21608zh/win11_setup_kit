using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SetupKit.App;
using SetupKit.Core;

internal static partial class Program
{
    sealed class PreviewClient : IWinGet
    {
        int attempts;
        public bool Available => true;
        public bool Online => true;
        public int Run(string[] args, CancellationToken token) => args[0] switch
        {
            "source" => 0,
            "list" => args[2] == "Example.Notes" || args[2] == "Example.Reader" && attempts == 2 ? 0 : unchecked((int)0x8A150014),
            "show" => args[2] == "Example.Studio" && args.Contains("--version") ? unchecked((int)0x8A150017) : 0,
            "install" when args[2] == "Example.Reader" => ++attempts == 1 ? -1 : 0,
            _ => throw new Exception("Unexpected fake WinGet request")
        };
    }

    static void CheckSetup(MainWindow window, TextBox search, ComboBox language, ComboBox theme, string folder, Action<string> draw)
    {
        var panel = (SetupPanel)window.FindName("Setup");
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
            if (panel.Running) throw new Exception("setup timeout");
            window.UpdateLayout();
        }
        void Click(string name) => Pump(() => Control<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        search.Text = "restore apps";
        window.UpdateLayout();
        var results = (ItemsControl)window.FindName("BackupResults");
        var entry = Descendants<Button>(results).Single(button => button.DataContext is BackupTopic { Code: "A02" });
        entry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!panel.IsVisible || search.Text != "A02") throw new Exception("Setup navigation");
        search.Clear();
        Click("DetectButton");
        if (!Control<TextBlock>("Graphics").Text.Contains("NVIDIA") || !Control<Button>("Support").IsVisible)
            throw new Exception("OEM model and graphics");
        draw("setup");
        language.SelectedIndex = 1;
        theme.SelectedIndex = 1;
        draw("setup-en");
        search.Text = "双显卡 GPU";
        if (!Control<Border>("D04").IsVisible || Control<Border>("A02").IsVisible) throw new Exception("Setup mixed search");
        search.Text = "软件补装";
        var bundle = BackupFiles.Read(Path.Combine(folder, BackupFiles.Manifest));
        BackupFiles.Save(folder, bundle with
        {
            Software = [
                new("Reader", "2.0", "Example.Reader", "winget"),
                new("Reader", "2.0", "Example.Reader", "winget"),
                new("Notes", "1.5", "Example.Notes", "winget"),
                new("Studio", "1.2", "Example.Studio", "winget"),
                new("Portable tool", "", Portable: true)]
        });
        void Import() => Pump(() => _ = panel.LoadBackup(Path.Combine(folder, BackupFiles.Manifest)));
        Import();
        var apps = Control<ListBox>("Apps");
        if (apps.Items.Count != 4 || Control<Button>("InstallButton").IsEnabled) throw new Exception("Load should not install");
        Click("CheckButton");
        draw("restore-en");
        var ready = apps.Items.Cast<SetupPanel.RestoreRow>().Single(row => row.Ready);
        var choice = Descendants<CheckBox>(apps).Single(box => box.DataContext == ready);
        choice.IsChecked = true;
        choice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!Control<Button>("InstallButton").IsEnabled) throw new Exception("Selection not applied");
        language.SelectedIndex = 0;
        theme.SelectedIndex = 0;
        draw("restore");
        if (!ready.Selected || !Control<Button>("InstallButton").IsEnabled ||
            !ready.Status.Contains("待安装")) throw new Exception("Selection lost across language changes");
        void Review(Button launch, bool confirm)
        {
            bool reviewed = false;
            Pump(() =>
            {
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var dialog = Application.Current.Windows.Cast<Window>().Single(d => d.Owner == window);
                    var text = Descendants<TextBox>(dialog).Single().Text;
                    reviewed = text.Contains("Example.Reader") && text.Contains("winget") && text.Contains("2.0") &&
                        !text.Contains("Example.Notes");
                    if (!confirm || !reviewed) dialog.Close();
                    else
                    {
                        var button = Descendants<Button>(dialog).Single(b => b.Content as string == L.Get("Ui.ConfirmRestore"));
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if (dialog.DialogResult != true) throw new Exception("Confirmation was not accepted");
                    }
                }));
                launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            if (!reviewed) throw new Exception("Review must contain only the selected package");
        }
        var install = Control<Button>("InstallButton");
        Review(install, false);
        if (!ready.Selected || !ready.Ready) throw new Exception("Cancellation changed selection");
        Review(install, true);
        if (!ready.Item.Retryable) throw new Exception("Expected simulated failure, got " + ready.Item.State + " " + ready.Item.Detail + " " + Control<TextBlock>("Message").Text);
        var retry = Descendants<Button>(apps).Single(b => b.IsVisible && b.DataContext == ready);
        Review(retry, true);
        if (ready.Item.State != RestoreState.Restored) throw new Exception("Retry not verified");
        Import();
        if (apps.Items.Count != 4 || Control<Button>("InstallButton").IsEnabled) throw new Exception("Duplicate import");
        CheckEight(window, search, language, theme, folder, draw);
        ((RadioButton)window.FindName("AllPage")).IsChecked = true;
    }
}
