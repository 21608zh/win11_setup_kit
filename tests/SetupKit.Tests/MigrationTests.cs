using SetupKit.Core;
using SetupKit.Windows;
using Xunit;

namespace SetupKit.Tests;

public sealed class MigrationTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("SetupKitMigration-").FullName;
    readonly FakePlatform system;
    readonly FolderMigration migration;
    readonly string source, target;
    const string Id = "Downloads";

    public MigrationTests()
    {
        source = Directory.CreateDirectory(Path.Combine(root, "from")).FullName;
        target = Path.Combine(root, "to");
        system = new(source);
        migration = new(system, Path.Combine(root, "logs"));
    }

    public void Dispose() => Directory.Delete(root, true);

    sealed class FakePlatform(string source) : IFolderPlatform
    {
        public string Path = source;
        public string Serial = "123";
        public bool IgnoreRedirect, Deny, Offline;
        public int Calls;
        public long Free = 1000000;
        public string Current(string id) => Path;
        public FolderVolume Volume(string path) => Offline ? throw new IOException() : new(Serial, "Test", Free);
        public void Check(string id, string from, string to)
        {
            if (Deny) throw new UnauthorizedAccessException();
        }
        public void Redirect(string id, string target)
        {
            Calls++;
            if (!IgnoreRedirect) Path = target;
        }
    }

    sealed class Callback(Action<MigrationProgress> callback) : IProgress<MigrationProgress>
    {
        public void Report(MigrationProgress progress) => callback(progress);
    }

    string Put(string path, string name, string text = "data")
    {
        string file = Path.Combine(path, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    [Fact]
    public void BilingualSearchAndAllowList()
    {
        Assert.True(Catalog.Find(Catalog.Folders)!.Matches("文件夹迁移 relink"));
        Assert.Equal(["Downloads", "Music"], KnownFolder.All.Where(f => FolderMigration.Supported(f.Id)).Select(f => f.Id));
        Assert.Throws<ArgumentException>(() => migration.Preview("Documents", target, true));
    }

    [Theory]
    [InlineData("Downloads")]
    [InlineData("Music")]
    public void LinkAndReverseDoNotMerge(string id)
    {
        string oldFile = Put(source, "song", "old");
        string newFile = Put(target, "song", "new");
        var plan = migration.Preview(id, target, false);
        Assert.True(plan.Ready);
        Assert.Equal(0, plan.Required);
        migration.Apply(plan);
        Assert.Equal(target, system.Path);
        migration.CheckHistory(migration.Last(id)!, true);
        migration.Apply(migration.Preview(id, source, false));
        Assert.Equal(source, system.Path);
        Assert.Equal("old", File.ReadAllText(oldFile));
        Assert.Equal("new", File.ReadAllText(newFile));
    }

    [Fact]
    public void CopyWithDuplicateAndEmptySubfolderAndReturn()
    {
        string original = Put(source, @"音乐\track", "你好");
        Directory.CreateDirectory(Path.Combine(source, "empty"));
        Put(source, "shared");
        Put(target, "shared");
        var plan = migration.Preview(Id, target, true);
        Assert.Single(plan.Pending);
        Assert.Equal(new FileInfo(original).Length, plan.Required);
        migration.Apply(plan);
        Assert.Equal("你好", File.ReadAllText(original));
        Assert.True(Directory.Exists(Path.Combine(target, "empty")));
        var record = migration.Last(Id)!;
        Assert.Equal(MigrationStage.Complete, record.Stage);
        Assert.Contains("identical\tshared", File.ReadAllText(migration.Report(record.Run)));
        Put(target, "new");
        migration.Apply(migration.Preview(Id, source, true));
        Assert.True(File.Exists(Path.Combine(source, "new")));
        Assert.True(File.Exists(Path.Combine(target, "new")));
    }

    [Theory]
    [InlineData(@"D:\")]
    [InlineData("relative")]
    [InlineData(@"\\server\share\sub")]
    [InlineData(@"\\?\D:\abc")]
    [InlineData(@"D:\abc\..")]
    [InlineData(@"D:\abc.")]
    [InlineData(@"D:\data:ads")]
    [InlineData(@"D:\CON")]
    [InlineData(@"D:\OneDrive - Work\Docs")]
    public void RejectUnsafeTargets(string path) =>
        Assert.Throws<IOException>(() => migration.Preview(Id, path, true));

    [Fact]
    public void RejectOverlapAndMissingLinkTarget()
    {
        foreach (string path in new[] { source, source.ToUpperInvariant(), Path.Combine(source, "inside"), root,
            Path.Combine(root, "logs", "data") })
            Assert.Throws<IOException>(() => migration.Preview(Id, path, true));
        Assert.ThrowsAny<IOException>(() => migration.Preview(Id, target, false));
        Assert.False(Directory.Exists(target));
    }

    [Fact]
    public void ConflictsIncludeContentAndDirectoryClashes()
    {
        Put(source, "a", "aaaa");
        Put(source, "b");
        string different = Put(target, "a", "bbbb");
        Directory.CreateDirectory(Path.Combine(target, "b"));
        var plan = migration.Preview(Id, target, true);
        Assert.Equal(2, plan.Conflicts.Length);
        Assert.Throws<IOException>(() => migration.Apply(plan));
        Assert.Equal("bbbb", File.ReadAllText(different));
        Assert.Equal(0, system.Calls);
    }

    [Fact]
    public void RecheckPolicyFreeSpaceDriveAndFiles()
    {
        Put(source, "doc");
        var plan = migration.Preview(Id, target, true);
        system.Deny = true;
        Assert.Throws<UnauthorizedAccessException>(() => migration.Apply(plan));
        system.Deny = false;
        system.Offline = true;
        Assert.Throws<IOException>(() => migration.Apply(plan));
        system.Offline = false;
        system.Free = 0;
        Assert.False(migration.Preview(Id, target, true).Ready);
        Assert.Throws<IOException>(() => migration.Apply(plan));
        system.Free = 100;
        system.Serial = "other";
        Assert.Throws<IOException>(() => migration.Apply(plan));
        system.Serial = "123";
        Put(source, "another");
        Assert.Throws<IOException>(() => migration.Apply(plan));
        Assert.False(Directory.Exists(target));
        Assert.Equal(0, system.Calls);
    }

    [Fact]
    public void LockedSourceDoesNotSwitch()
    {
        var file = Put(source, "busy");
        using var stream = File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.ThrowsAny<IOException>(() => migration.Apply(migration.Preview(Id, target, true)));
        Assert.Equal(0, system.Calls);
        Assert.Equal(MigrationStage.Preparing, migration.Last(Id)!.Stage);
    }

    [Fact]
    public void InterruptedCopyCanResumeOnlyOnMatchingVolumes()
    {
        Put(source, "a");
        Put(source, "b");
        using var stop = new CancellationTokenSource();
        var progress = new Callback(p => { if (p.Done == 1) stop.Cancel(); });
        var plan = migration.Preview(Id, target, true);
        Assert.False(Directory.Exists(target));
        Assert.ThrowsAny<OperationCanceledException>(() => migration.Apply(plan, progress, stop.Token));
        Assert.Equal(0, system.Calls);
        var interrupted = migration.Last(Id)!;
        Assert.Single(File.ReadLines(migration.Report(interrupted.Run)), s => s.StartsWith("copied"));
        system.Serial = "new";
        Assert.Throws<IOException>(() => migration.CheckHistory(interrupted, false));
        system.Serial = "123";
        migration.CheckHistory(interrupted, false);
        var retry = migration.Preview(Id, target, true);
        Assert.Single(retry.Pending);
        migration.Apply(retry);
        Assert.Equal(2, Directory.GetFiles(source).Length);
        Assert.Equal(2, Directory.GetFiles(target).Length);
        Assert.Throws<IOException>(() => migration.CheckHistory(interrupted, false));
    }

    [Fact]
    public void RaceWithAnotherWriterNeverOverwrites()
    {
        Put(source, "file");
        var progress = new Callback(p => { if (p.Done == 0) Put(target, "file", "theirs"); });
        Assert.ThrowsAny<IOException>(() => migration.Apply(migration.Preview(Id, target, true), progress));
        Assert.Equal("theirs", File.ReadAllText(Path.Combine(target, "file")));
        Assert.Equal(0, system.Calls);
    }

    [Fact]
    public void RecheckCopiesBeforeRedirect()
    {
        Put(source, "file");
        var progress = new Callback(p => { if (p.Done == 1) Put(target, "file", "bad!"); });
        Assert.Throws<IOException>(() => migration.Apply(migration.Preview(Id, target, true), progress));
        Assert.Equal(0, system.Calls);
    }

    [Fact]
    public void InstallerIsNotASyncRootButNestedCloudDirectoryBlocks()
    {
        Put(source, "OneDriveSetup.exe");
        var plan = migration.Preview(Id, target, true);
        Assert.True(plan.Ready);
        Directory.CreateDirectory(Path.Combine(source, "OneDrive - Work"));
        Assert.Throws<IOException>(() => migration.Apply(plan));
        Assert.Equal(0, system.Calls);
    }

    [Fact]
    public void DestinationChangingDuringCopyRequiresNewApproval()
    {
        Put(source, "file");
        var progress = new Callback(p => { if (p.Done == 1) Put(target, "another"); });
        Assert.Throws<IOException>(() => migration.Apply(migration.Preview(Id, target, true), progress));
        Assert.Equal(0, system.Calls);
    }

    [Fact]
    public void EmptyTreeAndMissingParentCanBeCopied()
    {
        Directory.CreateDirectory(Path.Combine(source, "empty"));
        string destination = Path.Combine(target, "nested", "Downloads");
        var plan = migration.Preview(Id, destination, true);
        Assert.False(Directory.Exists(target));
        migration.Apply(plan);
        Assert.True(Directory.Exists(Path.Combine(destination, "empty")));
        Assert.Equal(destination, system.Path);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    public void ShellUsesOnlyRedirectAndCompletionCheck(int result, int check)
    {
        List<uint> flags = [];
        int Invoke(in Guid folder, nint owner, uint mode, string path, uint count, nint exclusions, out nint error)
        {
            Assert.Equal(KnownFolder.All.Single(f => f.Id == Id).Guid, folder);
            Assert.Equal(target, path);
            Assert.Equal(0u, count);
            flags.Add(mode);
            error = 0;
            return mode == 0 ? result : check;
        }
        void Switch() => FolderPlatform.RedirectAndCheck(Id, target, Invoke);
        if (result == 0 && check == 0) Switch();
        else Assert.Throws<IOException>(Switch);
        Assert.Equal(result == 0 ? new uint[] { 0, 0x10 } : [0u], flags);
    }

    [Fact]
    public void ReadbackMismatchNeverReportsSuccess()
    {
        system.IgnoreRedirect = true;
        Assert.Throws<IOException>(() => migration.Apply(migration.Preview(Id, target, true)));
        Assert.Equal(MigrationStage.Switching, migration.Last(Id)!.Stage);
        Assert.Equal(1, system.Calls);
    }
}
