using System.Collections;
using System.Globalization;
using System.Resources;

namespace SetupKit.Core;

public static class L
{
    static readonly ResourceManager Strings = new("SetupKit.Core.Strings", typeof(L).Assembly);
    static readonly CultureInfo Chinese = CultureInfo.InvariantCulture;
    static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
    static CultureInfo language = Chinese;

    public static bool IsEnglish
    {
        get => language == English;
        set => language = value ? English : Chinese;
    }

    static string Read(string key, CultureInfo culture) =>
        Strings.GetString(key, culture) ?? throw new MissingManifestResourceException(key);
    public static string Get(string key) => Read(key, language);
    public static string Format(string key, params object[] values) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), values);

    public static IEnumerable<string> InterfaceKeys =>
        Strings.GetResourceSet(Chinese, true, false)!.Cast<DictionaryEntry>()
            .Select(e => (string)e.Key).Where(k => k.StartsWith("Ui.", StringComparison.Ordinal));

    internal static string Index(string[] keys) =>
        string.Join(" ", keys.Select(k => Read(k, Chinese) + " " + Read(k, English)));

    public static string ChecklistName(string name)
    {
        foreach (var key in Enum.GetNames<Scene>().Select(s => "Scene." + s).Prepend("DefaultName"))
            if (name == Read(key, Chinese) || name == Read(key, English)) return Get(key);
        return name;
    }

    // v0.1.x snapshots contain rendered text. Preserve OS error details and user data verbatim.
    public static string LocalizeMessage(string message)
    {
        string[] keys = ["SavedOriginal", "Restoring", "Verified", "UndoFailed", "Recovered",
            "Rejected", "Unexpected", "CannotRead", "Windows11", "UnknownMouse", "BatteryError",
            "NoBattery", "UnsupportedMode", "ManualPower", "MissingFolder", "SoundUnavailable", "ShellUnavailable"];
        var source = IsEnglish ? Chinese : English;
        foreach (var key in keys)
        {
            var prefix = Read(key, source);
            if (message.StartsWith(prefix, StringComparison.Ordinal))
                return Get(key) + message[prefix.Length..];
        }
        return message;
    }
}
