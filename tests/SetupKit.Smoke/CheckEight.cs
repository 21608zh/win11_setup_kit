using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SetupKit.App;
using SetupKit.Core;
using SetupKit.Windows;

internal static partial class Program
{
    static void CheckEight(MainWindow window, TextBox search, ComboBox language, ComboBox theme,
        string folder, Action<string> draw)
    {
        void Pump()
        {
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
        }
        static void Click(Button button)
        {
            if (!button.IsEnabled) throw new Exception($"unexpected disabled button {button.Name}");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        var panel = (SetupPanel)window.FindName("Setup");
        var lists = (SoftwarePanel)panel.FindName("Software");
        T Get<T>(string name) where T : FrameworkElement => (T)lists.FindName(name);
        search.Text = "软件组合 merge";
        Pump();
        if (!lists.IsVisible) throw new Exception("list search");
        lists.LoadItems(Path.Combine(folder, BackupFiles.Manifest), true);
        var candidates = Get<ListBox>("Candidates");
        if (candidates.Items.Count != 3 || candidates.Items.Cast<SoftwarePanel.Candidate>().Any(c => c.Picked))
            throw new Exception("only eligible backup entries should be offered");
        var destination = Get<ComboBox>("Destination");
        foreach (var item in candidates.Items.Cast<SoftwarePanel.Candidate>()) item.Picked = item.App.Id != "Example.Studio";
        Click(Get<Button>("SaveList"));
        Click(Descendants<Button>(lists).Single(b => b.Content as string == L.Get("Ui.ListReset")));
        destination.SelectedIndex = 1;
        var file = Path.Combine(folder, "sample-apps.json");
        SoftwareList.Create([new("Reader", "3.0", "Example.Reader", "winget"),
            new("Writer", "", "Example.Writer", "winget")]).Save(file);
        lists.LoadItems(file, false);
        Click(Get<Button>("SaveList"));
        var comparison = Get<ListBox>("Comparison");
        var prepare = Get<Button>("Prepare");
        draw("lists-edit");
        if (comparison.Items.Count != 3 || prepare.IsEnabled) throw new Exception("unresolved merge");
        Click(Descendants<Button>(lists).Single(b => b.Content as string == L.Get("Ui.ListReset")));
        draw("lists");
        var combo = Descendants<ComboBox>(comparison).Single(b => b.IsVisible);
        if (combo.SelectedIndex >= 0 || combo.Items.Count != 2) throw new Exception("version must be explicit");
        combo.SelectedIndex = 1;
        Pump();
        if (!prepare.IsEnabled) throw new Exception("cannot transfer resolved list");
        language.SelectedIndex = 1;
        theme.SelectedIndex = 1;
        draw("lists-en");
        if (((System.Windows.Media.SolidColorBrush)comparison.Background).Color.R > 128)
            throw new Exception("comparison lost dark palette");
        if (!prepare.IsEnabled || Descendants<ComboBox>(comparison).Single(b => b.IsVisible).SelectedIndex != 1)
            throw new Exception("lost conflict decision on translation");
        Click(prepare);
        Pump();
        var apps = ((ListBox)panel.FindName("Apps")).Items.Cast<SetupPanel.RestoreRow>().ToArray();
        if (search.Text != "A02" || apps.Length != 3 || apps.Any(a => a.Selected || a.Item.State != RestoreState.Pending)
            || apps.Single(r => r.Item.App.Id == "Example.Reader").Item.App.Version != "3.0")
            throw new Exception("incorrect app restore handoff");

        var links = new List<string>();
        panel.ConfigureRuntime(cpu => cpu == AppCpu.X86 ? new(RuntimeState.NotDetected) :
            new(RuntimeState.Detected, "14.42.34438.0"), links.Add);
        search.Text = "运行库 x86";
        var cpu = (ComboBox)panel.FindName("Cpu");
        cpu.SelectedIndex = 1;
        Click((Button)panel.FindName("VcScan"));
        window.Width = 880;
        draw("runtime-en");
        if (((Button)panel.FindName("Button64")).IsEnabled || !((TextBlock)panel.FindName("Result86")).Text.Contains("not detected"))
            throw new Exception("runtime architecture selection");
        Click((Button)panel.FindName("Button86"));
        if (links.Single() != VisualCpp.Download(AppCpu.X86)) throw new Exception("runtime URL");
        window.Width = 1060;
        language.SelectedIndex = theme.SelectedIndex = 0;
        draw("runtime");
        if (cpu.SelectedIndex != 1 || !((TextBlock)panel.FindName("Result64")).Text.Contains("14.42"))
            throw new Exception("runtime lost on translation");
        ((RadioButton)window.FindName("GamingPage")).IsChecked = true;
        search.Text = "G03";
        var sections = (ItemsControl)window.FindName("Sections");
        Row[] Rows() => sections.Items.Cast<MainWindow.Section>().SelectMany(s => s.Rows).ToArray();
        if (Rows().Length != 2) throw new Exception("display entries");
        foreach (var row in Rows()) row.SetContext(new(26100, DisplayCount: 2));
        var remember = Rows()[0];
        remember.Expanded = true;
        remember.ManualGoal = "on";
        draw("displays");
        if (Rows()[1].Selected || !remember.Pending || !remember.Advice.Contains("2")) throw new Exception("linked monitor goals");
        remember.Selected = remember.Expanded = false;
        search.Text = "双显卡 GPU";
        var gpu = Rows().Single();
        gpu.Expanded = true;
        draw("graphics");
        if (gpu.Info.Id != Guide.Gpu || !Descendants<Button>(sections).Any(b => b.IsVisible && b.Content as string == gpu.GameButton))
            throw new Exception("game editor missing");
        gpu.Expanded = false;

        var store = new GameLibrary(folder);
        var exe = Path.Combine(folder, "test-game.exe");
        File.WriteAllText(exe, "simulated");
        store.Save(new(exe, GraphicsChoice.Performance, WindowChoice.Exclude, "75", "80"));
        foreach (var count in new[] { 1, 2, 0 })
        {
            var game = new GameWindow(window, store, gpu.Info, _ => new ComputerInfo("Example", "Test", [], count))
            { WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000, ShowActivated = false };
            game.Show();
            var status = (TextBlock)game.FindName("AdapterStatus");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (status.Text == L.Get("Setup.Detecting") && watch.Elapsed.TotalSeconds < 5) { Thread.Sleep(5); Pump(); }
            if (status.Text != GameProfile.GpuAdvice(count) || ((ComboBox)game.FindName("Preference")).IsVisible != (count > 1)
                || ((Button)game.FindName("SaveButton")).IsEnabled != (count > 1))
                throw new Exception("GPU gating: " + status.Text);
            game.Close();
        }
        var editor = new GameWindow(window, store, Catalog.Find(Guide.Windowed)!, _ => throw new Exception("unexpected GPU detection"))
        { WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000, ShowActivated = false };
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            ((TextBox)editor.FindName("After")).Text = "85";
            ((ComboBox)editor.FindName("ExceptionPicker")).SelectedIndex = 0;
            var save = (Button)editor.FindName("SaveButton");
            if (save.IsEnabled) Click(save);
            if (editor.IsVisible) editor.Close();
        }));
        if (editor.ShowDialog() != true || store.Read().Single() is not
            { After: "85", Gpu: GraphicsChoice.Performance, Windowed: WindowChoice.Default })
            throw new Exception("per-game persistence changed GPU choice");
        File.Move(exe, Path.Combine(folder, "new-game.exe"));
        var notes = new GameWindow(window, store, Catalog.Find(Guide.Windowed)!, _ => throw new Exception("unexpected GPU detection"))
        { WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000, ShowActivated = false };
        notes.Show();
        Pump();
        if (((Button)notes.FindName("SaveButton")).IsEnabled || !((Button)notes.FindName("Relink")).IsVisible ||
            ((TextBox)notes.FindName("After")).Text != "85") throw new Exception("missing game executable");
        notes.Close();
    }
}
