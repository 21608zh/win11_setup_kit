using Microsoft.Win32;
using SetupKit.Core;
using SetupKit.Windows;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SetupKit.App;

public partial class SetupPanel
{
    RuntimeCheck? x86, x64;
    string? executable;
    string runtimeError = "";
    Func<AppCpu, RuntimeCheck> inspect = VisualCpp.Check;
    Action<string> visit = SetupPlatform.Open;

    public void ConfigureRuntime(Func<AppCpu, RuntimeCheck> checker, Action<string> open)
    {
        inspect = checker;
        visit = open;
    }

    void RenderRuntime()
    {
        static string Text(RuntimeCheck? check) => check == null ? L.Get("Vc.Pending") :
            L.Get("Vc." + check.State) + (check.Version == "" ? "" : "  ·  " + check.Version);
        Result86.Text = Text(x86);
        Result64.Text = Text(x64);
        var cpu = (AppCpu)Cpu.SelectedIndex;
        Status(TargetApp, executable ?? "");
        Status(TargetHint, L.Get("Vc." + cpu + "Hint"));
        Status(VcError, runtimeError == "" ? "" : L.Get(runtimeError));
        Button86.IsEnabled = cpu != AppCpu.X64;
        Button64.IsEnabled = cpu != AppCpu.X86;
    }

    void ChangeCpu(object sender, SelectionChangedEventArgs e)
    {
        if (Button64 == null) return;
        executable = null;
        runtimeError = "";
        RenderRuntime();
    }

    void ScanRuntime(object sender, RoutedEventArgs e)
    {
        runtimeError = "";
        x86 = inspect(AppCpu.X86);
        x64 = inspect(AppCpu.X64);
        RenderRuntime();
    }

    void ChooseApp(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "EXE|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            using var stream = File.OpenRead(dialog.FileName);
            Cpu.SelectedIndex = (int)VisualCpp.Architecture(stream);
            executable = Path.GetFileName(dialog.FileName);
            ScanRuntime(sender, e);
        }
        catch
        {
            Cpu.SelectedIndex = 0;
            executable = null;
            runtimeError = "Vc.Unreadable";
            RenderRuntime();
        }
    }

    void RuntimeSite(object sender, RoutedEventArgs e)
    {
        runtimeError = "";
        try
        {
            if (sender == VcHelp) visit(VisualCpp.Help);
            else if (sender == Button86 && Button86.IsEnabled) visit(VisualCpp.Download(AppCpu.X86));
            else if (sender == Button64 && Button64.IsEnabled) visit(VisualCpp.Download(AppCpu.X64));
        }
        catch { runtimeError = "Setup.JumpFailed"; }
        RenderRuntime();
    }
}
