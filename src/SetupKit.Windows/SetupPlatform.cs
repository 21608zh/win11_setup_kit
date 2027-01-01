using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.Json;
using SetupKit.Core;

namespace SetupKit.Windows;

public sealed class WinGet : IWinGet
{
    static string Executable => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        @"Microsoft\WindowsApps\winget.exe");

    public bool Available => File.Exists(Executable);
    public bool Online => NetworkInterface.GetIsNetworkAvailable();

    public int Run(string[] arguments, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(Executable)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string arg in arguments) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new IOException("WinGet");
        var output = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (arguments[0] != "install") limit.CancelAfter(TimeSpan.FromSeconds(90));
        try { process.WaitForExitAsync(limit.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            token.ThrowIfCancellationRequested();
            throw new TimeoutException();
        }
        Task.WhenAll(output, errors).GetAwaiter().GetResult();
        return process.ExitCode;
    }
}

public static class SetupPlatform
{
    public const string Optional = "ms-settings:windowsupdate-optionalupdates";
    public const string Advanced = "ms-settings:windowsupdate-options";

    public static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    public static void Updates(bool advanced, Action<string> open)
    {
        if (!advanced)
        {
            try { open(Optional); return; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { }
        }
        open(Advanced);
    }

    public static ComputerInfo Computer(CancellationToken token)
    {
        const string query = """
            $ErrorActionPreference='Stop'
            [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
            $pc=Get-CimInstance Win32_ComputerSystem -Property Manufacturer,Model
            $video=@(Get-CimInstance Win32_VideoController -Property Name,PNPDeviceID,ConfigManagerErrorCode)
            $cards=@($video | ForEach-Object { [string]$_.Name })
            $active=@($video | Where-Object { $_.PNPDeviceID -like 'PCI\*' -and $_.ConfigManagerErrorCode -eq 0 } | Select-Object -ExpandProperty PNPDeviceID -Unique)
            [pscustomobject]@{ manufacturer=[string]$pc.Manufacturer; model=[string]$pc.Model; graphics=$cards; activeGpuCount=$active.Count } | ConvertTo-Json -Compress
            """;
        var json = BackupPlatform.Run(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            token, "-NoProfile", "-NonInteractive", "-Command", query);
        return JsonSerializer.Deserialize<ComputerInfo>(json.TrimStart('\uFEFF'), Storage.Json) ?? throw new InvalidDataException();
    }
}
