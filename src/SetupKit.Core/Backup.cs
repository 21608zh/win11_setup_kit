using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SetupKit.Core;

public record BackupTopic(string Code)
{
    public static readonly BackupTopic[] All = [new("B01"), new("B02"), new("D01"), new("D02"), new("A01")];
    public static readonly BackupTopic[] Setup = [new("D03"), new("D04"), new("A02"), new("A03"), new("A04"), new("A05")];
    public static readonly BackupTopic[] Drivers = [new("B03"), new("D06"), new("D05")];
    public static readonly BackupTopic[] Diagnostics = [new("T01"), new("T02"), new("T05"), new("T06"), new("Tools"), new("Release"), new("CheckZip"), new("Compatibility")];
    public bool DiagnosticPage => Diagnostics.Contains(this);
    public bool DriverPage => Code is "B03" or "D06" or "D05";
    public bool AfterReinstall => Code is "D03" or "D04" or "A02" or "A03" or "A04" or "A05";
    string PageKey => DiagnosticPage ? "Ui.DiagnosticsPage" : DriverPage ? "Ui.DriversPage" : AfterReinstall ? "Ui.SetupPage" : "Ui.BackupPage";
    public string PageTitle => L.Get(PageKey);
    public string Title => L.Get("Ui." + Code);
    public string Hint => L.Get("Ui." + Code + "Hint");
    public bool Matches(string query)
    {
        var both = Code + " " + L.Index([PageKey, "Ui." + Code, "Ui." + Code + "Hint", Code + ".Search"]);
        return query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(term => both.Contains(term, StringComparison.OrdinalIgnoreCase));
    }
}

public enum RecoveryCheck { Pending, Confirmed, NotApplicable }
public record BackupChecks(bool Personal = false, bool Games = false, bool Browser = false, bool Apps = false,
    bool Drivers = false, RecoveryCheck Recovery = RecoveryCheck.Pending);

public record DeviceInfo(string Name, string Category, string Hardware, int? Code, bool? Present,
    string Version, string Inf)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Status => Present == false || Code == 45 ? "Disconnected" :
        Code == null || Present == null ? "UnknownDevice" : Code == 28 ? "MissingDriver" :
        Code != 0 ? "Problem" : "Healthy";

    [System.Text.Json.Serialization.JsonIgnore]
    public string Kind => Category.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase) ? "Bluetooth" :
        !Category.Equals("Net", StringComparison.OrdinalIgnoreCase) ? "Other" :
        Regex.IsMatch(Name, "wi-?fi|wireless|wlan|802[.]11|无线", RegexOptions.IgnoreCase) ? "Wireless" :
        Regex.IsMatch(Name, "ethernet|gigabit|gbe|以太网|realtek.*lan", RegexOptions.IgnoreCase) ? "Ethernet" : "Network";
}

public record DriverFile(string RelativePath, string Hash, string PublishedInf, string Version);
public record InstalledApp(string Name, string Version, string Id = "", string Source = "", bool Portable = false);
public record BackupBundle
{
    public int Schema { get; init; } = 1;
    public string Architecture { get; init; } = RuntimeInformation.OSArchitecture.ToString();
    public BackupChecks Checks { get; init; } = new();
    public DeviceInfo[] Devices { get; init; } = [];
    public bool Scanned { get; init; }
    public DriverFile[] Drivers { get; init; } = [];
    public string[] FailedPackages { get; init; } = [];
    public InstalledApp[] Software { get; init; } = [];
    public bool AppsScanned { get; init; }
    public bool WinGetExported { get; init; }
    public bool InventoryIncomplete { get; init; }
}

public static class BackupFiles
{
    public const string Manifest = "SetupKit-backup.json";
    public static bool IsOem(string inf) => Regex.IsMatch(inf, @"\Aoem[0-9]+\.inf\z", RegexOptions.IgnoreCase);
    public static bool SamePartition(string folder, string partition) =>
        string.Equals(Path.GetPathRoot(folder), Path.GetPathRoot(partition), StringComparison.OrdinalIgnoreCase);

