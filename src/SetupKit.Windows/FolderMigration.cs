using System.Security.Cryptography;
using System.Text;
using System.Runtime.InteropServices;
using SetupKit.Core;

namespace SetupKit.Windows;

public record FolderItem(string Name, bool Directory, long Size, long Modified);
public record FolderTree(string Path, FolderVolume Volume, IReadOnlyDictionary<string, FolderItem> Items)
{
    public int Files => Items.Values.Count(i => !i.Directory);
    public long Bytes => Items.Values.Sum(i => i.Size);
}

public record MigrationPlan(string Id, bool Copy, FolderTree Source, FolderTree Target,
    string[] Pending, string[] Conflicts)
{
    public long Required => Pending.Sum(name => Source.Items[name].Size);
    public bool Ready => Conflicts.Length == 0 && Required <= Target.Volume.Free;
}

public sealed partial class FolderMigration(IFolderPlatform platform, string logDirectory)
{
    static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    public static bool Supported(string id) => id is "Downloads" or "Music";
    public static bool Contains(string parent, string path) => Paths.Equals(parent, path) ||
        path.StartsWith(Path.TrimEndingDirectorySeparator(parent) + @"\", StringComparison.OrdinalIgnoreCase);
    public static bool Overlap(string a, string b) => Contains(a, b) || Contains(b, a);

    static IOException Error(string key, string? path = null) =>
        new(L.Get("Move." + key) + (path == null ? "" : "  " + path));

    static void ValidatePart(string part, bool directory = true)
    {
        string stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') ||
            part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            (stem.Length == 4 && stem[..3] is "COM" or "LPT" && "0123456789¹²³".Contains(stem[3])))
            throw Error("Path", part);
        if (!directory) return;
        if (part.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase) ||
            stem is "DROPBOX" or "ICLOUDDRIVE" or "GOOGLE DRIVE" or "GOOGLEDRIVE")
            throw Error("Sync", part);
    }

    static string Normalize(string path)
    {
        path = Path.TrimEndingDirectorySeparator(path.Replace('/', '\\'));
        if (path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1..3] != @":\")
            throw Error("Path");
        foreach (var part in path[3..].Split('\\')) ValidatePart(part);
        return Path.GetFullPath(path);
    }

    static void CheckAttributes(string path, FileAttributes attributes)
    {
        const FileAttributes unsafeFlags = FileAttributes.ReparsePoint | FileAttributes.Offline |
            FileAttributes.Encrypted | (FileAttributes)0x00440000; // recall on open / data access
        if ((attributes & unsafeFlags) != 0) throw Error("Link", path);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetLongPathName(string path, StringBuilder full, int length);

    // Inspect existing ancestors from the root down before enumerating or creating anything.
    static bool Inspect(string path, bool mayCreate)
    {
        bool exists = true;
        string current = path[..3];
        foreach (string part in path[3..].Split('\\'))
        {
            current = Path.Combine(current, part);
            FileAttributes attributes;
            try { attributes = File.GetAttributes(current); }
            catch (FileNotFoundException) when (mayCreate) { exists = false; break; }
            catch (DirectoryNotFoundException) when (mayCreate) { exists = false; break; }
            CheckAttributes(current, attributes);
            if (!attributes.HasFlag(FileAttributes.Directory)) throw Error("Path", current);
        }
        if (!exists) path = Path.GetDirectoryName(current)!;
        var full = new StringBuilder(path.Length + 1);
        if (GetLongPathName(path, full, full.Capacity) != path.Length || !Paths.Equals(full.ToString(), path))
            throw Error("Path", path);
        return exists;
    }

    static FolderTree Scan(string root, FolderVolume disk, bool mayCreate, CancellationToken token)
    {
        var items = new Dictionary<string, FolderItem>(Paths);
        if (!Inspect(root, mayCreate)) return new(root, disk, items);
        Stack<DirectoryInfo> directories = new();
        directories.Push(new(root));
        while (directories.TryPop(out var directory))
        {
            token.ThrowIfCancellationRequested();
            CheckAttributes(directory.FullName, File.GetAttributes(directory.FullName));
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                CheckAttributes(entry.FullName, entry.Attributes);
                ValidatePart(entry.Name, entry is DirectoryInfo);
                string name = Path.GetRelativePath(root, entry.FullName);
                if (entry is DirectoryInfo child) directories.Push(child);
                var item = new FolderItem(name, entry is DirectoryInfo, (entry as FileInfo)?.Length ?? 0,
                    entry is DirectoryInfo ? 0 : entry.LastWriteTimeUtc.Ticks);
                if (!items.TryAdd(name, item)) throw Error("Conflict", name);
            }
        }
        return new(root, disk, items);
    }

    static byte[] Hash(string path, CancellationToken token)
    {
        CheckAttributes(path, File.GetAttributes(path));
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return SHA256.HashDataAsync(stream, token).AsTask().GetAwaiter().GetResult();
    }

    static bool Same(string a, string b, CancellationToken token) =>
        Hash(a, token).AsSpan().SequenceEqual(Hash(b, token));

    public MigrationPlan Preview(string id, string destination, bool copy, CancellationToken token = default)
    {
        if (!Supported(id)) throw new ArgumentException(nameof(id));
        string source = Normalize(platform.Current(id)), target = Normalize(destination);
        if (Overlap(source, target) || Overlap(source, logDirectory) || Overlap(target, logDirectory))
            throw Error("Overlap");
        var from = platform.Volume(source);
        var to = platform.Volume(target);
        platform.Check(id, source, target);
        var a = Scan(source, from, false, token);
        var b = Scan(target, to, copy, token);
        List<string> pending = [], conflicts = [];
        if (copy)
        {
            foreach (var (name, item) in a.Items)
            {
                token.ThrowIfCancellationRequested();
                if (!b.Items.TryGetValue(name, out var other))
                {
                    if (!item.Directory) pending.Add(name);
                }
                else if (item.Directory != other.Directory || item.Size != other.Size ||
                    (!item.Directory && !Same(Path.Combine(source, name), Path.Combine(target, name), token)))
                    conflicts.Add(name);
            }
        }
        return new(id, copy, a, b, pending.ToArray(), conflicts.ToArray());
    }
}
