using Microsoft.Win32;
using SetupKit.Core;
using System.IO;
using System.Text.Json;

namespace SetupKit.App;

public record DisplayPreferences(string Language, string Theme)
{
    public static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Win11SetupKit");
    static string FileName(string directory) => Path.Combine(directory, "preferences.json");

    public static DisplayPreferences Load(string directory, out bool invalid)
    {
        invalid = false;
        try
        {
            if (File.Exists(FileName(directory)))
            {
                var saved = JsonSerializer.Deserialize<DisplayPreferences>(File.ReadAllText(FileName(directory)), Storage.Json);
                if (saved is { Language: "zh-CN" or "en", Theme: "light" or "dark" }) return saved;
                invalid = true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            invalid = true;
        }
        bool dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is 0;
        return new("zh-CN", dark ? "dark" : "light");
    }

    public void Save(string directory) =>
        Storage.Write(FileName(directory), JsonSerializer.Serialize(this, Storage.Json));
}
