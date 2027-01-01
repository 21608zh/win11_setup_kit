using System.ComponentModel;
using SetupKit.Core;
using SetupKit.Windows;
using Xunit;

namespace SetupKit.Tests;

public sealed class DriverRecoveryTests : IDisposable
{
    const string Id = @"PCI\VEN_1234&DEV_5678";
    const string Relative = "Drivers/Network/adapter.inf";
    readonly string root = Directory.CreateTempSubdirectory("DriverRecovery-").FullName;
    readonly DriverRecovery service;
    readonly Fake platform = new();
    readonly string file, manifest;
    readonly BackupBundle backup;
    static DeviceInfo Adapter => new("Wi-Fi", "Net", Id, 0, true, "1", "oem1.inf");
    static LocalDevice Local => new(@"PCI\Sample\PrivateSerial", "Vendor", Adapter);

    sealed class Fake : IDriverPlatform
    {
        public LocalDevice Device = Local;
        public InfCheck Check = new(DriverIssue.None, "Signer", "Vendor", "2");
        public bool ActiveNow, StagedNow, Cancel, ReadError;
        public bool Rebooted;
        public bool RestartedSince(DateTimeOffset started) => Rebooted;
        public int Exit;
        public Action? AfterSubmit;
        public List<string> Submitted = [];
        public LocalDevice[] Scan(CancellationToken token) => ReadError ? throw new IOException() : [Device];
        public InfCheck Inspect(string file, string instance) => Check;
        public bool Active(string published, string hash) => ActiveNow;
        public bool Staged(string hash) => StagedNow;
        public int Submit(string path)
        {
            if (Cancel) throw new Win32Exception(1223);
            Submitted.Add(path);
            AfterSubmit?.Invoke();
            return Exit;
        }
    }

