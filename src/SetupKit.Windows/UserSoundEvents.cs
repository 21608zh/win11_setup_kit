using Microsoft.Win32;
using SetupKit.Core;
using System.Runtime.InteropServices;

namespace SetupKit.Windows;

public interface ISoundEvents
{
    SoundMapping Read(string eventName);
    void Write(string eventName, SoundMapping mapping);
}

// Only change the current per-user mapping. Never edit the scheme defaults, UAC policy or volume.
internal sealed class UserSoundEvents : ISoundEvents
{
    const string Schemes = @"AppEvents\Schemes";
    static string KeyPath(string name) => name is "SystemExclamation" or "WindowsUAC"
        ? $@"{Schemes}\Apps\.Default\{name}" : throw new ArgumentException(nameof(name));

    static Exception Unavailable() => new NotSupportedException(L.Get("SoundUnavailable"));

    static string ReadString(RegistryKey key)
    {
        if (key.GetValue(null, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string raw ||
            key.GetValueKind("") is not (RegistryValueKind.String or RegistryValueKind.ExpandString))
            throw Unavailable();
        return raw;
    }

    static bool LocalWave(string raw)
    {
        var file = Environment.ExpandEnvironmentVariables(raw);
        return file.Length > 3 && char.IsAsciiLetter(file[0]) && file[1] == ':' && file[2] == '\\'
            && file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) && !file.Contains('\0');
    }

    public SoundMapping Read(string eventName)
    {
        var path = KeyPath(eventName);
        using var scheme = Registry.CurrentUser.OpenSubKey(Schemes) ?? throw Unavailable();
        using var current = Registry.CurrentUser.OpenSubKey(path + @"\.Current") ?? throw Unavailable();
        using var defaults = Registry.CurrentUser.OpenSubKey(path + @"\.Default") ?? throw Unavailable();
        var raw = ReadString(current);
        var fallback = ReadString(defaults);
        var expandable = current.GetValueKind("") == RegistryValueKind.ExpandString;
        if ((raw.Length != 0 && !LocalWave(raw)) || !LocalWave(fallback)) throw Unavailable();
        return new(raw, expandable, ReadString(scheme), expandable ? fallback : Environment.ExpandEnvironmentVariables(fallback));
    }

    public void Write(string eventName, SoundMapping mapping)
    {
        var live = Read(eventName);
        if (live.Scheme != mapping.Scheme || live.Expandable != mapping.Expandable ||
            live.DefaultPath != mapping.DefaultPath || (live.Path.Length == 0) == (mapping.Path.Length == 0))
            throw new InvalidOperationException(L.Get("Conflict"));
        if (mapping.Path.Length > 0 && !LocalWave(mapping.Path)) throw Unavailable();

        using var key = Registry.CurrentUser.OpenSubKey(KeyPath(eventName) + @"\.Current", true) ?? throw Unavailable();
        if (ReadString(key) != live.Path) throw new InvalidOperationException(L.Get("Conflict"));
        key.SetValue("", mapping.Path, mapping.Expandable ? RegistryValueKind.ExpandString : RegistryValueKind.String);
        // Broadcast WM_SETTINGCHANGE without a pointer, so other processes can refresh asynchronously.
        SendNotifyMessageW(0xffff, 0x001a, 0, 0);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern bool SendNotifyMessageW(nint window, uint message, nuint wParam, nint lParam);
}
