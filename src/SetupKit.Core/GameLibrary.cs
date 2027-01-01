using System.Text.Json;
using System.Text.Json.Serialization;

namespace SetupKit.Core;

public enum GraphicsChoice { System, Saving, Performance }
public enum WindowChoice { Default, Exclude }

public record GameProfile(string File, GraphicsChoice Gpu = GraphicsChoice.System,
    WindowChoice Windowed = WindowChoice.Default, string Before = "", string After = "")
{
    [JsonIgnore]
    public bool Exists => LocalExe(File) && System.IO.File.Exists(File);
    public static bool LocalExe(string? file) =>
        !string.IsNullOrWhiteSpace(file) && file.Length is > 6 and <= 1024 &&
        char.IsAsciiLetter(file[0]) && file[1] == ':' && file[2] == '\\' &&
        !file[2..].Contains(':') && !file.Any(char.IsControl) &&
        file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Path.GetFullPath(file), file, StringComparison.OrdinalIgnoreCase);

    public static string GpuAdvice(int? count) => count switch
    {
        > 1 => L.Format("Game.Multiple", count.Value),
        1 => L.Get("Game.Single"),
        _ => L.Get("Game.Unknown")
    };
}

// Local notes are never used as launch arguments or included in a portable checklist.
public sealed class GameLibrary(string directory)
{
    readonly string path = Path.Combine(directory, "games.json");
    static readonly JsonSerializerOptions Format = new(Storage.Json)
    {
        MaxDepth = 4,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    static void Validate(GameProfile[]? items)
    {
        if (items == null || items.Length > 256 || items.Any(p => p == null || !GameProfile.LocalExe(p.File) ||
            p.Before == null || p.After == null || p.Before.Length > 500 || p.After.Length > 500 ||
            !Enum.IsDefined(p.Gpu) || !Enum.IsDefined(p.Windowed)) ||
            items.DistinctBy(p => p.File, StringComparer.OrdinalIgnoreCase).Count() != items.Length)
            throw new InvalidDataException(L.Get("Game.ReadFailed"));
    }

    public GameProfile[] Read()
    {
        if (!File.Exists(path)) return [];
        using var stream = File.OpenRead(path);
        if (stream.Length > 4 * 1024 * 1024) throw new InvalidDataException();
        var items = JsonSerializer.Deserialize<GameProfile[]>(stream, Format);
        Validate(items);
        return items!;
    }

    public void Save(GameProfile item, string? previous = null)
    {
        if (!item.Exists) throw new FileNotFoundException(L.Get("Game.Missing"));
        var items = Read().Where(g => !string.Equals(g.File, previous ?? item.File, StringComparison.OrdinalIgnoreCase))
            .Append(item).ToArray();
        Validate(items);
        Storage.Write(path, JsonSerializer.Serialize(items, Format));
    }
}
