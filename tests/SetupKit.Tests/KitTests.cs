using SetupKit.Core;
using Xunit;

namespace SetupKit.Tests;

public sealed class ConfigurationTests
{
    [Fact]
    public void RoundTrip()
    {
        var p = new Profile();
        p.Set(Catalog.Mouse, "off");
        p.Set(Catalog.AC, "bestPerformance");
        p.Checklist.Add("widgets.hideTaskbarEntry");
        p.FolderHints.Add("Downloads", @"D:\UserData\Downloads");
        var copy = Profile.Parse(p.Export(), out var skipped);
        Assert.Empty(skipped);
        Assert.Equal("off", copy.Target(Catalog.Mouse));
        Assert.Equal("bestPerformance", copy.Target(Catalog.AC));
        Assert.Contains(Catalog.Folders, copy.Checklist);
        Assert.Equal(@"D:\UserData\Downloads", copy.FolderHints["Downloads"]);
    }
    [Theory]
    [InlineData("""{"schemaVersion":1,"preferences":{"power.acMode":"run"}}""")]
    [InlineData("""{"schemaVersion":1,"preferences":{"mouse.enhancePointerPrecision":"false"}}""")]
    [InlineData("""{"schemaVersion":1,"preferences":{"power.acMode":"balanced","power.acMode":"balanced"}}""")]
    [InlineData("""{"schemaVersion":1,"checklist":["gaming.mode","gaming.mode"]}""")]
    [InlineData("""{"schemaVersion":1,"command":"run"}""")]
    [InlineData("""{"schemaVersion":2}""")]
    [InlineData("""{"schemaVersion":1,"folderHints":{"Downloads":null}}""")]
    public void InvalidProfilesAreRejected(string text) => Assert.ThrowsAny<Exception>(() => Profile.Parse(text, out _));

    [Fact]
    public void SkipUnknown()
    {
        var p = Profile.Parse("""{"schemaVersion":1,"preferences":{"arbitrary":1},"checklist":["unknown","gaming.mode"]}""", out var skipped);
        Assert.Equal(2, skipped.Count);
        Assert.Empty(p.Preferences);
        Assert.Equal("gaming.mode", Assert.Single(p.Checklist));
    }

    [Theory]
    [InlineData("MOUSE acceleration", Catalog.Mouse)]
    [InlineData("pointer 鼠标", Catalog.Mouse)]
    [InlineData("plugged in", Catalog.AC)]
    [InlineData("battery", Catalog.DC)]
    [InlineData("start recommendations", "start.reviewRecommendations")]
    [InlineData("taskbar widgets", "widgets.hideTaskbarEntry")]
    [InlineData("Windows Tips", "notifications.reviewWindowsTips")]
    [InlineData("notifications app", "notifications.apps")]
    [InlineData("downloads", Catalog.Folders)]
    [InlineData("game  mode", "gaming.mode")]
    [InlineData("startup apps", "apps.startup")]
    public void SearchBothLanguages(string query, string id) =>
        Assert.True(Catalog.Find(id)!.Matches(query));

    [Fact]
    public void CatalogIsConsistent()
    {
        Assert.Equal(46, Catalog.All.Select(e => e.Id).Distinct().Count());
        Assert.Equal(7, Catalog.All.Count(e => e.Automatic));
        Assert.True(Catalog.Find(Catalog.Mouse)!.Matches("鼠标加速"));
        Assert.True(Catalog.Find(Catalog.Folders)!.Matches("D盘"));
        Assert.All(Catalog.All.SelectMany(e => e.Options), k => Assert.False(string.IsNullOrWhiteSpace(L.Get(k))));
    }
}

public sealed class EngineTests : IDisposable
{
    readonly string directory = Directory.CreateTempSubdirectory("SetupKitTests-").FullName;
    readonly Fake api = new();
    readonly Engine engine;
    readonly Change change = new(Catalog.Mouse, new("on", 6, 10, 2), new("off", 6, 10, 0));
    public EngineTests() { engine = new(api, directory); }
    sealed class Fake : ISettings
    {
        public Value Current = new("on", 6, 10, 2);
        public bool Block, ReadError, Interrupt;
        public int Writes;
        public Value Read(string id) => ReadError ? throw new IOException("unavailable") : Current;
        public void Write(string id, Value value)
        {
            Writes++;
            if (Block) throw new UnauthorizedAccessException("blocked");
            Current = value;
            if (Interrupt) ReadError = true;
        }
    }

    [Fact]
    public void SavesThenRevertsExactThresholds()
    {
        Assert.Equal(change.After, change.Before.WithMode(Catalog.Mouse, "off"));
        var entry = engine.Apply(change, Guid.NewGuid());
        Assert.Equal(Status.Applied, entry.Status);
        Assert.Equal(change.After, api.Current);
        var reopened = new Engine(api, directory);
        Assert.Equal(entry, Assert.Single(reopened.History()));
        Assert.Equal(Status.Restored, reopened.Undo(entry).Status);
        Assert.Equal(change.Before, api.Current);
        Assert.Equal(Status.Restored, Assert.Single(engine.History()).Status);
    }

    [Fact]
    public void RejectChangedPreview()
    {
        api.Current = new("on", 4, 8, 1);
        Assert.Throws<InvalidOperationException>(() => engine.Apply(change, Guid.NewGuid()));
        Assert.Equal(0, api.Writes);
    }
    [Fact]
    public void NeverOverwritesLaterChanges()
    {
        var entry = engine.Apply(change, Guid.NewGuid());
        api.Current = new("on", 4, 8, 1);
        Assert.Throws<InvalidOperationException>(() => engine.Undo(entry));
        Assert.Equal(1, api.Writes);
    }
    [Fact]
    public void WriteDeniedIsVisible()
    {
        api.Block = true;
        var record = engine.Apply(change, Guid.NewGuid());
        Assert.Equal(Status.Failed, record.Status);
        Assert.Equal("blocked", record.Message);
    }
    [Fact]
    public void InterruptedWriteRecoveredWithoutReapplying()
    {
        api.Interrupt = true;
        Assert.Equal(Status.Pending, engine.Apply(change, Guid.NewGuid()).Status);
        api.ReadError = false;
        var reopened = new Engine(api, directory);
        Assert.Equal(Status.Applied, reopened.Verify(Assert.Single(reopened.History())).Status);
        Assert.Equal(1, api.Writes);
    }
    [Fact]
    public void NoSnapshotMeansNoWrite()
    {
        var path = Path.Combine(directory, "file");
        File.WriteAllText(path, "blocked");
        Assert.ThrowsAny<IOException>(() => new Engine(api, path).Apply(change, Guid.NewGuid()));
        Assert.Equal(0, api.Writes);
    }
    [Fact]
    public void BadHistorySkipped()
    {
        File.WriteAllText(Path.Combine(directory, "broken.json"), "{");
        Assert.Empty(engine.History());
        Assert.Equal(1, engine.InvalidRecords);
    }
    [Fact]
    public void SameTargetDoesNotWrite()
    {
        Assert.Throws<InvalidOperationException>(() => engine.Apply(change with { After = change.Before }, Guid.NewGuid()));
        Assert.Equal(0, api.Writes);
    }
    public void Dispose() => Directory.Delete(directory, true);
}
