using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SetupKit.Core;

namespace SetupKit.Windows;

public enum DriverIssue { None, Architecture, Hardware, Class, Integrity, Signature, Incompatible, Unreadable }
public enum DriverOutcome { Pending, Staged, Active, Restart, NotAdopted, Failed, Cancelled, Unconfirmed }
public record InfCheck(DriverIssue Issue, string Signer = "", string Provider = "", string Version = "");
public record LocalDevice(string Instance, string Provider, DeviceInfo Info)
{
    // Device instance paths can contain serial numbers. Only the opaque identifier stays in local history.
    public DriverState Snapshot() => new(Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(Instance.ToUpperInvariant()))), Provider, Info);
}
public record DriverState(string Key, string Provider, DeviceInfo Info);
public record DriverAttempt(string DeviceKey, string Hash, DriverOutcome Outcome, int? Exit = null);
public record DriverReport(DateTimeOffset Started, DriverState[] Before, DateTimeOffset? Completed = null,
    DriverState[]? After = null, DriverAttempt? Attempt = null);
public record DriverCandidate(string Root, string Architecture, DriverFile Package, string Hardware,
    string DeviceKey, string Name, InfCheck Check)
{
    public string FileName => Path.GetFullPath(Path.Combine(Root, Package.RelativePath));
}
public record DriverChange(DriverState? Before, DriverState? After)
{
    public bool Changed => Before != After;
    public static DriverChange[] Compare(DriverReport report)
    {
        var before = report.Before.ToDictionary(d => d.Key);
        var after = (report.After ?? []).ToDictionary(d => d.Key);
        return before.Keys.Union(after.Keys).Select(k => new DriverChange(before.GetValueOrDefault(k), after.GetValueOrDefault(k)))
            .OrderByDescending(d => d.Changed).ThenBy(d => (d.After ?? d.Before)!.Info.Name).ToArray();
    }
}

public interface IDriverPlatform
{
    LocalDevice[] Scan(CancellationToken token);
    InfCheck Inspect(string file, string instance);
    int Submit(string file);
    bool Active(string published, string hash);
    bool Staged(string hash);
    bool RestartedSince(DateTimeOffset started);
}

public sealed class WindowsDrivers : IDriverPlatform
{
    public LocalDevice[] Scan(CancellationToken token) => BackupPlatform.Scan(token);
    public InfCheck Inspect(string file, string instance) => NetworkInf.Inspect(file, instance);
    static string Store => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF");

    public bool Active(string published, string hash) =>
        BackupFiles.IsOem(published) && BackupFiles.Hash(Path.Combine(Store, published)) == hash;

    public bool RestartedSince(DateTimeOffset started)
    {
        const string query = "$ErrorActionPreference='Stop'; (Get-CimInstance Win32_OperatingSystem -Property LastBootUpTime).LastBootUpTime.ToUniversalTime().Ticks";
        string output = BackupPlatform.Run(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            CancellationToken.None, "-NoProfile", "-NonInteractive", "-Command", query);
        return long.TryParse(output.Trim(), out long ticks) && ticks > started.UtcTicks;
    }

    public bool Staged(string hash) =>
        Directory.EnumerateFiles(Store, "oem*.inf").Any(path => Active(Path.GetFileName(path), hash));

    internal static ProcessStartInfo Command(string file)
    {
        if (!Path.IsPathFullyQualified(file) || !file.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) ||
            file.IndexOfAny(['*', '?', '"']) >= 0) throw new ArgumentException(nameof(file));
        return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"))
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            ArgumentList = { "/add-driver", file, "/install" }
        };
    }

    public static bool ValidationMode => Environment.GetCommandLineArgs().Skip(1)
        .Contains("--driver-validation", StringComparer.Ordinal);

    public int Submit(string file)
    {
        if (!ValidationMode) throw new InvalidOperationException(L.Get("Driver.Validation"));
        using var process = Process.Start(Command(file)) ?? throw new IOException("PnPUtil");
        process.WaitForExit();
        return process.ExitCode;
    }
}

