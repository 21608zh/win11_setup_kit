using SetupKit.Core;
using SetupKit.Windows;
using Xunit;

namespace SetupKit.Tests;

public sealed class OptionalToolTests
{
    [Theory]
    [InlineData("老游戏 D3DX9")]
    [InlineData("缺少 xinput1_3.dll")]
    [InlineData("音频 xaudio2_7.dll")]
    [InlineData("A05 legacy DirectX")]
    public void DirectXIsSearchableFromSetup(string query)
    {
        var item = BackupTopic.Setup.Single(x => x.Code == "A05");
        Assert.True(item.AfterReinstall);
        Assert.True(item.Matches(query));
        Assert.Equal("https://www.microsoft.com/en-us/download/details.aspx?id=35", OptionalTools.DirectX);
    }

    [Theory]
    [InlineData(0, 0, HdrState.Unsupported)]
    [InlineData(67, 1, HdrState.Unsupported)]
    [InlineData(17, 0, HdrState.Off)]
    [InlineData(51, 1, HdrState.Off)]
    [InlineData(51, 2, HdrState.Active)]
    [InlineData(59, 2, HdrState.Limited)]
    [InlineData(0, -1, HdrState.Unsupported)]
    [InlineData(3, -1, HdrState.Verify)]
    [InlineData(7, -1, HdrState.Verify)]
    [InlineData(9, -1, HdrState.Limited)]
    public void HdrRequiresPositiveEvidence(int flags, int mode, HdrState expected)
    {
        Assert.Equal(expected, HdrDisplay.Interpret((uint)flags, mode < 0 ? null : (uint)mode));
    }

    [Fact]
    public void WorkspacesHasNoSystemWriteOrArbitraryTarget()
    {
        var item = Catalog.Find(Guide.Workspaces)!;
        Assert.True(item.Matches("PowerToys 工作区"));
        Assert.True(item.Matches("布局 desktop"));
        Assert.True(item.Guided);
        Assert.False(item.Automatic);
        Assert.False(new GuideContext(26100, "showonly:display").Blocked(item));
        Assert.Equal(OptionalTools.Workspaces, WindowsSettings.PageCommand(item).FileName);
        Assert.Throws<ArgumentException>(() => WindowsSettings.PageCommand(item with { Page = "elsewhere" }));
        Assert.True(SoftwareList.Supported(OptionalTools.PowerToys));
        Assert.Equal("Microsoft.PowerToys", OptionalTools.PowerToys.Id);
        Assert.Equal("winget", OptionalTools.PowerToys.Source);
    }

    [Theory]
    [InlineData(false, false, "", null, WorkspaceState.Missing)]
    [InlineData(true, false, "", null, WorkspaceState.Incomplete)]
    [InlineData(true, true, "", null, WorkspaceState.Unconfirmed)]
    [InlineData(true, true, "null", null, WorkspaceState.Unconfirmed)]
    [InlineData(true, true, "{", null, WorkspaceState.Unconfirmed)]
    [InlineData(true, true, """{"enabled":{"Workspaces":true}}""", null, WorkspaceState.Enabled)]
    [InlineData(true, true, """{"enabled":{"Workspaces":false}}""", null, WorkspaceState.Disabled)]
    [InlineData(true, true, """{"enabled":{"Workspaces":true}}""", 0, WorkspaceState.Blocked)]
    [InlineData(false, false, "", 0, WorkspaceState.Blocked)]
    [InlineData(true, true, "", 1, WorkspaceState.Enabled)]
    public void ProbeModuleWithoutLaunchingPrograms(bool installed, bool module, string json, int? policy, WorkspaceState expected)
    {
        var temp = Directory.CreateTempSubdirectory("SetupKit-Module-");
        try
        {
            var path = temp.FullName;
            string settings = Path.Combine(path, "settings.json");
            if (installed) File.WriteAllText(Path.Combine(path, "PowerToys.exe"), "sample");
            if (module)
            {
                File.WriteAllText(Path.Combine(path, "PowerToys.WorkspacesModuleInterface.dll"), "sample");
                var child = temp.CreateSubdirectory("WinUI3Apps");
                File.WriteAllText(Path.Combine(child.FullName, "PowerToys.WorkspacesEditor.exe"), "sample");
            }
            if (json.Length > 0) File.WriteAllText(settings, json);
            Assert.Equal(expected, WindowsOptionalTools.Inspect([path], settings, policy));
            if (json.Length > 0) Assert.Equal(json, File.ReadAllText(settings));
        }
        finally { temp.Delete(true); }
    }
}
