using SetupKit.Core;
using SetupKit.Windows;
using Xunit;

namespace SetupKit.Tests;

public sealed class GuideTests
{
    [Theory]
    [InlineData(Guide.Hdr, "display", "屏幕发灰", "HDR calibration")]
    [InlineData(Guide.Index, "search", "搜索索引", "indexing")]
    [InlineData(Guide.Bandwidth, "delivery-optimization-advanced", "限速", "delivery")]
    [InlineData(Guide.ActiveHours, "windowsupdate-activehours", "使用时段", "active hours")]
    [InlineData(Guide.Metered, "network-status", "计费连接", "metered")]
    [InlineData(Guide.Gpu, "display-advancedgraphics", "双显卡", "GPU")]
    [InlineData(Guide.Windowed, "display-advancedgraphics", "无边框", "DX11")]
    [InlineData(Guide.RememberWindows, "display", "扩展坞", "remember")]
    [InlineData(Guide.MinimizeWindows, "display", "最小化", "disconnect")]
    [InlineData(Guide.TaskbarSearch, "taskbar", "搜索框", "search icon")]
    [InlineData(Guide.TaskView, "taskbar", "任务视图", "Win+Tab")]
    [InlineData(Guide.Alignment, "taskbar", "对齐", "alignment")]
    [InlineData(Guide.AutoHide, "taskbar", "自动隐藏", "auto-hide")]
    [InlineData(Guide.DndGame, "notifications", "游戏勿扰", "DND")]
    [InlineData(Guide.DndFull, "notifications", "全屏", "fullscreen")]
    [InlineData(Guide.DndTime, "notifications", "指定时段", "quiet hours")]
    [InlineData(Guide.Priority, "notifications", "优先通知", "priority")]
    [InlineData(Guide.LockBackground, "lockscreen", "壁纸", "spotlight")]
    [InlineData(Guide.LockTips, "lockscreen", "花絮", "tips")]
    [InlineData(Guide.LockStatus, "lockscreen", "锁屏卡片", "weather")]
    [InlineData(Guide.ExplorerStart, "folder-options", "此电脑", "This PC")]
    [InlineData(Guide.RecentFiles, "folder-options", "最近文件", "recent files")]
    [InlineData(Guide.ClipHistory, "clipboard", "剪贴板历史", "Win+V")]
    [InlineData(Guide.ClipSync, "clipboard", "跨设备同步", "cloud clipboard")]
    [InlineData(Guide.Camera, "privacy-webcam", "摄像头", "webcam")]
    [InlineData(Guide.Microphone, "privacy-microphone", "麦克风", "voice chat")]
    [InlineData(Guide.Location, "privacy-location", "定位服务", "GPS")]
    public void IndependentGuidesFindBothLanguagesAndOpenOnlyTheirOwnPage(string id, string page, string zh, string en)
    {
        var item = Catalog.Find(id)!;
        Assert.True(item.Guided);
        Assert.False(item.Automatic);
        Assert.True(item.Matches(zh));
        Assert.True(item.Matches(en));
        Assert.True(item.Matches(zh + " " + en.ToUpperInvariant()));
        var command = WindowsSettings.PageCommand(item, 26100);
        if (page == "folder-options")
        {
            Assert.Equal(Path.Combine(Environment.SystemDirectory, "control.exe"), command.FileName);
            Assert.Equal("folders", command.Arguments);
        }
        else
        {
            Assert.Equal("ms-settings:" + page, command.FileName);
            Assert.True(command.UseShellExecute);
            Assert.Empty(command.Arguments);
        }
        Assert.Throws<ArgumentException>(() => WindowsSettings.PageCommand(item with { Page = "other" }));
    }

    [Theory]
    [InlineData("T03", 1)]
    [InlineData("T04", 3)]
    [InlineData("G01", 1)]
    [InlineData("G02", 1)]
    [InlineData("G03", 2)]
    [InlineData("G04", 1)]
    [InlineData("G05", 1)]
    [InlineData("U01", 4)]
    [InlineData("U02", 2)]
    [InlineData("U03", 3)]
    [InlineData("U04", 2)]
    [InlineData("U05", 4)]
    [InlineData("U06", 3)]
    public void RoadmapCodeFindsOnlyItsGroup(string code, int count)
    {
        var results = Catalog.All.Where(e => e.Matches(code)).ToArray();
        Assert.Equal(count, results.Length);
        Assert.All(results, e => Assert.True(e.Guided));
    }