    public static void CheckFolder(string folder)
    {
        if (!Path.IsPathFullyQualified(folder) || !char.IsAsciiLetter(folder[0]) || folder[1] != ':')
            throw new InvalidDataException(L.Get("Backup.Invalid"));
        for (var current = new DirectoryInfo(folder); current != null; current = current.Parent)
            if (!current.Exists || current.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException(L.Get("Backup.Invalid"));
    }

    public static string Create(string folder)
    {
        CheckFolder(folder);
        var disk = new DriveInfo(Path.GetPathRoot(folder)!);
        if (!disk.IsReady || disk.DriveType is not (DriveType.Fixed or DriveType.Removable) ||
            disk.AvailableFreeSpace < 1024 * 1024)
            throw new IOException(L.Get("Backup.Disk"));
        string root = Path.Combine(folder, $"SetupKit-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}"[..31]);
        Directory.CreateDirectory(root);
        CheckFolder(root);
        return root;
    }

    public static void Save(string root, BackupBundle bundle)
    {
        CheckFolder(root);
        Storage.Write(Path.Combine(root, Manifest), JsonSerializer.Serialize(bundle, Storage.Json));
    }

    public static BackupBundle Read(string file)
    {
        CheckFolder(Path.GetDirectoryName(file)!);
        var info = new FileInfo(file);
        if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Length > 32 * 1024 * 1024)
            throw new InvalidDataException(L.Get("Backup.Invalid"));
        using var stream = info.OpenRead();
        using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 10 });
        if (!doc.RootElement.TryGetProperty("schema", out var schema) || schema.GetInt32() != 1 ||
            !doc.RootElement.TryGetProperty("checks", out _)) throw new InvalidDataException(L.Get("Backup.Invalid"));
        var data = doc.Deserialize<BackupBundle>(Storage.Json)!;
        if (data.Checks == null || !Enum.IsDefined(data.Checks.Recovery) || data.Architecture == null ||
            data.Devices == null || data.Software == null || data.Drivers == null || data.FailedPackages == null ||
            data.Devices.Any(d => d?.Name == null || d.Category == null || d.Inf == null || d.Hardware == null || d.Version == null) ||
            data.Software.Any(a => a?.Name == null || a.Id == null || a.Source == null || a.Version == null) ||
            data.Drivers.Select(d => d?.RelativePath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != data.Drivers.Length ||
            data.Drivers.Any(d => d?.RelativePath == null || d.Hash == null || d.PublishedInf == null || d.Version == null))
            throw new InvalidDataException(L.Get("Backup.Invalid"));
        return data;
    }

    public static string Hash(string file)
    {
        var info = new FileInfo(file);
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Length == 0)
            throw new InvalidDataException(L.Get("Backup.Invalid"));
        using var stream = info.OpenRead();
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static bool Verify(string root, DriverFile package)
    {
        try
        {
            // Treat manifests as untrusted. Never resolve an absolute path, ADS or external link.
            var parts = package.RelativePath.Replace('\\', '/').Split('/');
            if (parts.Length < 2 || parts[0] != "Drivers" ||
                !parts[^1].EndsWith(".inf", StringComparison.OrdinalIgnoreCase) ||
                parts.Any(p => p.Length == 0 || p.EndsWith(' ') || p.EndsWith('.') ||
                    p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    Regex.IsMatch(p, @"^(CON|AUX|NUL|PRN|COM[0-9]|LPT[0-9])\s*(\.|$)", RegexOptions.IgnoreCase))) return false;
            string path = Path.Combine(root, Path.Combine(parts));
            CheckFolder(Path.GetDirectoryName(path)!);
            return Hash(path) == package.Hash;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) { return false; }
    }
}

public static class AppInventory
{
    // Only accept exact WinGet IDs and unambiguous full display names. Keep every uncertain entry.
    public static InstalledApp[] Merge(IEnumerable<InstalledApp> local, string exportJson, string listing)
    {
        using var doc = JsonDocument.Parse(exportJson);
        var packages = new List<InstalledApp>();
        foreach (var source in doc.RootElement.GetProperty("Sources").EnumerateArray())
        {
            var details = source.GetProperty("SourceDetails");
            string origin = details.GetProperty("Name").GetString() ?? "";
            foreach (var package in source.GetProperty("Packages").EnumerateArray())
            {
                string id = package.GetProperty("PackageIdentifier").GetString() ?? "";
                if (id.Length == 0 || origin.Length == 0) throw new InvalidDataException();
                string version = package.TryGetProperty("Version", out var v) ? v.GetString() ?? "" : "";
                packages.Add(new(id, version, id, origin));
            }
        }
        var names = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var ids = packages.Select(a => a.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string line in listing.Split('\n'))
        {
            foreach (Match word in Regex.Matches(line, @"\S+"))
            {
                if (word.Index == 0 || !ids.Contains(word.Value)) continue;
                var name = line[..word.Index].Trim();
                if (!names.TryGetValue(name, out var set)) names[name] = set = new(StringComparer.OrdinalIgnoreCase);
                set.Add(word.Value);
            }
        }
        var result = new List<InstalledApp>();
        var apps = local.ToArray();
        foreach (var group in apps.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
        {
            var candidates = packages.Where(p => names.TryGetValue(group.Key, out var idsForName) &&
                idsForName.Count == 1 && idsForName.Contains(p.Id)).ToArray();
            if (group.Count() == 1 && candidates.Length == 1 &&
                (candidates[0].Version.Length == 0 || candidates[0].Version == group.First().Version))
            {
                result.Add(candidates[0] with { Name = group.Key });
                packages.Remove(candidates[0]);
            }
            else result.AddRange(group);
        }
        return [.. result, .. packages];
    }
}
