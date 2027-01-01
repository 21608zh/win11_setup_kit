using SetupKit.Core;
using SetupKit.Windows;
using Xunit;

namespace SetupKit.Tests;

public sealed class VersionEightTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("SetupKit-Lists-").FullName;
    public void Dispose() => Directory.Delete(root, true);
    static readonly InstalledApp Sample = new("Example", "1.1", "Example.Player", "winget");

    [Theory]
    [InlineData("A03", "软件组合 merge")]
    [InlineData("A03", "版本冲突 developer")]
    [InlineData("A04", "运行库 x64")]
    [InlineData("A04", "依赖 VCRUNTIME140")]
    public void SetupTopicsMatchMixedQueries(string code, string terms)
    {
        var topic = BackupTopic.Setup.Single(t => t.Code == code);
        Assert.True(topic.AfterReinstall);
        Assert.True(topic.Matches(terms));
    }

    [Fact]
    public void ListsPersistAndCompareBySourceAndId()
    {
        var file = Path.Combine(root, "gaming.json");
        SoftwareList.Create([Sample, Sample, Sample with { Source = "local" }]).Save(file);
        var gaming = SoftwareList.Read(file);
        Assert.Equal(2, gaming.Packages.Length);
        var diff = PackageDifference.Compare(new Dictionary<SoftwareGroup, SoftwareList>
        {
            [SoftwareGroup.Gaming] = gaming,
            [SoftwareGroup.Office] = SoftwareList.Create([Sample with { Source = "WinGet", Id = "EXAMPLE.Player" }]),
            [SoftwareGroup.Development] = SoftwareList.Create([Sample, Sample with { Id = "Vendor.Other" }])
        });
        Assert.Equal(3, diff.Length);
        Assert.Single(diff, d => d.Selected!.Groups.Length == 3);
        var merged = PackageDifference.Merge(diff);
        Assert.Equal(3, merged.Packages.Length);
        Assert.All(AppRestore.Import(new() { Software = merged.Packages }), row => Assert.Equal(RestoreState.Pending, row.State));
    }

    sealed class Fake : IWinGet
    {
        public bool Available => true;
        public bool Online => true;
        public readonly List<string[]> Installs = [];
        public int Run(string[] args, CancellationToken token)
        {
            if (args[0] == "install") Installs.Add(args);
            return args[0] == "list" && Installs.Count == 0 ? unchecked((int)0x8A150014) : 0;
        }
    }

    [Fact]
    public void MergeRequiresAnExplicitVersionAndPreparesOnlyOneInstall()
    {
        var diff = PackageDifference.Compare(new Dictionary<SoftwareGroup, SoftwareList>
        {
            [SoftwareGroup.Gaming] = SoftwareList.Create([Sample]),
            [SoftwareGroup.Office] = SoftwareList.Create([Sample with { Version = "" }]),
            [SoftwareGroup.Development] = SoftwareList.Create([Sample with { Version = "2" }])
        });
        var row = Assert.Single(diff);
        Assert.True(row.Conflict);
        Assert.Null(row.Selected);
        Assert.Throws<InvalidOperationException>(() => PackageDifference.Merge(diff));
        row.Selected = new(Sample with { Version = "3" }, []);
        Assert.Throws<InvalidOperationException>(() => PackageDifference.Merge(diff));
        row.Selected = row.Versions.Single(v => v.App.Version == "2");
        var selected = PackageDifference.Merge(diff);
        var preview = Assert.Single(AppRestore.Import(new() { Software = selected.Packages }));
        var fake = new Fake();
        var client = new AppRestore(fake);
        var ready = client.Check(preview);
        Assert.Empty(fake.Installs);
        Assert.Equal(RestoreState.Restored, client.Install(ready).State);
        var install = Assert.Single(fake.Installs);
        Assert.Equal("2", install[Array.IndexOf(install, "--version") + 1]);
    }

    [Theory]
    [InlineData("""{"schema":1,"packages":[],"run":"not allowed"}""")]
    [InlineData("""{"schema":2,"packages":[]}""")]
    [InlineData("""{"schema":1,"packages":[null]}""")]
    [InlineData("""{"schema":1,"packages":[{"name":"X","id":"X","source":"winget","version":"","script":"x"}]}""")]
    [InlineData("""{"schema":1,"packages":[{"name":"X","id":"--extra","source":"winget","version":""}]}""")]
    [InlineData("""{"schema":1,"packages":[{"name":"X","id":"X","source":"winget","version":"1","version":"2"}]}""")]
    public void InvalidExternalDataIsRejected(string json)
    {
        var file = Path.Combine(root, "apps.json");
        File.WriteAllText(file, json);
        Assert.ThrowsAny<Exception>(() => SoftwareList.Read(file));
    }

    [Fact]
    public void InvalidAndManualPackagesAreExcluded()
    {
        Assert.False(SoftwareList.Supported(new("Manual", "")));
        Assert.False(SoftwareList.Supported(Sample with { Portable = true }));
        Assert.False(SoftwareList.Supported(Sample with { Source = "https://example.org/" }));
        Assert.False(SoftwareList.Supported(Sample with { Version = "--latest" }));
        Assert.Throws<InvalidDataException>(() => SoftwareList.Create(Enumerable.Repeat(Sample, 2001)));
    }

    [Theory]
    [InlineData(0x14c, 0x10b, false, AppCpu.X86)]
    [InlineData(0x8664, 0x20b, false, AppCpu.X64)]
    [InlineData(0xaa64, 0x20b, false, AppCpu.Unknown)]
    [InlineData(0x14c, 0x10b, true, AppCpu.Unknown)]
    [InlineData(0x8664, 0x10b, false, AppCpu.Unknown)]
    public void CheckApplicationHeadersWithoutExecuting(int machine, int magic, bool managed, AppCpu expected)
    {
        using var file = new MemoryStream(new byte[512]);
        using var writer = new BinaryWriter(file);
        writer.Write((ushort)0x5a4d);
        file.Position = 60;
        writer.Write(64);
        writer.Write(0x4550);
        writer.Write((ushort)machine);
        file.Position = 84;
        writer.Write((ushort)240);
        writer.Write((ushort)2);
        writer.Write((ushort)magic);
        file.Position = 88 + 92;
        writer.Write(16);
        file.Position = 88 + 96 + 14 * 8;
        writer.Write(managed ? 123 : 0);
        file.Position = 0;
        Assert.Equal(expected, VisualCpp.Architecture(file));
        file.Position = 60;
        writer.Write(int.MaxValue);
        file.Position = 0;
        Assert.Equal(AppCpu.Unknown, VisualCpp.Architecture(file));
    }

    [Fact]
    public void RuntimeViewsAndOfficialLinks()
    {
        Assert.Equal(RuntimeState.Unknown, VisualCpp.Combine([new(RuntimeState.Unknown), new(RuntimeState.NotDetected)]).State);
        Assert.Equal("14.41", VisualCpp.Combine([new(RuntimeState.Detected, "14.9"), new(RuntimeState.Detected, "14.41"),
            new(RuntimeState.Unknown)]).Version);
        Assert.Equal("https://aka.ms/vc14/vc_redist.x86.exe", VisualCpp.Download(AppCpu.X86));
        Assert.Equal("https://aka.ms/vc14/vc_redist.x64.exe", VisualCpp.Download(AppCpu.X64));
        Assert.Throws<ArgumentOutOfRangeException>(() => VisualCpp.Download(AppCpu.Unknown));
    }

    [Fact]
    public void GameRecordsPreserveOtherSettingsAndFlagMissingFiles()
    {
        string path = Path.Combine(root, "game.exe");
        File.WriteAllText(path, "simulated");
        var library = new GameLibrary(root);
        var game = new GameProfile(path, GraphicsChoice.Performance);
        library.Save(game);
        library.Save(game with { Windowed = WindowChoice.Exclude, Before = "75", After = "80" });
        string moved = Path.Combine(root, "moved.exe");
        File.Move(path, moved);
        var original = Assert.Single(library.Read());
        Assert.False(original.Exists);
        Assert.Throws<FileNotFoundException>(() => library.Save(original));
        library.Save(original with { File = moved }, path);
        var saved = Assert.Single(library.Read());
        Assert.Equal("75", saved.Before);
        Assert.Equal("80", saved.After);
        Assert.Equal(GraphicsChoice.Performance, saved.Gpu);
        Assert.Equal(WindowChoice.Exclude, saved.Windowed);
        Assert.False(GameProfile.LocalExe(@"\\host\path\game.exe"));
        Assert.False(GameProfile.LocalExe(@"C:\games\run.cmd"));
        Assert.True(saved.Exists);
    }

    [Fact]
    public void ScreenCountGpuCountAndVersionAffectGuidance()
    {
        var entry = Catalog.Find(Guide.RememberWindows)!;
        Assert.Equal(L.Get("Game.OneScreen"), new GuideContext(26100, DisplayCount: 1).Advice(entry, ""));
        Assert.Equal(L.Format("Game.Screens", 2), new GuideContext(26100, DisplayCount: 2).Advice(entry, ""));
        Assert.Equal(L.Get("Guide.OldGraphics"), new GuideContext(22000).Advice(Catalog.Find(Guide.Windowed)!, ""));
        Assert.Equal(L.Get("Game.Unknown"), GameProfile.GpuAdvice(null));
        Assert.Equal(L.Get("Game.Single"), GameProfile.GpuAdvice(1));
        Assert.Equal(L.Format("Game.Multiple", 2), GameProfile.GpuAdvice(2));
    }
}