    [Fact]
    public void EveryTargetRoundTripsAloneAndCannotEnterTheWriteEngine()
    {
        var entries = Catalog.All.Where(e => e.Guided).ToArray();
        Assert.Equal(28, entries.Length);
        var engine = new Engine(new NoAccess(), Path.GetTempPath());
        foreach (var entry in entries)
        {
            var reminder = new Profile();
            reminder.Checklist.Add(entry.Id);
            var parsed = Profile.Parse(reminder.Export(), out _);
            Assert.Equal(entry.Id, Assert.Single(parsed.Checklist));
            Assert.Empty(parsed.Preferences);
            foreach (var goal in entry.Goals!)
            {
                var p = new Profile();
                p.Set(entry.Id, goal);
                var copy = Profile.Parse(p.Export(), out var skipped);
                Assert.Empty(skipped);
                Assert.Empty(copy.Checklist);
                Assert.Single(copy.Preferences);
                Assert.Equal(goal, copy.Target(entry.Id));
            }
            Assert.Throws<InvalidOperationException>(() =>
                engine.Apply(new(entry.Id, new("off"), new("on")), Guid.NewGuid()));
        }
    }

    sealed class NoAccess : ISettings
    {
        public Value Read(string id) => throw new Exception("unexpected setting read");
        public void Write(string id, Value value) => throw new Exception("unexpected setting write");
    }

    [Theory]
    [InlineData("00:00-23:59")]
    [InlineData("22:00-07:00")]
    public void ScheduledHoursPersistInCustomPresets(string hours)
    {
        var p = new Profile();
        p.Set(Guide.DndTime, hours);
        var preset = new Preset(Scene.Quiet, Profile.Parse(p.Export(), out _), true, false);
        Assert.True(preset.Matches("定时勿扰 DND"));
        Assert.Equal(hours, preset.Profile.Target(Guide.DndTime));
        Assert.Contains(hours[..5], preset.Summary);
        Assert.Contains(hours[6..], preset.Summary);
    }

    [Theory]
    [InlineData(Guide.DndTime, "22:00-22:00")]
    [InlineData(Guide.DndTime, "24:00-07:00")]
    [InlineData(Guide.DndTime, "09:60-12:00")]
    [InlineData(Guide.DndTime, "8:30-22:00")]
    [InlineData(Guide.DndGame, "22:00-07:00")]
    [InlineData(Guide.Camera, "on")]
    [InlineData(Guide.ClipHistory, "Guide.AutoSync")]
    [InlineData(Guide.TaskbarSearch, "ms-settings:other")]
    public void InvalidTargetsCannotBeImported(string id, string target)
    {
        var p = new Profile();
        p.Set(id, target);
        Assert.Throws<InvalidDataException>(() => Profile.Parse(p.Export(), out _));
    }

    [Fact]
    public void BuildAndBackgroundSelectInstructionsWithoutPredictingCurrentState()
    {
        var old = new GuideContext(22000);
        var current = new GuideContext(26100);
        var status = Catalog.Find(Guide.LockStatus)!;
        var tips = Catalog.Find(Guide.LockTips)!;
        Assert.Contains(L.Get("Guide.WidgetsOld"), old.Advice(status, ""));
        Assert.Contains(L.Get("Guide.WidgetsNew"), current.Advice(status, ""));
        Assert.Contains(L.Get("Guide.TipsUnknown"), current.Advice(tips, ""));
        Assert.Contains(L.Get("Guide.TipsSpotlight"), current.Advice(tips, "Guide.Spotlight"));
        Assert.Contains(L.Get("Guide.TipsPicture"), current.Advice(tips, "Guide.Picture"));
        Assert.Contains(L.Get("Guide.TipsSlides"), current.Advice(tips, "Guide.Slideshow"));
        Assert.Equal(L.Get("Guide.QuickAccess"), old.Advice(Catalog.Find(Guide.ExplorerStart)!, ""));
        var game = Catalog.Find(Guide.DndGame)!;
        Assert.Equal(L.Get("Guide.FocusAssist"), old.Advice(game, ""));
        Assert.Equal("ms-settings:quiethours", WindowsSettings.PageCommand(game, old.Build).FileName);
        Assert.True((old with { UserPages = "hide:quiethours" }).Blocked(game));
        Assert.False((current with { UserPages = "hide:quiethours" }).Blocked(game));
    }

    [Fact]
    public void VisibilityAndClipboardPoliciesHaveSeparateScopes()
    {
        var history = Catalog.Find(Guide.ClipHistory)!;
        var sync = Catalog.Find(Guide.ClipSync)!;
        var policy = new GuideContext(26100, "hide:taskbar; PRIVACY-WEBCAM", "showonly:clipboard;privacy-webcam");
        Assert.True(policy.Blocked(Catalog.Find(Guide.Camera)!));
        Assert.True(policy.Blocked(Catalog.Find(Guide.Location)!));
        Assert.False(policy.Blocked(Catalog.Find(Guide.ExplorerStart)!));
        Assert.False(policy.Blocked(history));
        var local = policy with { SyncDisabled = true };
        Assert.Empty(local.Advice(history, ""));
        Assert.Equal(L.Get("Guide.NoSync"), local.Advice(sync, ""));
        Assert.Equal(L.Get("Guide.NoHistory"), (policy with { HistoryDisabled = true }).Advice(history, ""));
        Assert.Equal(L.Get("Guide.HiddenPage"), (policy with { MachinePages = "hide:clipboard" }).Advice(sync, ""));
    }
}
