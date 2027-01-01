using System.Text.Json;
using System.Text.Json.Serialization;

namespace SetupKit.Core;

public enum SoftwareGroup { Gaming, Office, Development }

public sealed record SoftwareList(int Schema, InstalledApp[] Packages)
{
    // Portable lists carry package metadata only. No installer arguments, URLs or paths.
    static readonly JsonSerializerOptions Format = new(Storage.Json)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 5
    };
    const int MaxBytes = 4 * 1024 * 1024;
    public static bool Supported(InstalledApp? item) => item is
        { Name.Length: > 0 and <= 200, Source: not null, Id: not null, Version: not null } &&
        !string.IsNullOrWhiteSpace(item.Name) && !item.Name.Any(c => char.IsControl(c) ||
            char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) && AppRestore.Valid(item);

    static InvalidDataException Invalid() => new(L.Get("Lists.Invalid"));

    public static SoftwareList Create(IEnumerable<InstalledApp> items)
    {
        var apps = items.ToArray();
        if (apps.Length is 0 or > 2000 || !apps.All(Supported)) throw Invalid();
        return new(1, apps.DistinctBy(a => (AppRestore.Key(a), a.Version)).ToArray());
    }

    public static SoftwareList Read(string file)
    {
        using var stream = File.OpenRead(file);
        if (stream.Length > MaxBytes) throw Invalid();
        var data = JsonSerializer.Deserialize<SoftwareList>(stream, Format);
        return data is { Schema: 1, Packages: not null } ? Create(data.Packages) : throw Invalid();
    }

    public void Save(string file)
    {
        var json = JsonSerializer.Serialize(Create(Packages), Format);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxBytes) throw Invalid();
        Storage.Write(file, json);
    }
}

// The original casing travels with the selected version for WinGet --exact.
public sealed record PackageVersion(InstalledApp App, SoftwareGroup[] Groups)
{
    public string Version => App.Version == "" ? L.Get("Lists.Latest") : App.Version;
    public string Label => Version + "  ·  " + string.Join(" / ", Groups.Select(g => L.Get("Ui.List" + g)));
}

public sealed class PackageDifference
{
    public PackageVersion[] Versions { get; }
    public PackageVersion? Selected { get; set; }
    public bool Conflict => Versions.Length > 1;
    public string Name => Versions[0].App.Name;
    public string Package => $"{Versions[0].App.Source}  ·  {Versions[0].App.Id}";
    public string Summary => string.Join("    /    ", Versions.Select(v => v.Label));

    PackageDifference(PackageVersion[] versions)
    {
        Versions = versions;
        if (!Conflict) Selected = versions[0];
    }

    public static PackageDifference[] Compare(IEnumerable<KeyValuePair<SoftwareGroup, SoftwareList>> lists) =>
        lists.SelectMany(pair => pair.Value.Packages.Select(app => (pair.Key, App: app)))
            .GroupBy(item => AppRestore.Key(item.App))
            .Select(group => new PackageDifference(group.GroupBy(i => i.App.Version)
                .Select(v => new PackageVersion(v.First().App, v.Select(a => a.Key).Distinct().ToArray())).ToArray()))
            .OrderByDescending(d => d.Conflict).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    public static SoftwareList Merge(IEnumerable<PackageDifference> differences)
    {
        var items = differences.Select(d => d.Selected != null && d.Versions.Contains(d.Selected)
            ? d.Selected.App : throw new InvalidOperationException(L.Get("Lists.Resolve"))).ToArray();
        if (items.DistinctBy(AppRestore.Key).Count() != items.Length)
            throw new InvalidOperationException(L.Get("Lists.Resolve"));
        return SoftwareList.Create(items);
    }
}
