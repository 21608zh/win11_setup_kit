namespace SetupKit.Core;

public enum Scene { Everyday, Gaming, Quiet, Laptop }

public record Preset(Scene Scene, Profile Profile, bool Custom, bool Invalid)
{
    public string Title => L.Get($"Scene.{Scene}");
    public string Icon => Scene switch
    {
        Scene.Gaming => "\uE7FC",
        Scene.Quiet => "\uE74F",
        Scene.Laptop => "\uE7F8",
        _ => "\uE9D5"
    };
    public bool CanReset => Custom || Invalid;
    public string Badge => L.Get(Invalid ? "PresetInvalid" : Custom ? "PresetCustom" : "PresetBuiltIn");
    public bool Matches(string query) => L.Index([$"Scene.{Scene}"]).Contains(query, StringComparison.OrdinalIgnoreCase)
        || Catalog.All.Any(item => (Profile.Preferences.ContainsKey(item.Id) || Profile.Checklist.Contains(item.Id))
            && item.Matches(query));
    public string Summary => string.Join("   ·   ", Catalog.All
        .Where(item => Profile.Preferences.ContainsKey(item.Id) || Profile.Checklist.Contains(item.Id))
        .Select(item => Profile.Target(item.Id) is string mode ? $"{item.Title} → {Guide.Label(mode)}" : item.Title));
}

// Presets are editable checklist templates. Loading one never invokes a system operation.
public sealed class PresetLibrary(string directory)
{
    string FileFor(Scene scene) => Path.Combine(directory, scene + ".json");

    public static Profile BuiltIn(Scene scene)
    {
        var p = new Profile { Name = L.Get($"Scene.{scene}") };
        switch (scene)
        {
            case Scene.Everyday:
                p.Set(Catalog.Extensions, "on");
                p.Checklist.AddRange([Catalog.Folders, Catalog.DefaultApps, "apps.startup", Catalog.StorageSense]);
                break;
            case Scene.Gaming:
                p.Set(Catalog.AC, "bestPerformance");
                p.Set(Catalog.Mouse, "off");
                p.Checklist.AddRange(["gaming.mode", Catalog.Refresh, Catalog.Captures]);
                break;
            case Scene.Quiet:
                p.Set(Catalog.Warning, "off");
                p.Set(Catalog.Uac, "off");
                p.Checklist.AddRange(["notifications.reviewWindowsTips", "notifications.apps", "widgets.hideTaskbarEntry"]);
                break;
            case Scene.Laptop:
                p.Set(Catalog.AC, "balanced");
                p.Set(Catalog.DC, "bestEfficiency");
                p.Checklist.AddRange(["apps.startup", Catalog.StorageSense, Catalog.Refresh]);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(scene));
        }
        return p;
    }

    public Preset Load(Scene scene)
    {
        var file = FileFor(scene);
        if (!File.Exists(file)) return new(scene, BuiltIn(scene), false, false);
        try
        {
            if (new FileInfo(file).Length > 65536) throw new InvalidDataException();
            var profile = Profile.Parse(File.ReadAllText(file), out var unknown);
            if (unknown.Count > 0 || profile.Checklist.Count + profile.Preferences.Count == 0)
                throw new InvalidDataException();
            profile.Name = L.Get($"Scene.{scene}");
            return new(scene, profile, true, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
            or System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return new(scene, BuiltIn(scene), false, true);
        }
    }

    public void Save(Scene scene, Profile profile)
    {
        if (profile.Checklist.Count + profile.Preferences.Count == 0)
            throw new InvalidOperationException(L.Get("PickFirst"));
        Storage.Write(FileFor(scene), profile.Export());
    }

    public void Reset(Scene scene) => File.Delete(FileFor(scene));
}
