using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SetupKit.App;
using SetupKit.Core;
using SetupKit.Windows;

internal static partial class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        var system = new WindowsSettings();
        foreach (var id in new[] { Catalog.Mouse, Catalog.AC, Catalog.DC, Catalog.Warning, Catalog.Uac, Catalog.Extensions, Catalog.Hidden })
        {
            try { Console.WriteLine(id + " read OK: " + system.Read(id).Label); }
            catch (Exception ex) { Console.WriteLine(id + " fallback: " + ex.Message); }
        }
        Console.WriteLine("Display frequency read: " + (DisplaySettings.CurrentHz()?.ToString() ?? "n/a"));
        Console.WriteLine("Known folders read: " + KnownFolder.All.Count(f => f.Location() != null));
        var app = new App();
        app.InitializeComponent();
        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SetupKit-" + Guid.NewGuid().ToString("N"));
        var visited = new List<Entry>();
        var optional = new SampleTools();
        var w = new MainWindow(new Demo(), directory, new PreviewClient(),
            _ => new ComputerInfo("Lenovo", "Example 14", ["Intel Graphics", "NVIDIA Graphics"], 2), new FakeDrivers(),
            visited.Add, () => new GuideContext(26100), optional);
        var language = (ComboBox)w.FindName("LanguagePicker");
        var theme = (ComboBox)w.FindName("ThemePicker");
        var heading = (TextBlock)w.FindName("Heading");
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = -16000; w.Top = -16000; w.ShowInTaskbar = false; w.ShowActivated = false;
        w.Show();
        theme.SelectedIndex = 0;
        void Draw(string name)
        {
            w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            w.UpdateLayout();
            var root = (Grid)w.Content;
            var expected = theme.SelectedIndex == 1 ? ThemeMode.Dark : ThemeMode.Light;
            bool darkCanvas = ((SolidColorBrush)root.Background).Color.R < 128;
            if (app.Windows.Count != 1 || app.ThemeMode != expected || w.ThemeMode != expected ||
                darkCanvas != (expected == ThemeMode.Dark)) throw new Exception("inconsistent theme: " + name);
            var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = System.IO.File.Create(System.IO.Path.Combine(args[0], name + ".png"));
            png.Save(stream);
        }
        Draw("light");
        var sections = (ItemsControl)w.FindName("Sections");
        Row[] Rows() => sections.Items.Cast<MainWindow.Section>().SelectMany(s => s.Rows).ToArray();
        if (Rows().Length != 46 || Rows().Any(r => r.Selected)) throw new Exception("initial state");
        var search = (TextBox)w.FindName("Search");
        search.Text = "driver backup";
        var backupHits = (ItemsControl)w.FindName("BackupResults");
        if (!backupHits.Items.Cast<BackupTopic>().Any(t => t.Code == "D02")) throw new Exception("Backup search");
        ((RadioButton)w.FindName("BackupPage")).IsChecked = true;
        var panel = (BackupPanel)w.FindName("Backup");
        var recovery = (ComboBox)panel.FindName("Recovery");
        recovery.SelectedIndex = 1;
        Draw("backup");
        language.SelectedIndex = 1;
        theme.SelectedIndex = 1;
        Draw("backup-en");
        search.Text = "网卡 Bluetooth";
        var packages = (ListBox)panel.FindName("Packages");
        if (!((Border)panel.FindName("D02")).IsVisible || ((Border)panel.FindName("B02")).IsVisible ||
            recovery.SelectedIndex != 1) throw new Exception("Mixed backup search");
        var folder = BackupFiles.Create(directory);
        var inf = Path.Combine(folder, "Drivers", "radio.inf");
        Directory.CreateDirectory(Path.GetDirectoryName(inf)!);
        File.WriteAllText(inf, "[Version]");
        BackupFiles.Save(folder, new()
        {
            Devices = [new("Example Wi-Fi", "Net", "Test", 0, true, "1.0", "oem1.inf")],
            Scanned = true, Drivers = [new("Drivers/radio.inf", BackupFiles.Hash(inf), "oem1.inf", "1.0")],
            AppsScanned = true, Software = [new("Manual app","1.0"), new("Portable", "", Portable:true)]
        });
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(w.Dispatcher));
        var task = panel.OpenFile(Path.Combine(folder, BackupFiles.Manifest));
        SynchronizationContext.SetSynchronizationContext(context);
        while (!task.IsCompleted)
        {
            Thread.Sleep(5);
            w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        task.GetAwaiter().GetResult();
        Draw("backup-offline");
        if (recovery.IsEnabled || packages.Items.Count != 1 ||
            !((BackupPanel.PackageRow)packages.Items[0]).Label.Contains("INF verified"))
            throw new Exception("Offline report: " + ((TextBlock)panel.FindName("Message")).Text);
        search.Text = "便携软件";
        Draw("backup-software");
        if (((ListBox)panel.FindName("Apps")).Items.Count != 2) throw new Exception("manual inventory");
        ((Button)panel.FindName("OpenButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (recovery.SelectedIndex != 1 || !recovery.IsEnabled) throw new Exception("draft lost");
        language.SelectedIndex = 0;
        theme.SelectedIndex = 0;
        ((RadioButton)w.FindName("AllPage")).IsChecked = true;
        CheckSetup(w, search, language, theme, folder, Draw);
        CheckDrivers(w, search, language, theme, directory, Draw);
        CheckGuides(w, search, language, theme, directory, visited, Draw);
        CheckDiagnostics(w, search, language, theme, Draw);
        CheckOptional(w, search, language, theme, optional, Draw);
        search.Text = "MOUSE ACCELERATION";
        if (Rows().Single().Info.Id != Catalog.Mouse) throw new Exception("English search in Chinese");
        Rows()[0].Expanded = true;
        language.SelectedIndex = 1;
        Draw("search-en");
        if (heading.Text != "All settings" || Rows().Single().Info.Title != "Enhance pointer precision" ||
            !Rows().Single().Expanded || search.Text != "MOUSE ACCELERATION" || theme.SelectedIndex != 0)
            throw new Exception("language change lost current state");
        search.Text = "鼠标加速";
        if (Rows().Single().Info.Id != Catalog.Mouse) throw new Exception("Chinese search in English");
        Rows()[0].Expanded = false;
        search.Clear();
        Draw("english");
        if (Rows().Any(row => row.Info.Title.Any(c => c >= 0x4e00 && c <= 0x9fff)))
            throw new Exception("missing English titles");
        ((RadioButton)w.FindName("DesktopPage")).IsChecked = true;
        language.SelectedIndex = 0;
        if (heading.Text != "桌面与通知" || Rows().Length != 15) throw new Exception("category changed");
        ((RadioButton)w.FindName("AllPage")).IsChecked = true;
        var watermark = (Grid)w.FindName("Watermark");
        var magnifier = watermark.Children.OfType<TextBlock>().Single(t => t.Text == "\uE721");
        if (!magnifier.IsVisible) throw new Exception("empty search should show magnifier");
        search.Text = " ";
        if (magnifier.IsVisible || Rows().Length != 46) throw new Exception("whitespace search");
        search.Focus();
        search.Text = "鼠标加速";
        Draw("search");
        if (magnifier.IsVisible) throw new Exception("search icons overlap");
        CheckHeader(w, sections, Rows().Single());
        if (Rows().Length != 1) throw new Exception("search");
        Rows()[0].Target = "off";
        search.Clear();
        if (!magnifier.IsVisible) throw new Exception("clearing search did not restore the icon");
        var row = Rows().First(r => r.Info.Id == Catalog.AC);
        row.Target = "bestPerformance";
        Rows()[3].Done = true;
        ((RadioButton)w.FindName("ListPage")).IsChecked = true;
        if (Rows().Length != 3 || Rows().Count(r => r.Plan() != null) != 2) throw new Exception("selection");
        Draw("list");
        w.Width = 880;
        theme.SelectedIndex = 1;
        if (w.ThemeMode != ThemeMode.Dark || app.ThemeMode != ThemeMode.Dark || language.SelectedIndex != 0)
            throw new Exception("independent dark theme");
        w.UpdateLayout();
        CheckHeader(w, sections, Rows()[2]);
        Rows()[2].Expanded = true;
        Draw("dark");
        language.SelectedIndex = 1;
        Draw("dark-en");
        if (Rows().Count(r => r.Plan() != null) != 2 || Rows()[0].Target != "bestPerformance" ||
            !Rows()[2].Done || !Rows()[2].Expanded || heading.Text != "My checklist")
            throw new Exception("language change lost checklist state");
        if (L.LocalizeMessage("已读回并确认") != "Verified") throw new Exception("legacy history translation");
        theme.SelectedIndex = 0;
        if (w.ThemeMode != ThemeMode.Light || language.SelectedIndex != 1) throw new Exception("independent light theme");
        Draw("back-light");
        theme.SelectedIndex = 1;
        ((RadioButton)w.FindName("HistoryPage")).IsChecked = true;
        Draw("history");
        if (heading.Text != "Change history") throw new Exception("history navigation");
        ((RadioButton)w.FindName("AllPage")).IsChecked = true;
        search.Text = "个人文件夹";
        Rows().Single().Expanded = true;
        if (Rows()[0].Folders.Length != 6) throw new Exception("known folders");
        w.UpdateLayout();
        if (Descendants<Button>(sections).Count(b => b.IsVisible && b.Content as string == L.Get("Ui.Migrate")) != 2)
            throw new Exception("migration entry points");
        CheckMigration(w, args[0], "migration-en");
        language.SelectedIndex = 0;
        theme.SelectedIndex = 0;
        CheckMigration(w, args[0], "migration");
        language.SelectedIndex = 1;
        theme.SelectedIndex = 1;
        Rows()[0].Expanded = false;
        search.Clear();
        if (Rows().Count(r => r.Selected) != 3) throw new Exception("refresh selection");
        // Presets have their own search and must leave the current checklist alone until loaded.
        ((RadioButton)w.FindName("PresetsPage")).IsChecked = true;
        var presets = (ItemsControl)w.FindName("Presets");
        if (presets.Items.Count != 4) throw new Exception("preset count");
        Draw("presets-en");
        search.Text = "安静办公";
        if (presets.Items.Cast<Preset>().Single().Scene != Scene.Quiet) throw new Exception("Chinese preset search");
        search.Clear();
        ((RadioButton)w.FindName("SoundPage")).IsChecked = true;
        if (Rows().Length != 2 || Rows().Any(r => !r.Available)) throw new Exception("sound controls");
        Rows()[0].Expanded = true;
        Draw("sounds-en");
        language.SelectedIndex = 0;
        w.Width = 1060;
        theme.SelectedIndex = 0;
        search.Text = "UAC sound";
        if (Rows().Single().Info.Id != Catalog.Uac) throw new Exception("UAC search");
        search.Clear();
        Rows()[1].Expanded = true;
        Draw("sounds");
        search.Text = "关闭系统提示音";
        if (Rows().Length != 2) throw new Exception("warning alias");
        search.Clear();
        var unavailable = new Row(Catalog.Find(Catalog.Warning)!);
        unavailable.Refresh(new Unsupported(), PresetLibrary.BuiltIn(Scene.Quiet), true);
        if (unavailable.Plan() != null || !unavailable.ShowManualButton || unavailable.IsComplete)
            throw new Exception("unsupported scheme must use manual guidance");
        ((RadioButton)w.FindName("GamingPage")).IsChecked = true;
        Draw("gaming");
        Rows()[0].Expanded = false;
        ((RadioButton)w.FindName("FilesPage")).IsChecked = true;
        Draw("files");
        ((RadioButton)w.FindName("PresetsPage")).IsChecked = true;
        Draw("presets");
        language.SelectedIndex = 1;
        theme.SelectedIndex = 1;
        L.IsEnglish = false;
        app.SetPalette(false);
        var copy = new MainWindow(new Demo(), directory);
        if (((TextBlock)copy.FindName("Heading")).Text != "All settings" || copy.ThemeMode != ThemeMode.Dark)
            throw new Exception("display preferences were not restored");
        if (DisplayPreferences.Load(directory, out var invalid) != new DisplayPreferences("en", "dark") || invalid)
            throw new Exception("preferences file");
        var saved = ((ItemsControl)copy.FindName("Sections")).Items.Cast<MainWindow.Section>().SelectMany(s => s.Rows).ToArray();
        if (saved.Count(r => r.Selected) != 3 || saved.Count(r => r.Done) != 1) throw new Exception("persistence");
        copy.Close();

        var fresh = new MainWindow(new Demo(), System.IO.Path.Combine(directory, "New"))
        { WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000, ShowInTaskbar = false, ShowActivated = false };
        fresh.Show();
        ((RadioButton)fresh.FindName("PresetsPage")).IsChecked = true;
        fresh.UpdateLayout();
        var cards = (ItemsControl)fresh.FindName("Presets");
        var loadQuiet = Descendants<Button>(cards).Single(b => b.DataContext is Preset { Scene: Scene.Quiet }
            && Equals(b.Content, L.Get("Ui.LoadPreset")));
        loadQuiet.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var quiet = ((ItemsControl)fresh.FindName("Sections")).Items.Cast<MainWindow.Section>().SelectMany(s => s.Rows).ToArray();
        if (quiet.Length != 5 || quiet.Count(r => r.Plan()?.After.Mode == "off") != 2)
            throw new Exception("preset should prepare, not execute, sound changes");
        ((RadioButton)fresh.FindName("AllPage")).IsChecked = true;
        ((TextBox)fresh.FindName("Search")).Text = "UAC";
        var uac = ((ItemsControl)fresh.FindName("Sections")).Items.Cast<MainWindow.Section>()
            .SelectMany(s => s.Rows).Single(r => r.Info.Id == Catalog.Uac);
        uac.Selected = false;
        if (uac.Plan() != null || quiet.Count(r => r.Plan() != null) != 1)
            throw new Exception("editable preset target");
        fresh.Close();
        w.Close();
        Console.WriteLine("UI smoke checks passed");
    }
    static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var item in Descendants<T>(child)) yield return item;
        }
    }

    static void CheckHeader(Window window, ItemsControl sections, Row row)
    {
        window.UpdateLayout();
        var toggle = Descendants<Button>(sections).Single(b => b.DataContext == row && b.Name == "ToggleDetails");
        var header = VisualTreeHelper.GetParent(toggle);
        bool Hits(FrameworkElement element, FrameworkElement expected)
        {
            var center = new Point(element.ActualWidth / 2, element.ActualHeight / 2);
            var hit = window.InputHitTest(element.TranslatePoint(center, window)) as DependencyObject;

            return hit == expected || (hit != null && expected.IsAncestorOf(hit));
        }
        var texts = Descendants<TextBlock>(header).Where(t => !t.IsHitTestVisible && t.DataContext == row).ToArray();
        foreach (var label in new[] { row.Info.Icon, row.Info.Title, row.Hint })
            if (!Hits(texts.First(t => t.Text == label), toggle)) throw new Exception($"header hit target: {label}");
        var arrow = texts.Single(t => Grid.GetColumn(t) == 3 && t.Text == "\uE70D");
        if (!Hits(arrow, toggle)) throw new Exception("chevron");
        if (!Hits(toggle, toggle)) throw new Exception("header whitespace");
        var check = Descendants<CheckBox>(header).Single();
        if (!Hits(check, check)) throw new Exception("checkbox intercepted");
        FrameworkElement action = row.Available ? Descendants<ComboBox>(header).Single() :
            Descendants<Button>(header).Single(b => b != toggle && b.IsVisible);
        if (!Hits(action, action)) throw new Exception("action intercepted");
        bool selected = row.Selected;
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
        if (!row.Expanded || row.Selected != selected) throw new Exception("expand");
        if (arrow.Text != "\uE70E" || !Hits(arrow, toggle)) throw new Exception("collapse chevron");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (row.Expanded || row.Selected != selected) throw new Exception("collapse");
    }

    sealed class Sample(string from) : IFolderPlatform
    {
        public string Current(string id) => from;
        public void Check(string id, string source, string target) { }
        public FolderVolume Volume(string path) => new("DA3CA012", "Data", 146L << 30);
        public void Redirect(string id, string target) => throw new Exception("no shell writes in smoke tests");
    }

    static void CheckMigration(MainWindow owner, string output, string name)
    {
        string root = Directory.CreateDirectory(Path.Combine(output, "Sample-" + Guid.NewGuid().ToString("N"))).FullName;
        var from = Directory.CreateDirectory(Path.Combine(root, "Downloads")).FullName;
        var to = Directory.CreateDirectory(Path.Combine(root, "Archive")).FullName;
        File.WriteAllText(Path.Combine(from, "Guide.pdf"), "sample");
        File.WriteAllText(Path.Combine(to, "Notes.txt"), "sample");
        var native = new FolderPlatform();
        try
        {
            native.Volume(from);
            native.Check("Downloads", Path.Combine(output, "from"), Path.Combine(output, "to"));
            Console.WriteLine("Native volume and redirection capabilities read OK");
        }
        catch (Exception ex) { Console.WriteLine("Read-only platform fallback: " + ex.Message); }

        var win = new MigrationWindow(owner, "Downloads", new Sample(from), Path.Combine(root, "log"))
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000, ShowActivated = false
        };
        win.Show();
        T Control<T>(string key) where T : FrameworkElement => (T)win.FindName(key);
        Control<RadioButton>("Copy").IsChecked = true;
        var target = Control<TextBox>("Destination");
        target.Text = to;
        var check = Control<Button>("PreviewButton");
        // The smoke host pumps the dispatcher manually instead of calling Application.Run().
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(win.Dispatcher));
        check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        SynchronizationContext.SetSynchronizationContext(context);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!check.IsEnabled && clock.Elapsed.TotalSeconds < 10)
        {
            Thread.Sleep(10);
            win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        win.UpdateLayout();
        var go = Control<Button>("ApplyButton");
        if (!go.IsVisible || go.IsEnabled || Control<ListBox>("Files").Items.Count != 2)
            throw new Exception("preview: " + Control<TextBlock>("Status").Text);
        Control<CheckBox>("Consent").IsChecked = true;
        if (!go.IsEnabled || go.Content as string != L.Get("Ui.Go")) throw new Exception("confirmation");
        win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        win.UpdateLayout();
        var grid = (Border)win.Content;
        var bitmap = new RenderTargetBitmap((int)grid.ActualWidth, (int)grid.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(grid);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(output, name + ".png"));
        png.Save(stream);
        target.Text = from;
        if (go.Visibility != Visibility.Collapsed) throw new Exception("stale approval");
        win.Close();
        Directory.Delete(root, true);
    }

    sealed class Unsupported : ISettings
    {
        public Value Read(string id) => throw new NotSupportedException(L.Get("SoundUnavailable"));
        public void Write(string id, Value value) => throw new Exception("manual items must never write");
    }

    sealed class Demo : ISettings
    {
        public Value Read(string id) => id switch
        {
            Catalog.Mouse => new("on", 6, 10, 1),
            Catalog.Warning or Catalog.Uac => new("on", Sound: new(@"C:\Media\Custom.wav", false, ".Default", @"C:\Media\Default.wav")),
            Catalog.Extensions or Catalog.Hidden => new("off"),
            _ => new("balanced")
        };
        public void Write(string id, Value value) => throw new Exception("smoke must never write");
    }
}
