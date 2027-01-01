using System.Windows;
using System.Windows.Media;
using SetupKit.Core;

namespace SetupKit.App;

public partial class App : Application
{
    readonly Mutex instance = new(false, @"Local\Win11SetupKit-811B69E7");
    bool owner;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // A host can supply a window with its own settings and storage before the dispatcher starts.
        if (MainWindow != null) return;
        try { owner = instance.WaitOne(0); } catch (AbandonedMutexException) { owner = true; }
        if (!owner)
        {
            L.IsEnglish = DisplayPreferences.Load(DisplayPreferences.DataDirectory, out _).Language == "en";
            MessageBox.Show(L.Get("AlreadyRunning"));
            Shutdown();
            return;
        }
        new MainWindow().Show();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        if (owner) instance.ReleaseMutex();
        instance.Dispose();
        base.OnExit(e);
    }

    public void SetPalette(bool night)
    {
#pragma warning disable WPF0001
        ThemeMode = night ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        void Add(string key, string light, string deep)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(night ? deep : light));
            brush.Freeze();
            Resources[key] = brush;
        }
        Add("Canvas", "#F4F6FA", "#202124");
        Add("Rail", "#ECF1F8", "#191B1F");
        Add("Surface", "#FEFEFF", "#2B2D30");
        Add("Stroke", "#E1E6ED", "#414347");
        Add("Ink", "#1C2532", "#F2F4F8");
        Add("Muted", "#586576", "#BCC5D0");
        Add("Blue", "#0067B9", "#78C9FF");
        Add("OnBlue", "#FFFFFF", "#102535");
        Add("Hover", "#10004778", "#16FFFFFF");
        Add("Selected", "#DCE6F2", "#343A42");
        Add("Good", "#107350", "#74DBB1");
    }
}
