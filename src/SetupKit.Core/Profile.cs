using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SetupKit.Core;

public sealed class Profile
{
    public int SchemaVersion => 1;
    public string Name { get; set; } = L.Get("DefaultName");
    public Dictionary<string, object> Preferences { get; } = [];
    public List<string> Checklist { get; } = [];
    public Dictionary<string, string> FolderHints { get; } = [];
    public string? Target(string id) => Preferences.GetValueOrDefault(id) switch
    {
        bool b => b ? "on" : "off",
        string mode => mode,
        _ => null
    };
    public void Set(string id, string target) =>
        Preferences[id] = Catalog.IsToggle(id) ? target == "on" : target;
    public string Export() => JsonSerializer.Serialize(this, Storage.Json);

    public static Profile Parse(string text, out List<string> skipped)
    {
        skipped = [];
        if (text.Length > 65536) throw new InvalidDataException(L.Get("SizeLimit"));
        using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 6 });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var version)
            || version.GetInt32() != 1) throw new InvalidDataException(L.Get("VersionError"));
        var result = new Profile();
        foreach (var item in root.EnumerateObject())
        {
            switch (item.Name)
            {
                case "schemaVersion": break;
                case "name":
                    result.Name = Clean(item.Value, 80);
                    break;
                case "preferences":
                    foreach (var pair in item.Value.EnumerateObject())
                    {
                        var def = Catalog.Find(pair.Name);
                        if (def == null) { skipped.Add(pair.Name); continue; }
                        var target = Catalog.IsToggle(pair.Name) ? (pair.Value.GetBoolean() ? "on" : "off") : pair.Value.GetString();
                        if (target is null || !def.Accepts(target))
                            throw new InvalidDataException(L.Format("InvalidTarget", def.Title));
                        result.Set(pair.Name, target);
                    }
                    break;
                case "checklist":
                    foreach (var entry in item.Value.EnumerateArray())
                    {
                        var id = Clean(entry, 100);
                        if (Catalog.Find(id) == null) { skipped.Add(id); continue; }
                        if (result.Checklist.Contains(id)) throw new InvalidDataException(L.Get("Duplicate"));
                        result.Checklist.Add(id);
                    }
                    break;
                case "folderHints":
                    foreach (var folder in item.Value.EnumerateObject())
                    {
                        if (!Catalog.FolderIds.Contains(folder.Name)) { skipped.Add(folder.Name); continue; }
                        // Untrusted text for display only. Never launch a path from an imported file.
                        result.FolderHints.Add(folder.Name, Clean(folder.Value, 1024));
                    }
                    break;
                default: throw new InvalidDataException(L.Format("Unsupported", item.Name));
            }
        }
        if (result.FolderHints.Count > 0 && !result.Checklist.Contains(Catalog.Folders))
            result.Checklist.Add(Catalog.Folders);
        return result;
    }

    static string Clean(JsonElement element, int limit)
    {
        var value = element.GetString();
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(char.IsControl))
            throw new InvalidDataException(L.Get("InvalidText"));
        return value;
    }
}

public static class Storage
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
        AllowDuplicateProperties = false
    };
    public static void Write(string file, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.UTF8.GetBytes(content));
                stream.Flush(true);
            }
            File.Move(temp, file, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
