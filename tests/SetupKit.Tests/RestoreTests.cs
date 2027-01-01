using SetupKit.Core;
using SetupKit.Windows;
using Xunit;

namespace SetupKit.Tests;

public sealed class RestoreTests
{
    const int Absent = unchecked((int)0x8A150014);
    const int Version = unchecked((int)0x8A150017);
    static readonly InstalledApp Sample = new("Reader", "2.3", "Example.Reader", "winget");
    static readonly RestoreItem Pending = new(Sample, RestoreState.Pending);
    static readonly RestoreItem Ready = new(Sample, RestoreState.Ready);

    sealed class Fake(params int[] results) : IWinGet
    {
        public bool Available { get; init; } = true;
        public bool Online { get; init; } = true;
        public List<string[]> Calls = [];
        public int Run(string[] args, CancellationToken token)
        {
            Calls.Add(args);
            return results[Calls.Count - 1];
        }
    }

    [Theory]
    [InlineData("D03", "可选更新", "optional drivers")]
    [InlineData("D04", "双显卡", "official drivers")]
    [InlineData("A02", "软件补装", "restore apps")]
    public void SearchAcrossLanguages(string code, string zh, string en)
    {
        var topic = BackupTopic.Setup.Single(s => s.Code == code);
        Assert.True(topic.Matches(zh + " " + en.ToUpperInvariant()));
        Assert.True(topic.AfterReinstall);
        Assert.False(topic.Matches("not-a-command"));
    }

    [Fact]
    public void OptionalUpdatesFallbackIsExplicit()
    {
        var calls = new List<string>();
        SetupPlatform.Updates(false, url =>
        {
            calls.Add(url);
            if (url == SetupPlatform.Optional) throw new IOException();
        });
        Assert.Equal(["ms-settings:windowsupdate-optionalupdates", "ms-settings:windowsupdate-options"], calls);
        calls.Clear();
        SetupPlatform.Updates(true, calls.Add);
        Assert.Equal([SetupPlatform.Advanced], calls);
    }

    [Theory]
    [InlineData("LENOVO", "pcsupport.lenovo.com")]
    [InlineData("Dell Inc.", "www.dell.com")]
    [InlineData("HP", "support.hp.com")]
    [InlineData("ASUSTeK COMPUTER INC.", "www.asus.com")]
    [InlineData("Acer", "www.acer.com")]
    [InlineData("Micro-Star International", "www.msi.com")]
    [InlineData("Microsoft Corporation", "support.microsoft.com")]
    public void FixedOemLinksExcludeUserData(string maker, string host)
    {
        var pc = new ComputerInfo(maker, "Surface PRIVATE_MODEL", ["Integrated", "Discrete"]);
        Assert.Equal(2, pc.Graphics.Length);
        var url = new Uri(pc.SupportSite!);
        Assert.Equal(host, url.Host);
        Assert.Equal("https", url.Scheme);
        Assert.DoesNotContain("PRIVATE_MODEL", url.AbsoluteUri);
    }

    [Fact]
    public void UnknownBrandManualOnly()
    {
        Assert.Null(new ComputerInfo("Generic", "X", []).SupportSite);
        Assert.Throws<ArgumentException>(() => ComputerInfo.Component("https://example.com"));
        foreach (string maker in new[] { "Intel", "AMD", "NVIDIA" })
            Assert.StartsWith("https://", ComputerInfo.Component(maker));
    }

    [Fact]
    public void ReimportIsIdempotentAndPreservesSameNamePackages()
    {
        var bundle = new BackupBundle { Software = [Sample, Sample, Sample with { Id = "Another.Reader" },
            Sample with { Source = "custom" }, new("Reader", "", Portable: true)] };
        var first = AppRestore.Import(bundle);
        Assert.Equal(4, first.Length);
        Assert.Equal(first, AppRestore.Import(bundle));
        Assert.Single(first, row => row.State == RestoreState.Manual);
    }

    [Fact]
    public void ConflictingVersionsCannotInstall()
    {
        var client = new Fake();
        var rows = AppRestore.Import(new BackupBundle { Software = [Sample, Sample with { Version = "1" }] });
        Assert.All(rows, r => Assert.Equal(RestoreState.Conflict, new AppRestore(client).Install(r).State));
        Assert.Empty(client.Calls);
    }

