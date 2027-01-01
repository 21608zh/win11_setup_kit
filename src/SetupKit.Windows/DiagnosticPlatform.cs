using SetupKit.Core;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace SetupKit.Windows;

public sealed class DiagnosticPlatform(string directory) : IDiagnosticPlatform
{
    readonly string reports = Path.Combine(directory, "Reports");
    readonly Dictionary<Diagnostic, (string Path, DateTime Stamp)> generated = [];
    static string SystemTool(string name) => Path.Combine(Environment.SystemDirectory, name);
    static string WlanReport => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        @"Microsoft\Windows\WlanReport\wlan-report-latest.html");
    static bool Elevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static bool? HasWifi()
    {
        try { return NetworkInterface.GetAllNetworkInterfaces().Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211); }
        catch (NetworkInformationException) { return null; }
    }

    public static ProcessStartInfo PowerCommand(Diagnostic kind, string? output = null)
    {
        var cmd = new ProcessStartInfo(SystemTool("powercfg.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        cmd.ArgumentList.Add(kind switch
        {
            Diagnostic.Requests => "/requests",
            Diagnostic.LastWake => "/lastwake",
            Diagnostic.Timers => "/waketimers",
            Diagnostic.Battery when output != null => "/batteryreport",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        });
        if (kind == Diagnostic.Battery)
        {
            cmd.ArgumentList.Add("/output");
            cmd.ArgumentList.Add(output!);
            if (Path.GetExtension(output) == ".xml") cmd.ArgumentList.Add("/xml");
        }
        return cmd;
    }

    [DllImport("kernel32.dll")]
    static extern uint GetOEMCP();

    static DiagnosticResult Power(Diagnostic kind, CancellationToken token, string? output = null)
    {
        var cmd = PowerCommand(kind, output);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        cmd.StandardOutputEncoding = cmd.StandardErrorEncoding = Encoding.GetEncoding((int)GetOEMCP());
        using var process = Process.Start(cmd) ?? throw new IOException();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try { process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill();
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
            return new(Finding.Failed);
        }
        var result = stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult();
        return output != null && process.ExitCode == 0 ? new(Finding.Ready) :
            DiagnosticResult.Power(kind, process.ExitCode, result, Elevated());
    }

    public DiagnosticResult Run(Diagnostic kind, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            generated.Remove(kind);
            return kind switch
            {
                Diagnostic.Battery => Battery(token),
                Diagnostic.Wifi => Wireless(token),
                Diagnostic.Storage => DiskPreview.Scan(token),
                _ => Power(kind, token)
            };
        }
        catch (OperationCanceledException) { return new(Finding.Cancelled); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return new(Finding.Cancelled); }
        catch (Win32Exception ex) when (ex.NativeErrorCode is 5 or 740) { return new(Finding.Denied); }
        catch (UnauthorizedAccessException) { return new(Finding.Denied); }
        catch (Exception) { return new(Finding.Failed); }
    }

    DiagnosticResult Battery(CancellationToken token)
    {
        if (WindowsSettings.HasBattery() == false) return new(Finding.Unsupported);
        Directory.CreateDirectory(reports);
        var xml = Path.Combine(reports, Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            var run = Power(Diagnostic.Battery, token, xml);
            if (run.State != Finding.Ready) return run;
            using var stream = File.OpenRead(xml);
            var data = BatteryData.Read(stream);
            if (data.Batteries.Length == 0) return new(Finding.NoData);
            return new(data.State, Battery: data);
        }
        finally { File.Delete(xml); }
    }

    static DateTime ReportStamp(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length == 0 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return default;
        for (var parent = file.Directory; parent != null; parent = parent.Parent)
            if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint)) return default;
        return file.LastWriteTimeUtc;
    }

    DiagnosticResult Wireless(CancellationToken token)
    {
        if (HasWifi() == false) return new(Finding.Unsupported);
        var before = ReportStamp(WlanReport);
        var info = new ProcessStartInfo(SystemTool("netsh.exe"))
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Environment.SystemDirectory,
            ArgumentList = { "wlan", "show", "wlanreport" }
        };
        using var process = Process.Start(info) ?? throw new IOException();
        // Never terminate an elevated Windows tool. Ignore the result if the user cancelled.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(90));
        try { process.WaitForExitAsync(limit.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new(Finding.Failed); }
        token.ThrowIfCancellationRequested();
        if (process.ExitCode is 5 or 740) return new(Finding.Denied);
        if (process.ExitCode != 0) return new(Finding.Failed);
        var stamp = ReportStamp(WlanReport);
        if (stamp == default || stamp == before) return new(Finding.NoData);
        generated[Diagnostic.Wifi] = (WlanReport, stamp);
        return new(Finding.Ready, ReportAvailable: true);
    }

    public void OpenReport(Diagnostic kind)
    {
        if (!generated.TryGetValue(kind, out var file) || ReportStamp(file.Path) != file.Stamp)
            throw new FileNotFoundException();
        Process.Start(new ProcessStartInfo(file.Path) { UseShellExecute = true });
    }

    public static ProcessStartInfo ToolCommand(Utility tool) => tool switch
    {
        // Each explicit UAC action displays one fixed read-only command, then exits on keypress.
        Utility.AdminRequests or Utility.AdminTimers => new(SystemTool("cmd.exe"))
        {
            UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory,
            Arguments = tool == Utility.AdminRequests ? @"/d /c .\powercfg.exe /requests & pause" :
                @"/d /c .\powercfg.exe /waketimers & pause"
        },
        Utility.TaskManager => new(SystemTool("Taskmgr.exe")),
        Utility.DeviceManager => new(SystemTool("mmc.exe")) { ArgumentList = { SystemTool("devmgmt.msc") } },
        Utility.Info => new("ms-settings:about") { UseShellExecute = true },
        Utility.Cleanup => new("ms-settings:storagerecommendations") { UseShellExecute = true },
        Utility.StorageSense => new("ms-settings:storagepolicies") { UseShellExecute = true },
        Utility.Power => new("ms-settings:powersleep") { UseShellExecute = true },
        _ => throw new ArgumentOutOfRangeException(nameof(tool))
    };
    public void Launch(Utility tool) => Process.Start(ToolCommand(tool));
}

