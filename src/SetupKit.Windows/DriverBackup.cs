using System.ComponentModel;
using System.Text.RegularExpressions;
using SetupKit.Core;

namespace SetupKit.Windows;

public sealed class DriverBackup(IBackupPlatform platform)
{
    public static string[] Packages(BackupBundle data) => data.Devices
        .Where(d => BackupFiles.IsOem(d.Inf))
        .OrderBy(d => d.Kind == "Other").ThenBy(d => d.Status == "Disconnected")
        .Select(d => d.Inf).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    static IEnumerable<string> InfFiles(string root)
    {
        BackupFiles.CheckFolder(root);
        foreach (var entry in new DirectoryInfo(root).EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException(L.Get("Backup.Invalid"));
            if (entry is DirectoryInfo sub)
            {
                foreach (string file in InfFiles(sub.FullName)) yield return file;
            }
            else if (entry.Extension.Equals(".inf", StringComparison.OrdinalIgnoreCase))
                yield return entry.FullName;
        }
    }

    static string Version(string file)
    {
        bool section = false;
        foreach (string line in File.ReadLines(file))
        {
            if (line.Trim().Equals("[Version]", StringComparison.OrdinalIgnoreCase)) section = true;
            var match = Regex.Match(line, @"^\s*DriverVer\s*=\s*[^,]+,\s*([^;\s]+)", RegexOptions.IgnoreCase);
            if (section && match.Success) return match.Groups[1].Value;
        }
        if (!section) throw new InvalidDataException(file);
        return "";
    }

    public BackupBundle Export(BackupBundle data, string root, string[] selected, bool all,
        IProgress<string>? progress, CancellationToken token)
    {
        var available = Packages(data);
        string[] requests = all ? ["*"] : selected.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (requests.Length == 0 || (!all && requests.Except(available, StringComparer.OrdinalIgnoreCase).Any()))
            throw new ArgumentException(nameof(selected));

        BackupFiles.CheckFolder(root);
        var folder = Path.Combine(root, "Drivers");
        Directory.CreateDirectory(folder);
        BackupFiles.CheckFolder(folder);
        var byHash = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string inf in available)
        {
            token.ThrowIfCancellationRequested();
            try { byHash.TryAdd(platform.PublishedHash(inf), inf); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
        }

        var files = data.Drivers.ToList();
        var failed = data.FailedPackages.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string request in requests)
        {
            token.ThrowIfCancellationRequested();
            progress?.Report(request);
            string directory = Directory.CreateDirectory(Path.Combine(folder, Guid.NewGuid().ToString("N"))).FullName;
            var added = new List<DriverFile>();
            failed.Remove(request);
            try
            {
                bool ok = platform.Export(request, directory, token);
                if (!ok) throw new IOException("PnPUtil");
                foreach (var file in InfFiles(directory))
                {
                    string hash = BackupFiles.Hash(file);
                    string published = byHash.GetValueOrDefault(hash, "");
                    string version = Version(file);
                    added.Add(new(Path.GetRelativePath(root, file).Replace('\\', '/'), hash, published, version));
                }
                if (added.Count == 0 || (!all && !added.Any(d => d.PublishedInf.Equals(request, StringComparison.OrdinalIgnoreCase))))
                    failed.Add(request);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new OperationCanceledException(); }
            catch (Exception ex) when (ex is IOException or Win32Exception or UnauthorizedAccessException or InvalidDataException)
            { failed.Add(request); }

            foreach (var file in added)
            {
                files.RemoveAll(old => old.Hash == file.Hash);
                files.Add(file);
                if (file.PublishedInf.Length != 0 && file.PublishedInf != request) failed.Remove(file.PublishedInf);
            }
            data = data with { Drivers = files.ToArray(), FailedPackages = failed.ToArray() };
            BackupFiles.Save(root, data);
            token.ThrowIfCancellationRequested();
        }
        return data;
    }
}
