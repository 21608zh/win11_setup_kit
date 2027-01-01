using System.ComponentModel;
using System.Text.Json;
using SetupKit.Core;
using SetupKit.Windows;
using Xunit;

namespace SetupKit.Tests;

public sealed class BackupTests : IDisposable
{
    readonly string parent = Directory.CreateTempSubdirectory("SetupKitBackup-").FullName;
    readonly string root;
    readonly Fake platform = new();
    readonly BackupBundle data = new()
    {
        Scanned = true, Checks = new(true, true, false, false, false, RecoveryCheck.Confirmed),
        Devices = [
            new("Audio", "Media", "sound", 0, true, "1", "oem1.inf"),
            new("Wi-Fi", "Net", "wireless", 0, true, "2", "oem2.inf"),
            new("Radio", "Bluetooth", "radio", 0, true, "2", "OEM2.inf"),
            new("Unassigned", "Other", "", 28, true, "", "")
        ],
        Software = [new("Notes", "", Portable: true)]
    };
    public BackupTests() => root = BackupFiles.Create(parent);
    public void Dispose() => Directory.Delete(parent, true);

    sealed class Fake : IBackupPlatform
    {
        public int Calls;
        public bool Deny, Fail, Empty;
        public Action? After;
        public DeviceInfo[] Devices(CancellationToken token) => throw new NotImplementedException();
        public BackupBundle ScanApps(BackupBundle current, string folder, CancellationToken token) => throw new NotImplementedException();
        static string Contents(string name) => "[Version]\r\nDriverVer=01/01/2025,1.2.3.4\r\n;" + name;
        public string PublishedHash(string package) =>
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Contents(package))));
        public bool Export(string package, string directory, CancellationToken token)
        {
            Calls++;
            if (Deny) throw new Win32Exception(1223);
            if (Fail) return false;
            if (!Empty)
                foreach (string name in package == "*" ? new[] { "oem1.inf", "oem2.inf", "oem3.inf" } : [package])
                    File.WriteAllText(Path.Combine(directory, name), Contents(name));
            After?.Invoke();
            return true;
        }
    }

    BackupBundle Export(bool all = false) => new DriverBackup(platform).Export(data, root, ["oem2.inf"], all, null, default);

    [Theory]
    [InlineData("B01", "游戏存档", "browser data")]
    [InlineData("B02", "恢复密钥", "BitLocker recovery")]
    [InlineData("D01", "缺驱动", "device manager")]
    [InlineData("D02", "网卡", "Wi-Fi Bluetooth")]
    [InlineData("A01", "便携软件", "WinGet apps")]
    public void MixedSearch(string code, string chinese, string english) =>
        Assert.True(BackupTopic.All.Single(t => t.Code == code).Matches(chinese + " " + english));

    [Theory]
    [InlineData(28, true, "MissingDriver")]
    [InlineData(28, false, "Disconnected")]
    [InlineData(45, true, "Disconnected")]
    [InlineData(null, true, "UnknownDevice")]
    [InlineData(0, null, "UnknownDevice")]
    [InlineData(10, true, "Problem")]
    [InlineData(0, true, "Healthy")]
    public void Classify(int? code, bool? present, string status) =>
        Assert.Equal(status, (data.Devices[0] with { Code = code, Present = present }).Status);

    [Fact]
    public void ManifestHasOnlyKeyStatusAndNoAbsolutePath()
    {
        BackupFiles.Save(root, data);
        var path = Path.Combine(root, BackupFiles.Manifest);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var checks = doc.RootElement.GetProperty("checks");
        Assert.Equal(6, checks.EnumerateObject().Count());
        Assert.Equal(1, checks.GetProperty("recovery").GetInt32());
        Assert.DoesNotContain(parent, File.ReadAllText(path));
        Assert.True(BackupFiles.Read(path).Software.Single().Portable);
        Assert.True(BackupFiles.SamePartition(@"c:\backup", @"C:\"));
        Assert.False(BackupFiles.SamePartition(@"D:\backup", @"C:\"));
    }

    [Fact]
    public void PackagesPrioritizedDeduplicatedAndRelocatable()
    {
        Assert.Equal(["oem2.inf", "oem1.inf"], DriverBackup.Packages(data));
        var result = Export();
        Assert.Single(result.Drivers);
        Assert.Equal("oem2.inf", result.Drivers[0].PublishedInf);
        Assert.Equal("1.2.3.4", result.Drivers[0].Version);
        string moved = Path.Combine(parent, "new-volume");
        Directory.Move(root, moved);
        var item = BackupFiles.Read(Path.Combine(moved, BackupFiles.Manifest)).Drivers.Single();
        Assert.True(BackupFiles.Verify(moved, item));
        Assert.False(BackupFiles.Verify(root, item));
        File.AppendAllText(Path.Combine(moved, item.RelativePath), "tampered");
        Assert.False(BackupFiles.Verify(moved, item));
    }

    [Fact]
    public void AllIncludesUnassignedPackages()
    {
        var result = Export(true);
        Assert.Equal(3, result.Drivers.Length);
        Assert.Single(result.Drivers, item => item.PublishedInf == "");
        Assert.Empty(result.FailedPackages);
    }

    [Theory]
    [InlineData(@"Drivers\..\secret.inf")]
    [InlineData(@"Drivers\..\..\other.inf")]
    [InlineData(@"C:\path\test.inf")]
    [InlineData(@"Drivers\file.inf:ads.inf")]
    [InlineData(@"Drivers\bin.exe")]
    public void ManifestCannotReferenceOutsidePackage(string path) =>
        Assert.False(BackupFiles.Verify(root, new(path, "anything", "", "")));

    [Fact]
    public void UntrustedPackageIsNeverSubmitted()
    {
        Assert.Throws<ArgumentException>(() => new DriverBackup(platform)
            .Export(data, root, ["../../driver.inf"], false, null, default));
        Assert.Equal(0, platform.Calls);
    }

    [Fact]
    public void CancelledApprovalIsNotSuccess()
    {
        platform.Deny = true;
        Assert.Throws<OperationCanceledException>(() => Export());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EmptyOrFailedExportIsRecorded(bool empty)
    {
        platform.Empty = empty;
        platform.Fail = !empty;
        Assert.Equal(["oem2.inf"], Export().FailedPackages);
        Assert.Empty(BackupFiles.Read(Path.Combine(root, BackupFiles.Manifest)).Drivers);
    }

    [Fact]
    public void CancelBetweenPackagesKeepsVerifiedResults()
    {
        using var cancel = new CancellationTokenSource();
        platform.After = cancel.Cancel;
        Assert.Throws<OperationCanceledException>(() => new DriverBackup(platform)
            .Export(data, root, ["oem2.inf", "oem1.inf"], false, null, cancel.Token));
        Assert.Single(BackupFiles.Read(Path.Combine(root, BackupFiles.Manifest)).Drivers);
        Assert.Equal(1, platform.Calls);
    }

    [Fact]
    public void RejectMalformedOrUnknownFormat()
    {
        string file = Path.Combine(root, BackupFiles.Manifest);
        foreach (string json in new[] { "{}", """{"schema":99,"checks":{}}""", """{"schema":1,"checks":{},"devices":[null]}""" })
        {
            File.WriteAllText(file, json);
            Assert.Throws<InvalidDataException>(() => BackupFiles.Read(file));
        }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("offline")]
    [InlineData("source")]
    [InlineData("success")]
    public void WinGetFallbackRetainsPortableAndLocalEntries(string mode)
    {
        string Run(string[] args)
        {
            Assert.Contains("--disable-interactivity", args);
            Assert.DoesNotContain("--accept-source-agreements", args);
            if (mode == "missing") throw new Win32Exception(2);
            if (mode == "offline") throw new IOException();
            if (args[0] == "list")
            {
                if (mode == "source") throw new TimeoutException();
                return "Example   Vendor.Example   1.0";
            }
            File.WriteAllText(args[2], """
                {"Sources":[{"SourceDetails":{"Name":"winget"},"Packages":[{"PackageIdentifier":"Vendor.Example","Version":"1.0"}]}]}
                """);
            return "";
        }
        var result = BackupPlatform.Inventory(data, root, [new("Example", "1.0")], false, Run, default);
        Assert.Equal(mode is "success" or "source", result.WinGetExported);
        Assert.Equal(mode == "source", result.InventoryIncomplete);
        Assert.Single(result.Software, app => app.Portable);
        Assert.Contains(result.Software, app => app.Name == "Example" && (mode == "success" || app.Id == ""));
        Assert.Equal(mode == "source" ? 3 : 2, result.Software.Length);
    }

    [Fact]
    public void WinGetOnlyMatchesUnambiguousNamesAndVersions()
    {
        const string json = """
            {"Sources":[{"SourceDetails":{"Name":"winget"},"Packages":[
              {"PackageIdentifier":"Vendor.Text","Version":"2.0"},
              {"PackageIdentifier":"Vendor.More","Version":"1.1"},
              {"PackageIdentifier":"Vendor.Other","Version":"1.0"}]}]}
            """;
        var apps = AppInventory.Merge([new("Example Text", "2.0"), new("Extra", "1.0"),
            new("More", "1.1"), new("More", "1.2"), new("Other", "0.9")], json,
            "Example Text  Vendor.Text   2.0\nMore   Vendor.More  1.1\nOther   Vendor.Other  1.0");
        Assert.Equal(3, apps.Count(a => a.Id.Length > 0));
        Assert.Equal(4, apps.Count(a => a.Id.Length == 0));
        Assert.Contains(apps, a => a.Name == "Example Text" && a.Id == "Vendor.Text");
        Assert.Contains(apps, a => a.Name == "Other" && a.Id == "");
    }
}