public sealed class DriverRecovery(IDriverPlatform system, string directory)
{
    string Journal => Path.Combine(directory, "Drivers", "latest.json");

    public DriverReport? Last()
    {
        if (!File.Exists(Journal)) return null;
        var report = JsonSerializer.Deserialize<DriverReport>(File.ReadAllText(Journal), Storage.Json);
        if (report?.Before == null || report.Before.Concat(report.After ?? []).Any(d => d?.Info == null ||
            string.IsNullOrEmpty(d.Key) || d.Provider == null || d.Info.Inf == null) ||
            (report.Attempt != null && !Enum.IsDefined(report.Attempt.Outcome)))
            throw new InvalidDataException();
        _ = DriverChange.Compare(report);
        return report;
    }

    DriverReport Save(DriverReport report)
    {
        Storage.Write(Journal, JsonSerializer.Serialize(report, Storage.Json));
        return report;
    }

    static DriverState[] Snapshot(LocalDevice[] devices)
    {
        if (devices.Length == 0 || devices.Any(d => string.IsNullOrEmpty(d.Instance))) throw new InvalidDataException();
        return devices.Select(d => d.Snapshot()).ToArray();
    }

    public DriverReport Capture(CancellationToken token) =>
        Save(new(DateTimeOffset.Now, Snapshot(system.Scan(token))));

    public DriverReport Compare(DriverReport report, CancellationToken token)
    {
        var after = Snapshot(system.Scan(token));
        var attempt = report.Attempt;
        if (attempt != null && attempt.Outcome is not (DriverOutcome.Cancelled or DriverOutcome.Failed))
        {
            // A rescan or relaunch alone cannot clear PnPUtil's reboot requirement.
            if (attempt.Outcome != DriverOutcome.Restart || attempt.Exit != 3010 || system.RestartedSince(report.Started))
                attempt = Observe(attempt, after, false);
        }
        return Save(report with { After = after, Completed = DateTimeOffset.Now, Attempt = attempt });
    }