public static class DiskPreview
{
    public static DiagnosticResult Scan(CancellationToken token)
    {
        var system = Path.GetPathRoot(Environment.SystemDirectory)!;
        SpaceEstimate[] sizes = [
            Measure(SpaceKind.Temp, Path.GetTempPath(), token),
            Measure(SpaceKind.Downloads, KnownFolder.All.Single(f => f.Id == "Downloads").Location(), token),
            Measure(SpaceKind.Previous, Path.Combine(system, "Windows.old"), token)
        ];
        return new(sizes.All(x => x.State == Finding.Ready) ? Finding.Ready :
            sizes.Any(x => x.Measured) ? Finding.Partial :
            sizes.Any(x => x.State == Finding.Denied) ? Finding.Denied : Finding.NoData, Space: sizes);
    }

    // Logical file lengths, not an estimate of guaranteed reclaimable space.
    public static SpaceEstimate Measure(SpaceKind kind, string? path, CancellationToken token, int limit = 50000)
    {
        if (path == null || !Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0]))
            return new(kind, Finding.Unsupported, 0);
        long bytes = 0;
        bool partial = false;
        try
        {
            var root = new DirectoryInfo(path);
            if (root.Parent == null || new DriveInfo(root.Root.FullName).DriveType != DriveType.Fixed)
                return new(kind, Finding.Unsupported, 0);
            for (var dir = root; dir != null; dir = dir.Parent)
                if ((File.GetAttributes(dir.FullName) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    return new(kind, Finding.Unsupported, 0);
            var pending = new Stack<DirectoryInfo>();
            pending.Push(root);
            var clock = Stopwatch.StartNew();
            while (pending.TryPop(out var current))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (File.GetAttributes(current.FullName).HasFlag(FileAttributes.ReparsePoint)) { partial = true; continue; }
                    foreach (var file in current.EnumerateFileSystemInfos())
                    {
                        token.ThrowIfCancellationRequested();
                        if (--limit < 0 || clock.Elapsed.TotalSeconds > 6) return new(kind, Finding.Partial, bytes);
                        if ((file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                        { partial = true; continue; }
                        if (file is DirectoryInfo child) pending.Push(child);
                        else if (file is FileInfo item) bytes += item.Length;
                    }
                }
                catch (Exception ex) when (current != root && ex is IOException or UnauthorizedAccessException)
                { partial = true; }
            }
            return new(kind, partial ? Finding.Partial : Finding.Ready, bytes);
        }
        catch (UnauthorizedAccessException) { return new(kind, Finding.Denied, 0); }
        catch (FileNotFoundException) { return new(kind, Finding.NoData, 0); }
        catch (DirectoryNotFoundException) { return new(kind, Finding.NoData, 0); }
        catch (IOException) { return new(kind, Finding.Failed, 0); }
    }
}
