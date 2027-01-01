using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SetupKit.App;
using SetupKit.Core;
using SetupKit.Windows;

internal static partial class Program
{
    sealed class SampleTools : IOptionalTools
    {
        public HdrDisplay[] Targets =
        [
            new("A", 1, "Studio 27", HdrState.Unsupported),
            new("B", 2, "Canvas 32", HdrState.Active)
        ];
        public WorkspaceState State = WorkspaceState.Missing;
        public int OpenCount;
        public HdrDisplay[] Displays() => Targets;
        public WorkspaceState Workspaces() => State;
        public void OpenCalibration() => OpenCount++;
    }

    static void CheckOptional(MainWindow window, TextBox search, ComboBox language, ComboBox theme,
        SampleTools system, Action<string> draw)
    {
        void Pump()
        {
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
        }
        void Click(Button b)
        {
            if (!b.IsVisible || !b.IsEnabled) throw new Exception("inactive button: " + b.Content);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
        }
        var panel = (SetupPanel)window.FindName("Setup");
        var results = (ItemsControl)window.FindName("BackupResults");
        var sections = (ItemsControl)window.FindName("Sections");
        Row Single() => sections.Items.Cast<MainWindow.Section>().SelectMany(s => s.Rows).Single();
        var urls = new List<string>();
        panel.ConfigureRuntime(_ => new(RuntimeState.Unknown), urls.Add);
        search.Text = "老游戏 D3DX";
        Pump();
        Click(Descendants<Button>(results).Single(b => b.DataContext is BackupTopic { Code: "A05" }));
        if (search.Text != "A05" || !panel.IsVisible) throw new Exception("DirectX navigation");
        var dep = (ComboBox)panel.FindName("Dependency");
        var check = (CheckBox)panel.FindName("DxConfirmed");
        var direct = (Button)panel.FindName("DxOpen");
        if (direct.IsVisible) throw new Exception("unknown dependency");
        dep.SelectedIndex = 1;
        Pump();
        if (!direct.IsVisible || direct.IsEnabled) throw new Exception("compatibility check");
        check.IsChecked = true;
        draw("directx");
        Click(direct);
        if (urls.Single() != OptionalTools.DirectX) throw new Exception("unexpected site");
        dep.SelectedIndex = 2;
        language.SelectedIndex = theme.SelectedIndex = 1;
        draw("directx-en");
        if (check.IsChecked == true || direct.IsEnabled || dep.SelectedIndex != 2)
            throw new Exception("stale game approval");
        dep.SelectedIndex = 4;
        Pump();
        if (direct.IsVisible) throw new Exception("legacy components cannot upgrade DirectX");

        ((RadioButton)window.FindName("GamingPage")).IsChecked = true;
        search.Text = "校准 HDR";
        var hdr = Single();
        hdr.Expanded = true;
        var review = (HdrReview)hdr.Review!;
        Button? Find(string key) => Descendants<Button>(sections).SingleOrDefault(b =>
            b.IsVisible && b.Content as string == L.Get("Ui." + key));
        ComboBox Screens() => Descendants<ComboBox>(sections).Single(c => c.IsVisible && c.DataContext == review);
        draw("hdr-en");
        if (!review.CanCalibrate || Screens().Items.Count != 2 || Screens().SelectedIndex != 1)
            throw new Exception("active monitor not selected");
        Screens().SelectedIndex = 0;
        Pump();
        if (review.CanCalibrate || Find("HdrCalibration") != null) throw new Exception("unsupported display offered calibration");
        Screens().SelectedIndex = 1;
        language.SelectedIndex = theme.SelectedIndex = 0;
        draw("hdr");
        if (Screens().SelectedIndex != 1) throw new Exception("monitor selection lost");
        Click(Find("HdrCalibration")!);
        if (system.OpenCount != 1 || !hdr.Pending || hdr.Plan() != null) throw new Exception("calibration auto-confirmed");
        system.Targets = [system.Targets[0]];
        Click(Find("HdrCalibration")!);
        if (system.OpenCount != 1 || review.CanCalibrate) throw new Exception("disconnected display");
        system.Targets = [new("C", 3, "Test", HdrState.Verify)];
        Click(Find("HdrScan")!);
        if (!review.NeedsCheck || review.CanCalibrate) throw new Exception("ambiguous color capability");
        Descendants<CheckBox>(sections).Single(c => c.IsVisible && c.DataContext == review).IsChecked = true;
        Pump();
        if (!review.CanCalibrate) throw new Exception("manual HDR verification");
        system.Targets = [new("C", 3, "Test", HdrState.Off)];
        Click(Find("HdrScan")!);
        if (review.Verified || review.CanCalibrate) throw new Exception("inactive display");
        Click(Find("SkipTool")!);
        if (hdr.Expanded || hdr.Selected || hdr.Done) throw new Exception("skipped item should be excluded");

        search.Text = "工作区 layout";
        var workspace = Single();
        workspace.Expanded = true;
        draw("workspaces");
        var lists = (SoftwarePanel)panel.FindName("Software");
        var candidates = (ListBox)lists.FindName("Candidates");
        var existing = candidates.Items.Cast<SoftwarePanel.Candidate>().ToArray();
        for (int i = 0; i < 2; i++)
        {
            Click(Find("WorkspaceAdd")!);
            if (search.Text != "A03" || !lists.IsVisible || candidates.Items.Count != existing.Length + 1 ||
                !candidates.Items.Cast<SoftwarePanel.Candidate>().Single(c => c.App == OptionalTools.PowerToys).Picked ||
                existing.Any(x => !candidates.Items.Contains(x))) throw new Exception("software draft changed");
            ((RadioButton)window.FindName("GamingPage")).IsChecked = true;
            search.Text = "G05";
            Pump();
        }
        system.State = WorkspaceState.Enabled;
        Click(Find("WorkspaceCheck")!);
        language.SelectedIndex = theme.SelectedIndex = 1;
        window.Width = 880;
        draw("workspaces-en");
        if (Find("WorkspaceAdd") != null || !((WorkspaceReview)workspace.Review!).ShowSteps || workspace.Selected)
            throw new Exception("workspace guidance");
        Click(Find("SkipTool")!);
        language.SelectedIndex = theme.SelectedIndex = 0;
        window.Width = 1060;
        ((RadioButton)window.FindName("AllPage")).IsChecked = true;
    }
}
