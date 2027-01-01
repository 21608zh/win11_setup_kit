using SetupKit.Core;
using SetupKit.Windows;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace SetupKit.Tests;

public class DiagnosticTests
{
    [Theory]
    [InlineData("T01", "电池 batteryreport")]
    [InlineData("T02", "阻止休眠 POWERCFG")]
    [InlineData("T05", "断线 wlanreport")]
    [InlineData("T06", "清理建议 Windows.old")]
    [InlineData("Tools", "任务管理器 device")]
    [InlineData("Compatibility", "脱敏 report")]
    public void SearchTopics(string id, string query)
    {
        var item = BackupTopic.Diagnostics.Single(x => x.Code == id);
        Assert.True(item.DiagnosticPage);
        Assert.True(item.Matches(query));
        Assert.True(item.Matches(id));
        Assert.False(item.AfterReinstall);
    }

    static BatteryData Parse(string xml) => BatteryData.Read(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

    [Fact]
    public void NativeReportUsesHistoricalCapacitiesInTimeOrder()
    {
        var data = Parse("""
            <BatteryReport xmlns="http://schemas.microsoft.com/battery/2012">
              <Batteries><Battery><Id>secret</Id><DesignCapacity>60000</DesignCapacity><FullChargeCapacity>50000</FullChargeCapacity></Battery></Batteries>
              <History>
               <HistoryEntry LocalStartDate="2026-11-07T16:00:00" DesignCapacity="60000" FullChargeCapacity="50000"/>
               <HistoryEntry StartDate="2026-10-02" DesignCapacity="60000" FullChargeCapacity="51000"/>
               <HistoryEntry StartDate="2026-09-02" DesignCapacity="0" FullChargeCapacity="0"/>
              </History>
            </BatteryReport>
            """);
        Assert.Equal(Finding.Ready, data.State);
        Assert.Equal(60000, data.Batteries.Single().Design);
        Assert.Equal(2, data.History.Length);
        Assert.Equal(51000, data.History[0].Full);
        Assert.Contains("-1", data.Summary());
        Assert.DoesNotContain("secret", data.Summary());
    }

    [Theory]
    [InlineData("<Batteries/>", Finding.NoData)]
    [InlineData("<Batteries><Battery FullChargeCapacity='0'/></Batteries>", Finding.NoData)]
    [InlineData("<Batteries><Battery FullChargeCapacity='-1' DesignCapacity='1000'/></Batteries>", Finding.Partial)]
    [InlineData("<Batteries><Battery FullChargeCapacity='1000' DesignCapacity='bad'/></Batteries>", Finding.Partial)]
    public void MissingDataDoesNotMakeAScore(string xml, Finding state)
    {
        var data = Parse(xml);
        Assert.Equal(state, data.State);
        Assert.DoesNotContain("%", data.Summary());
    }

    [Theory]
    [InlineData(Diagnostic.LastWake, 0, "Wake History Count - 0", Finding.NoData)]
    [InlineData(Diagnostic.LastWake, 0, "唤醒历史记录计数 - 0", Finding.NoData)]
    [InlineData(Diagnostic.Requests, 0, "DISPLAY:\r\nNone.\r\nSYSTEM:\r\nNone.", Finding.NoData)]
    [InlineData(Diagnostic.Requests, 0, "SYSTEM:\n[PROCESS] player.exe", Finding.Ready)]
    [InlineData(Diagnostic.Timers, 0, "There are no active wake timers in the system.", Finding.NoData)]
    [InlineData(Diagnostic.Timers, 1, "需管理员权限", Finding.Denied)]
    [InlineData(Diagnostic.LastWake, 1, "error", Finding.Failed)]
    public void PowerResults(Diagnostic kind, int code, string raw, Finding expected) =>
        Assert.Equal(expected, DiagnosticResult.Power(kind, code, raw, false).State);

    [Theory]
    [InlineData(Diagnostic.Requests, "/requests")]
    [InlineData(Diagnostic.LastWake, "/lastwake")]
    [InlineData(Diagnostic.Timers, "/waketimers")]
    public void PowerCommandsAreReadOnly(Diagnostic kind, string option)
    {
        var cmd = DiagnosticPlatform.PowerCommand(kind);
        Assert.Equal(option, Assert.Single(cmd.ArgumentList));
        Assert.False(cmd.UseShellExecute);
        Assert.True(Path.IsPathFullyQualified(cmd.FileName));
        Assert.Throws<ArgumentOutOfRangeException>(() => DiagnosticPlatform.PowerCommand(Diagnostic.Storage));
    }

    [Fact]
    public void CompatibilityOmitsRawDiagnostics()
    {
        var result = new DiagnosticResult(Finding.Ready, @"SSID secret C:\Users\Example 11-22-33-44-55-66");
        var info = new Compatibility(26100, Architecture.X64, null, true, 2, 6, 7, 0, true);
        var report = info.Preview([KeyValuePair.Create(Diagnostic.Wifi, result.State)]);
        Assert.Contains("26100", report);
        Assert.Contains(L.Get("Diag.Ready"), report);
        Assert.Contains(L.Get("Diag.NotRun"), report);
        Assert.DoesNotContain("Example", report);
        Assert.DoesNotContain("secret", report);
        Assert.DoesNotContain("11-22", report);
    }

    [Fact]
    public void PreviewReadsSizesWithinALimitAndNeverDeletes()
    {
        var folder = Directory.CreateTempSubdirectory("SetupKit-space-");
        try
        {
            var path = Path.Combine(folder.FullName, "test.txt");
            File.WriteAllText(path, "sample");
            var full = DiskPreview.Measure(SpaceKind.Temp, folder.FullName, default);
            Assert.Equal(6, full.Bytes);
            Assert.Equal(Finding.Ready, full.State);
            Assert.Equal(Finding.Partial, DiskPreview.Measure(SpaceKind.Temp, folder.FullName, default, 0).State);
            Assert.Equal(Finding.NoData, DiskPreview.Measure(SpaceKind.Previous, Path.Combine(folder.FullName, "missing"), default).State);
            Assert.Equal(Finding.Unsupported, DiskPreview.Measure(SpaceKind.Downloads, @"\\server\share", default).State);
            Assert.Throws<OperationCanceledException>(() => DiskPreview.Measure(SpaceKind.Temp, folder.FullName, new(true)));
            Assert.Equal("sample", File.ReadAllText(path));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData(Utility.AdminRequests, "/requests")]
    [InlineData(Utility.AdminTimers, "/waketimers")]
    public void ElevateOnlyOneFixedReadOnlyAction(Utility action, string option)
    {
        var command = DiagnosticPlatform.ToolCommand(action);
        Assert.Equal("runas", command.Verb);
        Assert.Equal(Environment.SystemDirectory, command.WorkingDirectory);
        Assert.Equal(@"/d /c .\powercfg.exe " + option + " & pause", command.Arguments);
    }

    [Fact]
    public void StorageShortcutsOnlyOpenSettings()
    {
        Assert.Equal("ms-settings:storagerecommendations", DiagnosticPlatform.ToolCommand(Utility.Cleanup).FileName);
        Assert.Equal("ms-settings:storagepolicies", DiagnosticPlatform.ToolCommand(Utility.StorageSense).FileName);
        Assert.Throws<ArgumentOutOfRangeException>(() => DiagnosticPlatform.ToolCommand((Utility)700));
    }
}