    static bool Equal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    static bool Physical(string hardware) => hardware.StartsWith(@"PCI\VEN_", StringComparison.OrdinalIgnoreCase) ||
        hardware.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase);

    public DriverCandidate[] Preview(string manifest, CancellationToken token)
    {
        var data = BackupFiles.Read(manifest);
        string root = Path.GetDirectoryName(manifest)!;
        var local = system.Scan(token);
        var packages = data.Drivers.Where(p => BackupFiles.IsOem(p.PublishedInf))
            .ToLookup(p => p.PublishedInf, StringComparer.OrdinalIgnoreCase);
        List<DriverCandidate> rows = [];
        foreach (var original in data.Devices.Where(d => Equal(d.Category, "Net") && Physical(d.Hardware)))
        {
            token.ThrowIfCancellationRequested();
            foreach (var file in packages[original.Inf])
            {
                var matches = local.Where(d => d.Info.Present == true && Equal(original.Hardware, d.Info.Hardware)).ToArray();
                if (matches.Length == 0)
                    rows.Add(new(root, data.Architecture, file, original.Hardware, "", original.Name, new(DriverIssue.Hardware)));
                foreach (var target in matches)
                {
                    token.ThrowIfCancellationRequested();
                    var row = new DriverCandidate(root, data.Architecture, file, original.Hardware,
                        target.Snapshot().Key, target.Info.Name, new(DriverIssue.None));
                    rows.Add(row with { Check = Validate(row, target) });
                }
            }
        }
        return rows.DistinctBy(r => (r.DeviceKey, r.Package.RelativePath, r.Hardware))
            .OrderBy(r => r.Check.Issue != DriverIssue.None).ToArray();
    }

    InfCheck Validate(DriverCandidate row, LocalDevice target)
    {
        if (!Equal(row.Architecture, RuntimeInformation.OSArchitecture.ToString())) return new(DriverIssue.Architecture);
        if (!Physical(row.Hardware) || target.Info.Present != true || target.Info.Code == 45 ||
            !Equal(row.Hardware, target.Info.Hardware) || target.Snapshot().Key != row.DeviceKey ||
            string.IsNullOrWhiteSpace(target.Instance)) return new(DriverIssue.Hardware);
        if (!Equal(target.Info.Category, "Net") && !(target.Info.Code == 28 &&
            (target.Info.Category == "" || Equal(target.Info.Category, "Unknown")))) return new(DriverIssue.Class);
        if (!BackupFiles.Verify(row.Root, row.Package)) return new(DriverIssue.Integrity);
        try
        {
            var check = system.Inspect(row.FileName, target.Instance);
            return check.Issue == DriverIssue.None && string.IsNullOrWhiteSpace(check.Signer)
                ? new(DriverIssue.Signature) : check;
        }
        catch (Exception) { return new(DriverIssue.Unreadable); }
    }

    public DriverReport Install(DriverCandidate row, bool trusted, bool confirmed, CancellationToken token)
    {
        if (!trusted || !confirmed || row.Check.Issue != DriverIssue.None)
            throw new InvalidOperationException(L.Get("Driver.Blocked"));
        token.ThrowIfCancellationRequested();
        var devices = system.Scan(token);
        var target = devices.SingleOrDefault(d => d.Snapshot().Key == row.DeviceKey);
        if (target == null || !BackupFiles.Verify(row.Root, row.Package)) throw new IOException(L.Get("Driver.Changed"));
        // Keep this exact INF open without sharing writes/deletes until PnPUtil exits.
        using var locked = File.Open(row.FileName, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (Validate(row, target) != row.Check) throw new IOException(L.Get("Driver.Changed"));
        var attempt = new DriverAttempt(row.DeviceKey, row.Package.Hash, DriverOutcome.Pending);
        token.ThrowIfCancellationRequested();
        var report = Save(new(DateTimeOffset.Now, Snapshot(devices), Attempt: attempt));
        try
        {
            int code = system.Submit(row.FileName);
            attempt = attempt with { Exit = code, Outcome = code switch
            {
                3010 => DriverOutcome.Restart,
                0 or 259 => DriverOutcome.Pending,
                _ => DriverOutcome.Failed
            } };
        }
        catch (Win32Exception ex)
        {
            attempt = attempt with { Exit = ex.NativeErrorCode,
                Outcome = ex.NativeErrorCode == 1223 ? DriverOutcome.Cancelled : DriverOutcome.Failed };
        }
        catch (Exception) { attempt = attempt with { Outcome = DriverOutcome.Failed }; }
        report = Save(report with { Attempt = attempt });
        if (attempt.Outcome == DriverOutcome.Cancelled) return report;

        DriverState[]? after = null;
        try { after = Snapshot(system.Scan(CancellationToken.None)); }
        catch (Exception) { /* Keep the pre-install inventory and allow another scan. */ }
        if (attempt.Outcome != DriverOutcome.Failed) attempt = Observe(attempt, after, true);
        return Save(report with { After = after, Completed = DateTimeOffset.Now, Attempt = attempt });
    }

    DriverAttempt Observe(DriverAttempt attempt, DriverState[]? after, bool immediately)
    {
        var info = after?.FirstOrDefault(d => d.Key == attempt.DeviceKey)?.Info;
        DriverOutcome Resolve()
        {
            if (info?.Code == 14 || immediately && attempt.Exit == 3010) return DriverOutcome.Restart;
            try
            {
                if (info?.Present == true && system.Active(info.Inf, attempt.Hash))
                    return info.Code == 0 ? DriverOutcome.Active : DriverOutcome.Unconfirmed;
                if (attempt.Exit == 259) return DriverOutcome.NotAdopted;
                if (system.Staged(attempt.Hash))
                    return info?.Present == true && info.Inf.Length != 0 ? DriverOutcome.NotAdopted : DriverOutcome.Staged;
            }
            catch (Exception) { /* A failed query is not evidence of a successful installation. */ }
            return DriverOutcome.Unconfirmed;
        }
        return attempt with { Outcome = Resolve() };
    }
}
