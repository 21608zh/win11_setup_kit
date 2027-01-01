using Microsoft.Win32;
using SetupKit.Core;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace SetupKit.Windows;

public interface IBackupPlatform
{
    DeviceInfo[] Devices(CancellationToken token);
    BackupBundle ScanApps(BackupBundle data, string root, CancellationToken token);
    bool Export(string package, string directory, CancellationToken token);
    string PublishedHash(string package);
}

public sealed class BackupPlatform : IBackupPlatform
{
    static string SystemTool(string name) => Path.Combine(Environment.SystemDirectory, name);

    internal static string Run(string file, CancellationToken token, params string[] args)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, CreateNoWindow = true, UseShellExecute = false
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var proc = Process.Start(start) ?? throw new IOException(file);
        var output = proc.StandardOutput.ReadToEndAsync();
        var errors = proc.StandardError.ReadToEndAsync();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromMinutes(3));
        try { proc.WaitForExitAsync(limit.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException)
        {
            if (!proc.HasExited) proc.Kill(entireProcessTree: true);
            token.ThrowIfCancellationRequested();
            throw new TimeoutException();
        }
        errors.GetAwaiter().GetResult();
        if (proc.ExitCode != 0) throw new IOException($"{Path.GetFileName(file)} (0x{proc.ExitCode:X8})");
        return output.GetAwaiter().GetResult();
    }

    public DeviceInfo[] Devices(CancellationToken token) =>
        Scan(token).Select(device => device.Info).OrderBy(d => d.Status == "Healthy")
            .ThenBy(d => d.Status == "Disconnected").ThenBy(d => d.Kind == "Other").ThenBy(d => d.Name).ToArray();

    internal static LocalDevice[] Scan(CancellationToken token)
    {
        const string query = """
            $ErrorActionPreference='Stop'
            [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
            $drivers=@{}
            Get-CimInstance Win32_PnPSignedDriver -Property DeviceID,DriverVersion,InfName,DriverProviderName | ForEach-Object {
                if ($_.DeviceID) { $drivers[$_.DeviceID]=$_ }
            }
            $items=@(Get-PnpDevice | ForEach-Object {
                $driver=$drivers[$_.InstanceId]
                $name=if ($_.FriendlyName) {$_.FriendlyName} else {$_.Description}
                [pscustomobject]@{
                    name=[string]$name; category=[string]$_.Class; hardware=[string](@($_.HardwareID)[0])
                    code=$_.ConfigManagerErrorCode; present=$_.Present
                    instance=[string]$_.InstanceId; provider=[string]$driver.DriverProviderName
                    version=[string]$driver.DriverVersion; inf=[string]$driver.InfName
                }
            })
            ConvertTo-Json -InputObject $items -Compress
            """;
        string json = Run(SystemTool(@"WindowsPowerShell\v1.0\powershell.exe"), token,
            "-NoProfile", "-NonInteractive", "-Command", query);
        using var document = JsonDocument.Parse(json.TrimStart('\uFEFF'));
        var devices = document.RootElement.EnumerateArray().Select(value => new LocalDevice(
            value.GetProperty("instance").GetString()!, value.GetProperty("provider").GetString()!,
            value.Deserialize<DeviceInfo>(Storage.Json)!)).ToArray();
        if (devices.Length == 0) throw new IOException(L.Get("Backup.ScanError"));
        return devices;
    }

    static (InstalledApp[], bool) Installed(CancellationToken token)
    {
        var apps = new List<InstalledApp>();
        bool partial = false;
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            if (hive == RegistryHive.CurrentUser && view == RegistryView.Registry32) continue;
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                foreach (string subkey in uninstall?.GetSubKeyNames() ?? [])
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        using var key = uninstall!.OpenSubKey(subkey);
                        if (key?.GetValue("DisplayName") is string name && !string.IsNullOrWhiteSpace(name)
                            && key.GetValue("SystemComponent") is not 1)
                            apps.Add(new(name, key.GetValue("DisplayVersion") as string ?? ""));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                    { partial = true; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { partial = true; }
        }
        return (apps.ToArray(), partial);
    }

    public BackupBundle ScanApps(BackupBundle data, string root, CancellationToken token)
    {
        BackupFiles.CheckFolder(root);
        var (apps, partial) = Installed(token);
        string winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Microsoft\WindowsApps\winget.exe");
        return Inventory(data, root, apps, partial, args => Run(winget, token, args), token);
    }

    internal static BackupBundle Inventory(BackupBundle data, string root, InstalledApp[] apps, bool partial,
        Func<string[], string> run, CancellationToken token)
    {
        bool exported = false;
        string file = Path.Combine(root, $"winget-{Guid.NewGuid():N}.json");
        try
        {
            run(["export", "--output", file, "--include-versions", "--disable-interactivity"]);
            string listing = "";
            try { listing = run(["list", "--disable-interactivity"]); }
            catch (Exception ex) when (ex is IOException or TimeoutException or Win32Exception) { partial = true; }
            apps = AppInventory.Merge(apps, File.ReadAllText(file), listing);
            exported = true;
        }
        catch (Exception ex) when (ex is IOException or Win32Exception or TimeoutException or JsonException
            or InvalidOperationException or KeyNotFoundException or UnauthorizedAccessException or InvalidDataException)
        { /* Keep local inventory and report unavailability. Do not accept source agreements silently. */ }
        token.ThrowIfCancellationRequested();
        return data with
        {
            AppsScanned = true, WinGetExported = exported, InventoryIncomplete = partial,
            Software = [.. apps, .. data.Software.Where(a => a.Portable)]
        };
    }

    public string PublishedHash(string package)
    {
        if (!BackupFiles.IsOem(package)) throw new ArgumentException(nameof(package));
        return BackupFiles.Hash(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", package));
    }

    public bool Export(string package, string directory, CancellationToken token)
    {
        if (package != "*" && !BackupFiles.IsOem(package)) throw new ArgumentException(nameof(package));
        BackupFiles.CheckFolder(directory);
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(SystemTool("pnputil.exe"))
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            ArgumentList = { "/export-driver", package, directory }
        };
        using var proc = Process.Start(start) ?? throw new IOException("PnPUtil");
        // An elevated process may finish its current package. Never signal success before it exits.
        proc.WaitForExit();
        return proc.ExitCode == 0;
    }
}
