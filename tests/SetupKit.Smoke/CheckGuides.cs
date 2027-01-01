using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SetupKit.App;
using SetupKit.Core;

internal static partial class Program
{
    static void CheckGuides(MainWindow window, TextBox search, ComboBox language, ComboBox theme,
        string directory, List<Entry> visited, Action<string> draw)
    {
        var sections = (ItemsControl)window.FindName("Sections");
        Row[] VisibleRows() => sections.Items.Cast<MainWindow.Section>().SelectMany(s => s.Rows).ToArray();
        var all = VisibleRows();
        Row Find(string id) => all.Single(r => r.Info.Id == id);
        T[] Controls<T>(Row row) where T : FrameworkElement
        {
            window.UpdateLayout();
            return Descendants<T>(sections).Where(c => c.IsVisible && c.DataContext == row).ToArray();
        }
        void Open(Row row) => Controls<Button>(row).Single(b => b.Content is StackPanel)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ComboBox Picker(Row row, string label = "Ui.GuideGoal") =>
            Controls<ComboBox>(row).Single(c => AutomationProperties.GetName(c) == L.Get(label));
        void Only(Row row)
        {
            if (all.Single(r => r.Selected) != row || row.IsComplete || !row.Pending || row.Plan() != null ||
                ((Button)window.FindName("ApplyButton")).IsEnabled)
                throw new Exception("manual target changed another preference: " + row.Info.Id);
        }

        search.Text = "taskbar preferences";
        var taskbar = Find(Guide.TaskbarSearch);
        if (VisibleRows().Length != 4) throw new Exception("taskbar search");
        CheckHeader(window, sections, taskbar);
        Open(taskbar);
        Only(taskbar);
        if (visited.Single() != taskbar.Info || !taskbar.Expanded) throw new Exception("manual page");
        Picker(taskbar).SelectedValue = "Guide.Icon";
        draw("taskbar");
        if (taskbar.Target != "Guide.Icon") throw new Exception("goal binding");
        Controls<CheckBox>(taskbar).Single(c => c.Content as string == L.Get("Ui.Confirmed")).IsChecked = true;
        if (!taskbar.IsComplete || taskbar.Pending) throw new Exception("confirmation");
        Picker(taskbar).SelectedValue = "Guide.Hide";
        Only(taskbar);
        language.SelectedIndex = 1;
        window.UpdateLayout();
        if (!taskbar.GoalText.Contains("Hide") || (string)Picker(taskbar).SelectedValue != "Guide.Hide")
            throw new Exception("localized target");
        taskbar.Selected = false;
        taskbar.Expanded = false;

        search.Text = "最近文件 explorer";
        var recent = VisibleRows().Single();
        Open(recent);
        Only(recent);
        if (recent.Info.Id != Guide.RecentFiles || Find(Guide.ExplorerStart).Selected) throw new Exception("file independence");
        recent.Selected = recent.Expanded = false;

        ((RadioButton)window.FindName("PrivacyPage")).IsChecked = true;
        if (VisibleRows().Length != 5) throw new Exception("privacy navigation");
        theme.SelectedIndex = 1;
        var history = Find(Guide.ClipHistory);
        history.Expanded = true;
        Picker(history).SelectedValue = "on";
        Only(history);
        draw("privacy-en");
        history.Selected = history.Expanded = false;
        search.Text = "麦克风 mic";
        var mic = VisibleRows().Single();
        Open(mic);
        Only(mic);
        if (mic.Info.Id != Guide.Microphone || Controls<ComboBox>(mic).Length != 0)
            throw new Exception("microphone permission must stay manual");
        mic.Selected = mic.Expanded = false;
        mic.SetContext(new(26100, "hide:privacy-microphone"));
        var count = visited.Count;
        Open(mic);
        if (visited.Count != count || mic.Advice != L.Get("Guide.HiddenPage"))
            throw new Exception("hidden page launched");
        Only(mic);
        mic.Selected = mic.Expanded = false;
        ((RadioButton)window.FindName("DesktopPage")).IsChecked = true;
        search.Text = "定时勿扰";
        var schedule = VisibleRows().Single();
        schedule.Expanded = true;
        var times = Controls<TextBox>(schedule);
        void Save() => Controls<Button>(schedule).Single(c => c.Content as string == L.Get("Ui.GuideSave"))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        times[0].Text = "22:00";
        times[1].Text = "22:00";
        Save();
        if (!schedule.BadTime || schedule.Selected) throw new Exception("invalid time accepted");
        times[1].Text = "07:00";
        Save();
        Only(schedule);
        if (schedule.Target != "22:00-07:00" || schedule.BadTime) throw new Exception("overnight range");
        schedule.Done = true;
        Open(schedule);
        Only(schedule);
        Descendants<Button>(window).Single(b => AutomationProperties.GetName(b) == L.Get("Ui.Refresh"))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Width = 880;
        draw("quiet-hours-en");
        using (var stream = File.OpenRead(Path.Combine(directory, "session.json")))
        {
            var session = System.Text.Json.JsonSerializer.Deserialize<MainWindow.Session>(stream, Storage.Json)!;
            var saved = new Row(schedule.Info);
            saved.Refresh(new Unsupported(), Profile.Parse(session.Profile, out _), true, session.Done.Contains(schedule.Info.Id));
            if (!saved.Pending || saved.StartTime != "22:00" || saved.EndTime != "07:00")
                throw new Exception("saved schedule");
        }
        Picker(schedule).SelectedValue = "off";
        if (schedule.Target != "off" || schedule.StartTime.Length != 0) throw new Exception("stale schedule");
        schedule.Selected = schedule.Expanded = false;

        theme.SelectedIndex = 0;
        language.SelectedIndex = 0;
        window.Width = 1060;
        search.Text = "锁屏内容";
        var tips = Find(Guide.LockTips);
        tips.Expanded = true;
        Picker(tips, "Ui.GuideBackground").SelectedValue = "Guide.Spotlight";
        if (all.Any(r => r.Selected) || !tips.Advice.Contains(L.Get("Guide.TipsSpotlight")))
            throw new Exception("current background treated as a goal");
        draw("lockscreen");
        tips.Expanded = false;
        ((RadioButton)window.FindName("AllPage")).IsChecked = true;
        if (all.Any(r => r.Selected || r.Done)) throw new Exception("unexpected selection after reset");
    }
}