    [Theory]
    [InlineData("--override", "winget", "1.2")]
    [InlineData("App.Reader", "--scope", "1.2")]
    [InlineData("App.Reader", "winget", "--silent")]
    [InlineData("App.Reader", "winget", "1\n2")]
    [InlineData("App.Reader", "https://example.com", "2")]
    [InlineData("A & B", "winget", "1")]
    public void InvalidInputsRemainManual(string id, string source, string version)
    {
        var client = new Fake();
        var item = new RestoreItem(new("App", version, id, source), RestoreState.Ready);
        Assert.Equal(RestoreState.Manual, new AppRestore(client).Install(item).State);
        Assert.Empty(client.Calls);
    }

    [Fact]
    public void NoWinGetOrNetwork()
    {
        var unavailable = new Fake { Available = false };
        var offline = new Fake { Online = false };
        Assert.Equal(RestoreState.MissingWinGet, new AppRestore(unavailable).Check(Pending).State);
        Assert.Equal(RestoreState.Offline, new AppRestore(offline).Check(Pending).State);
        Assert.Empty(unavailable.Calls);
        Assert.Empty(offline.Calls);
    }

    [Theory]
    [InlineData(-1, 0, 0, RestoreState.SourceError)]
    [InlineData(0, -1, 0, RestoreState.CheckFailed)]
    [InlineData(0, 0, 0, RestoreState.Installed)]
    [InlineData(0, Absent, 0, RestoreState.Ready)]
    [InlineData(0, Absent, Absent, RestoreState.Unmatched)]
    [InlineData(0, Absent, unchecked((int)0x8A150041), RestoreState.Agreement)]
    public void DiagnosePreview(int source, int list, int show, RestoreState expected)
    {
        var client = new Fake(source, list, show, Absent);
        Assert.Equal(expected, new AppRestore(client).Check(Pending).State);
        Assert.DoesNotContain(client.Calls, args => args[0] == "install");
    }

    [Fact]
    public void PreviewSharesSourceLookupButInstallRechecks()
    {
        var client = new Fake(0, Absent, 0, 0, -1);
        var restore = new AppRestore(client);
        var check = restore.BeginPreview();
        Assert.Equal(RestoreState.Ready, check(Pending, default).State);
        Assert.Equal(RestoreState.Installed, check(new(Sample with { Id = "Another.Reader" }, RestoreState.Pending), default).State);
        Assert.Single(client.Calls, args => args[0] == "source");
        Assert.Equal(RestoreState.SourceError, restore.Install(Ready).State);
        Assert.DoesNotContain(client.Calls, args => args[0] == "install");
    }

    [Fact]
    public void NoVersionSubstitution()
    {
        var client = new Fake(0, Absent, Version, 0);
        Assert.Equal(RestoreState.VersionMissing, new AppRestore(client).Install(Ready).State);
        Assert.DoesNotContain(client.Calls, args => args[0] == "install");
    }

    [Fact]
    public void SkipIfInstalledSincePreview()
    {
        var client = new Fake(0, 0);
        Assert.Equal(RestoreState.Installed, new AppRestore(client).Install(Ready).State);
        Assert.Equal(2, client.Calls.Count);
    }

    [Fact]
    public void ExactInstallAndVerifyThenSkip()
    {
        var client = new Fake(0, Absent, 0, 0, 0);
        var engine = new AppRestore(client);
        var result = engine.Install(Ready);
        Assert.Equal(RestoreState.Restored, result.State);
        Assert.Equal(["install", "--id", Sample.Id, "--exact", "--source", Sample.Source, "--disable-interactivity",
            "--version", Sample.Version, "--no-upgrade"], client.Calls[3]);
        Assert.Equal("list", client.Calls.Last()[0]);
        Assert.Equal(result, engine.Install(result));
        Assert.Equal(5, client.Calls.Count);
    }

    [Fact]
    public void FailedRowCanRetryWithoutAcceptingAgreements()
    {
        var client = new Fake(0, Absent, 0, -1, Absent, 0, Absent, 0, 0, 0);
        var engine = new AppRestore(client);
        var result = engine.Install(Ready);
        Assert.True(result.Retryable);
        Assert.Equal(RestoreState.Restored, engine.Install(result).State);
        Assert.DoesNotContain(client.Calls.SelectMany(c => c), arg => arg.StartsWith("--accept"));
    }

    [Fact]
    public void ZeroExitCodeAloneDoesNotMeanInstalled()
    {
        var client = new Fake(0, Absent, 0, 0, Absent);
        Assert.Equal(RestoreState.Unverified, new AppRestore(client).Install(Ready).State);
    }

    [Fact]
    public void StopBeforeLaunch()
    {
        var client = new Fake();
        Assert.Throws<OperationCanceledException>(() => new AppRestore(client).Install(Ready, new(true)));
        Assert.Empty(client.Calls);
    }
}
