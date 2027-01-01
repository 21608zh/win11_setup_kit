using SetupKit.Core;
using SetupKit.Windows;
using Xunit;

namespace SetupKit.Tests;

public sealed class FeatureTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("SetupKitFeatures-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    [Theory]
    [InlineData(Catalog.Warning, "系统警告提示音", "Windows warning sound")]
    [InlineData(Catalog.Uac, "管理员", "uac sound")]
    [InlineData(Catalog.Extensions, "后缀名", "file EXTENSIONS")]
    [InlineData(Catalog.Hidden, "隐藏项目", "hidden files")]
    [InlineData(Catalog.DefaultApps, "默认应用", "default apps")]
    [InlineData(Catalog.Refresh, "高刷", "refresh rate")]
    [InlineData(Catalog.Captures, "游戏录制", "Game DVR")]
    [InlineData(Catalog.StorageSense, "存储感知", "Storage Sense")]
    public void BilingualSearch(string id, string zh, string en)
    {
        var item = Catalog.Find(id)!;
        Assert.True(item.Matches(zh));
        Assert.True(item.Matches(en));
        Assert.True(item.Matches(zh + " " + en));
    }

    [Theory]
    [InlineData(Catalog.Warning, "SystemExclamation")]
    [InlineData(Catalog.Uac, "WindowsUAC")]
    public void OnlySelectedEventChangesAndUndoRestoresCustomMapping(string id, string name)
    {
        var store = new Sounds();
        var original = store.Map[name];
        var api = new WindowsSettings(store);
        var engine = new Engine(api, root);
        var before = api.Read(id);
        Assert.Equal("on", before.Mode);
        var after = before.WithMode(id, "off");
        var record = engine.Apply(new(id, before, after), Guid.NewGuid());
        Assert.Equal(Status.Applied, record.Status);
        Assert.Equal("", store.Map[name].Path);
        Assert.Equal(name, Assert.Single(store.Writes));
        var reopened = new Engine(api, root);
        Assert.Equal(Status.Restored, reopened.Undo(Assert.Single(reopened.History())).Status);
        Assert.Equal(original, store.Map[name]);
        Assert.All(store.Writes, n => Assert.Equal(name, n));
    }

    [Fact]
    public void EnablingUsesEventDefaultAndSchemeChangePreventsUndo()
    {
        var store = new Sounds();
        var api = new WindowsSettings(store);
        const string key = "SystemExclamation";
        store.Map[key] = store.Map[key] with { Path = "" };
        var engine = new Engine(api, root);
        var original = api.Read(Catalog.Warning);
        var record = engine.Apply(new(Catalog.Warning, original, original.WithMode(Catalog.Warning, "on")), Guid.NewGuid());
        Assert.Equal(store.Map[key].DefaultPath, store.Map[key].Path);
        store.Map[key] = store.Map[key] with { Scheme = "different" };
        Assert.Throws<InvalidOperationException>(() => engine.Undo(record));
        Assert.Single(store.Writes);
    }

    [Fact]
    public void SoundPreviewWithAnInjectedPathIsRejected()
    {
        var store = new Sounds();
        var api = new WindowsSettings(store);
        var engine = new Engine(api, root);
        var before = api.Read(Catalog.Warning).WithMode(Catalog.Warning, "off");
        var after = new Value("on", Sound: before.Sound! with { Path = @"C:\bad.wav" });
        Assert.Throws<InvalidOperationException>(() => engine.Apply(new(Catalog.Warning, before, after), Guid.NewGuid()));
        Assert.Empty(store.Writes);
    }

    [Fact]
    public void ToggleProfilesKeepOnlyBooleans()
    {
        var profile = new Profile();
        foreach (string id in new[] { Catalog.Extensions, Catalog.Hidden, Catalog.Warning, Catalog.Uac })
            profile.Set(id, "off");
        var reopened = Profile.Parse(profile.Export(), out var skipped);
        Assert.Empty(skipped);
        Assert.All(reopened.Preferences.Values, value => Assert.False(Assert.IsType<bool>(value)));
        Assert.ThrowsAny<Exception>(() => Profile.Parse("""{"schemaVersion":1,"preferences":{"sound.warning":"C:/bad.wav"}}""", out _));
        Assert.ThrowsAny<Exception>(() => Profile.Parse("""{"schemaVersion":1,"preferences":{"explorer.hidden":2}}""", out _));
    }

    [Theory]
    [InlineData(Catalog.Extensions)]
    [InlineData(Catalog.Hidden)]
    public void ExplorerToggleDoesNotCarryMouseData(string id)
    {
        var api = new Explorer(id);
        var original = api.Read(id);
        var engine = new Engine(api, root);
        var record = engine.Apply(new(id, original, original.WithMode(id, "on")), Guid.NewGuid());
        Assert.Equal(new Value("on"), api.Read(id));
        Assert.Equal(Status.Restored, engine.Undo(record).Status);
        Assert.Equal(original, api.Read(id));
    }

    [Theory]
    [InlineData(Scene.Everyday)]
    [InlineData(Scene.Gaming)]
    [InlineData(Scene.Quiet)]
    [InlineData(Scene.Laptop)]
    public void EditSaveReopenReset(Scene scene)
    {
        var library = new PresetLibrary(root);
        var preset = library.Load(scene);
        var original = preset.Profile.Export();
        Profile.Parse(original, out var unknown);
        Assert.Empty(unknown);
        Assert.False(preset.Custom);
        preset.Profile.Set(Catalog.Hidden, "on");
        Assert.Equal(original, library.Load(scene).Profile.Export());
        library.Save(scene, preset.Profile);
        var copy = new PresetLibrary(root).Load(scene);
        Assert.True(copy.Custom);
        Assert.Equal("on", copy.Profile.Target(Catalog.Hidden));
        Assert.True(copy.Matches("hidden files"));
        library.Reset(scene);
        Assert.Equal(original, library.Load(scene).Profile.Export());
    }

    [Fact]
    public void CorruptedPresetFallsBackToBuiltIn()
    {
        File.WriteAllText(Path.Combine(root, "Quiet.json"), "broken");
        var copy = new PresetLibrary(root).Load(Scene.Quiet);
        Assert.True(copy.Invalid);
        Assert.Equal("off", copy.Profile.Target(Catalog.Warning));
        Assert.Equal("off", copy.Profile.Target(Catalog.Uac));
        Assert.True(copy.Matches("Quiet workspace"));
        Assert.True(copy.Matches("安静办公"));
    }

    [Theory]
    [InlineData(Catalog.DefaultApps, "ms-settings:defaultapps")]
    [InlineData(Catalog.Refresh, "ms-settings:display-advanced")]
    [InlineData(Catalog.Captures, "ms-settings:gaming-gamedvr")]
    [InlineData(Catalog.StorageSense, "ms-settings:storagesense")]
    public void SystemLinksAreBuiltInOnly(string id, string expected)
    {
        var entry = Catalog.Find(id)!;
        Assert.False(entry.Automatic);
        Assert.Equal(expected, WindowsSettings.PageCommand(entry).FileName);
        Assert.Throws<ArgumentException>(() => WindowsSettings.PageCommand(entry with { Page = "other" }));
    }

    [Fact]
    public void LegacyProfileWorksWithAdditionalToggles()
    {
        var p = Profile.Parse("""{"schemaVersion":1,"preferences":{"power.acMode":"balanced","mouse.enhancePointerPrecision":false},"checklist":["gaming.mode"]}""", out var unknown);
        Assert.Empty(unknown);
        p.Set(Catalog.Warning, "off");
        var q = Profile.Parse(p.Export(), out _);
        Assert.Equal("off", q.Target(Catalog.Mouse));
        Assert.Equal("off", q.Target(Catalog.Warning));
        Assert.Equal("balanced", q.Target(Catalog.AC));
        Assert.Contains("gaming.mode", q.Checklist);
    }

    [Fact]
    public void SavingToOneSlotDoesNotChangeAnother()
    {
        var presets = new PresetLibrary(root);
        var custom = presets.Load(Scene.Gaming).Profile;
        custom.Set(Catalog.Warning, "off");
        presets.Save(Scene.Laptop, custom);
        Assert.True(presets.Load(Scene.Laptop).Custom);
        Assert.False(presets.Load(Scene.Gaming).Custom);
        Assert.Null(presets.Load(Scene.Gaming).Profile.Target(Catalog.Warning));
        Assert.Throws<InvalidOperationException>(() => presets.Save(Scene.Laptop, new Profile()));
        Assert.True(presets.Load(Scene.Laptop).Custom);
    }

    [Fact]
    public void ClassicDialogs()
    {
        Assert.Equal("mmsys.cpl,,2", WindowsSettings.PageCommand(Catalog.Find(Catalog.Warning)!).Arguments);
        Assert.Equal("folders", WindowsSettings.PageCommand(Catalog.Find(Catalog.Hidden)!).Arguments);
    }

    sealed class Sounds : ISoundEvents
    {
        public Dictionary<string, SoundMapping> Map { get; } = new()
        {
            ["WindowsUAC"] = new(@"C:\Audio\custom.wav", false, ".Default", @"C:\Windows\Media\UAC.wav"),
            ["SystemExclamation"] = new(@"%SystemRoot%\Media\Custom.wav", true, ".Default", @"%SystemRoot%\Media\Warning.wav")
        };
        public List<string> Writes { get; } = [];
        public SoundMapping Read(string eventName) => Map[eventName];
        public void Write(string eventName, SoundMapping mapping)
        {
            Writes.Add(eventName);
            Map[eventName] = mapping;
        }
    }

    sealed class Explorer(string key) : ISettings
    {
        Value value = new("off");
        public Value Read(string id) => id == key ? value : throw new ArgumentException();
        public void Write(string id, Value next)
        {
            Assert.Equal(key, id);
            value = next;
        }
    }
}