    public DriverRecoveryTests()
    {
        service = new(platform, root);
        file = Path.Combine(root, Relative);
        manifest = Path.Combine(root, BackupFiles.Manifest);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "[Version]");
        backup = new BackupBundle
        {
            Devices = [Adapter],
            Drivers = [new(Relative, BackupFiles.Hash(file), "oem1.inf", "2")]
        };
        BackupFiles.Save(root, backup);
    }

    public void Dispose() => Directory.Delete(root, true);

    DriverCandidate Candidate() => Assert.Single(service.Preview(manifest, default));
    DriverReport Install() => service.Install(Candidate(), true, true, default);

    [Theory]
    [InlineData("B03", "系统保护", "restore point")]
    [InlineData("D06", "驱动回退", "rollback")]
    [InlineData("D05", "网卡没驱动", "missing Wi-Fi driver")]
    public void MixedLanguageSearch(string code, string zh, string en)
    {
        var card = BackupTopic.Drivers.Single(t => t.Code == code);
        Assert.True(card.Matches(zh + " " + en.ToUpperInvariant()));
        Assert.True(card.DriverPage);
    }

    [Fact]
    public void CompareAcrossRestartAndKeepSerialLocal()
    {
        var original = service.Capture(default);
        Assert.Null(original.After);
        platform.Device = Local with { Provider = "Other", Info = Adapter with { Code = 10, Version = "2" } };
        var restarted = new DriverRecovery(platform, root);
        var updated = restarted.Compare(restarted.Last()!, default);
        var change = Assert.Single(DriverChange.Compare(updated));
        Assert.True(change.Changed);
        Assert.Equal("Vendor", change.Before!.Provider);
        Assert.Equal("Other", change.After!.Provider);
        Assert.Equal(10, change.After.Info.Code);
        Assert.Equal("2", change.After.Info.Version);
        Assert.DoesNotContain("PrivateSerial", File.ReadAllText(Path.Combine(root, "Drivers", "latest.json")));
    }

    [Fact]
    public void SameHardwareDifferentInstanceDoesNotConflateAdapters()
    {
        var original = service.Capture(default);
        platform.Device = Local with { Instance = "different" };
        var changed = DriverChange.Compare(service.Compare(original, default));
        Assert.Equal(2, changed.Length);
        Assert.All(changed, item => Assert.True(item.Changed));
    }

    [Theory]
    [InlineData("Firmware")]
    [InlineData("BIOS")]
    [InlineData("SCSIAdapter")]
    [InlineData("HDC")]
    [InlineData("Display")]
    [InlineData("Bluetooth")]
    public void NonNetworkPackagesExcluded(string kind)
    {
        BackupFiles.Save(root, backup with { Devices = [Adapter with { Category = kind }] });
        Assert.Empty(service.Preview(manifest, default));
    }

    [Theory]
    [InlineData("Firmware", 28)]
    [InlineData("SCSIAdapter", 0)]
    [InlineData("Unknown", 0)]
    public void ExplicitNonNetworkDeviceBlocked(string kind, int code)
    {
        platform.Device = Local with { Info = Adapter with { Category = kind, Code = code } };
        Assert.Equal(DriverIssue.Class, Candidate().Check.Issue);
    }

    [Fact]
    public void UnclassifiedDeviceWithCode28RequiresCompatibleSignedNetworkInf()
    {
        platform.Device = Local with { Info = Adapter with { Category = "", Code = 28, Inf = "" } };
        Assert.Equal(DriverIssue.None, Candidate().Check.Issue);
        platform.Check = new(DriverIssue.Signature);
        Assert.Equal(DriverIssue.Signature, Candidate().Check.Issue);
    }

    [Fact]
    public void WrongArchitectureHardwareAndMissingFile()
    {
        BackupFiles.Save(root, backup with { Architecture = "other" });
        Assert.Equal(DriverIssue.Architecture, Candidate().Check.Issue);
        BackupFiles.Save(root, backup);
        platform.Device = Local with { Info = Adapter with { Hardware = @"USB\VID_FFFF" } };
        Assert.Equal(DriverIssue.Hardware, Candidate().Check.Issue);
        platform.Device = Local with { Info = Adapter with { Present = false } };
        Assert.Equal(DriverIssue.Hardware, Candidate().Check.Issue);
        platform.Device = Local;
        File.Delete(file);
        Assert.Equal(DriverIssue.Integrity, Candidate().Check.Issue);
        Assert.Empty(platform.Submitted);
    }

    [Theory]
    [InlineData(DriverIssue.Signature)]
    [InlineData(DriverIssue.Incompatible)]
    [InlineData(DriverIssue.Unreadable)]
    [InlineData(DriverIssue.Class)]
    public void BlockRejectedCandidate(DriverIssue reason)
    {
        platform.Check = new(reason);
        Assert.Throws<InvalidOperationException>(() => Install());
        Assert.Empty(platform.Submitted);
    }

    [Fact]
    public void EnforceTrustConfirmationAndFreshChecks()
    {
        var row = Candidate();
        Assert.Throws<InvalidOperationException>(() => service.Install(row, false, true, default));
        Assert.Throws<InvalidOperationException>(() => service.Install(row, true, false, default));
        platform.Check = new(DriverIssue.Signature);
        Assert.Throws<IOException>(() => service.Install(row, true, true, default));
        platform.Check = row.Check;
        File.AppendAllText(file, "change");
        Assert.Throws<IOException>(() => service.Install(row, true, true, default));
        Assert.Empty(platform.Submitted);
    }

    [Fact]
    public void CancellingElevationNeverReportsSuccess()
    {
        platform.Cancel = true;
        Assert.Equal(DriverOutcome.Cancelled, Install().Attempt!.Outcome);
        Assert.Empty(platform.Submitted);
        Assert.Equal(1223, service.Last()!.Attempt!.Exit);
    }

    [Theory]
    [InlineData(3010, true, false, DriverOutcome.Restart)]
    [InlineData(259, false, false, DriverOutcome.NotAdopted)]
    [InlineData(0, true, true, DriverOutcome.Active)]
    [InlineData(0, false, true, DriverOutcome.NotAdopted)]
    [InlineData(0, false, false, DriverOutcome.Unconfirmed)]
    [InlineData(5, false, false, DriverOutcome.Failed)]
    public void RequireIndependentEvidence(int exit, bool active, bool staged, DriverOutcome outcome)
    {
        platform.Exit = exit;
        platform.ActiveNow = active;
        platform.StagedNow = staged;
        Assert.Equal(outcome, Install().Attempt!.Outcome);
        Assert.Equal(Path.GetFullPath(file), Assert.Single(platform.Submitted));
        Assert.NotNull(service.Last()!.After);
    }

    [Fact]
    public void MissingBindingOnlyReportsStaged()
    {
        platform.StagedNow = true;
        platform.AfterSubmit = () => platform.Device = Local with { Info = Adapter with { Code = 28, Inf = "" } };
        Assert.Equal(DriverOutcome.Staged, Install().Attempt!.Outcome);
    }

    [Fact]
    public void RestartAndRescan()
    {
        platform.Exit = 3010;
        Assert.Equal(DriverOutcome.Restart, Install().Attempt!.Outcome);
        platform.ActiveNow = true;
        var restarted = new DriverRecovery(platform, root);
        Assert.Equal(DriverOutcome.Restart, restarted.Compare(restarted.Last()!, default).Attempt!.Outcome);
        platform.Rebooted = true;
        Assert.Equal(DriverOutcome.Active, restarted.Compare(restarted.Last()!, default).Attempt!.Outcome);
    }

    [Fact]
    public void RejectChangedDeviceBetweenPreviewAndSubmission()
    {
        var selected = Candidate();
        platform.Device = Local with { Instance = "another USB port" };
        Assert.Throws<IOException>(() => service.Install(selected, true, true, default));
        Assert.Empty(platform.Submitted);
    }

    [Fact]
    public void InstallationChecksDeviceProblemEvenWhenPackageMatches()
    {
        platform.ActiveNow = true;
        platform.AfterSubmit = () => platform.Device = Local with { Info = Adapter with { Code = 10 } };
        Assert.Equal(DriverOutcome.Unconfirmed, Install().Attempt!.Outcome);
    }

    [Fact]
    public void PostScanFailureKeepsSnapshot()
    {
        platform.AfterSubmit = () => platform.ReadError = true;
        var result = Install();
        Assert.Equal(DriverOutcome.Unconfirmed, result.Attempt!.Outcome);
        Assert.Null(result.After);
        Assert.Single(service.Last()!.Before);
    }

    [Fact]
    public void OneInfNoWildcardNoForcedInstallOrRestart()
    {
        var command = WindowsDrivers.Command(file);
        Assert.Equal("runas", command.Verb);
        Assert.Equal(["/add-driver", file, "/install"], command.ArgumentList);
        Assert.Throws<ArgumentException>(() => WindowsDrivers.Command(@"D:\Drivers\*.inf"));
        Assert.False(WindowsDrivers.ValidationMode);
    }
}
