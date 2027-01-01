using System.Collections;
using System.Globalization;
using System.Resources;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using SetupKit.Core;
using Xunit;

namespace SetupKit.Tests;

public class ReleaseTests
{
    [Theory]
    [InlineData(22000, Architecture.X64, Architecture.X64, true, PlatformScope.Target)]
    [InlineData(26300, Architecture.X64, Architecture.X64, true, PlatformScope.Target)]
    [InlineData(19045, Architecture.X64, Architecture.X64, true, PlatformScope.Outside)]
    [InlineData(26100, Architecture.X64, Architecture.X64, false, PlatformScope.Outside)]
    [InlineData(26100, Architecture.Arm64, Architecture.X64, true, PlatformScope.Arm)]
    [InlineData(26100, Architecture.Arm64, Architecture.Arm64, true, PlatformScope.Arm)]
    [InlineData(26100, Architecture.X64, Architecture.X86, true, PlatformScope.Outside)]
    [InlineData(26100, Architecture.X64, Architecture.X64, null, PlatformScope.Unknown)]
    public void ScopeDependsOnOSAndProcess(int build, Architecture os, Architecture process, bool? client, PlatformScope scope)
    {
        var info = new ReleaseInfo(build, os, process, client);
        Assert.Equal(scope, info.Scope);
        Assert.Contains(ReleaseInfo.Version, info.Summary);
        Assert.NotEmpty(info.Status);
    }

    [Theory]
    [InlineData("Release", "兼容性矩阵")]
    [InlineData("Release", "arm64 架构")]
    [InlineData("Release", "stable version")]
    [InlineData("Release", "代码签名")]
    [InlineData("CheckZip", "校验和")]
    [InlineData("CheckZip", "便携包 SHA256")]
    [InlineData("CheckZip", "verify ZIP")]
    [InlineData("CheckZip", "SHA-256 checksum")]
    public void DiagnosticTopicsAreSearchable(string id, string query)
    {
        var hit = Assert.Single(BackupTopic.Diagnostics, t => t.Matches(query));
        Assert.Equal(id, hit.Code);
        Assert.True(hit.DiagnosticPage);
    }

    [Fact]
    public void LocalizationsHaveTheSameKeysAndNoEmptyValues()
    {
        var strings = new ResourceManager("SetupKit.Core.Strings", typeof(L).Assembly);
        string[] Keys(CultureInfo language)
        {
            var entries = strings.GetResourceSet(language, true, false)!.Cast<DictionaryEntry>().ToArray();
            Assert.All(entries, e => Assert.False(string.IsNullOrWhiteSpace(e.Value as string), e.Key.ToString()));
            return entries.Select(e => (string)e.Key).Order(StringComparer.Ordinal).ToArray();
        }
        Assert.Equal(Keys(CultureInfo.InvariantCulture), Keys(CultureInfo.GetCultureInfo("en")));
    }
}

public class PackageTests : IDisposable
{
    readonly DirectoryInfo root = Directory.CreateTempSubdirectory();
    string Zip => Path.Combine(root.FullName, "示例 package.zip");
    public void Dispose() => root.Delete(true);

    [Theory]
    [InlineData("\r\n", false)]
    [InlineData("\n", true)]
    [InlineData("", false)]
    public async Task VerifiesTheSelectedFile(string newline, bool change)
    {
        using (var archive = System.IO.Compression.ZipFile.Open(Zip, System.IO.Compression.ZipArchiveMode.Create))
            archive.CreateEntry("sample");
        string digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Zip)));
        File.WriteAllText(Zip + ".sha256", $"{digest}  {Path.GetFileName(Zip)}{newline}");
        if (change) File.AppendAllText(Zip, "changed");
        var result = await PackageCheck.VerifyAsync(Zip, default);
        Assert.Equal(change ? PackageState.Mismatch : PackageState.Match, result.State);
        Assert.Contains(Path.GetFileName(Zip), result.Summary);
        Assert.DoesNotContain(root.FullName, result.Summary);
        Assert.Equal(64, result.Digest.Length);
        Assert.Equal(2, root.GetFiles().Length);
    }

    [Theory]
    [InlineData(null, PackageState.MissingChecksum)]
    [InlineData("", PackageState.InvalidChecksum)]
    [InlineData("  示 例.zip", PackageState.WrongName)]
    [InlineData("  ../other.zip", PackageState.WrongName)]
    [InlineData("  示例 package.zip\nsecond line", PackageState.InvalidChecksum)]
    [InlineData("  示例 package.zip", PackageState.Unreadable)]
    public async Task RejectsMissingOrUnrelatedChecksums(string? suffix, PackageState expected)
    {
        if (suffix != null) File.WriteAllText(Zip + ".sha256", new string('a', 64) + suffix);
        var result = await PackageCheck.VerifyAsync(Zip, default);
        Assert.Equal(expected, result.State);
        Assert.Empty(result.Digest);
        Assert.NotEmpty(result.Summary);
    }

    [Fact]
    public async Task LimitsChecksumSizeAndHonorsCancellation()
    {
        File.WriteAllText(Zip + ".sha256", new string('a', 1025));
        Assert.Equal(PackageState.InvalidChecksum, (await PackageCheck.VerifyAsync(Zip, default)).State);
        Assert.Equal(PackageState.Cancelled, (await PackageCheck.VerifyAsync(Zip, new(true))).State);
    }
}
