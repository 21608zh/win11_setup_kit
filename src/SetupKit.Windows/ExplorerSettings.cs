using System.Runtime.InteropServices;
using SetupKit.Core;

namespace SetupKit.Windows;

internal static class ExplorerSettings
{
    // SSF_SHOWALLOBJECTS and SSF_SHOWEXTENSIONS match bits 0 and 1 of SHELLSTATE.
    // No other flags (including protected operating system files) are written.
    static uint Mask(string id) => id switch
    {
        Catalog.Hidden => 1,
        Catalog.Extensions => 2,
        _ => throw new ArgumentException(nameof(id))
    };

    public static Value Read(string id)
    {
        uint mask = Mask(id);
        // SHGetSetSettings returns void. Verify that it overwrites the requested bit.
        var first = new ShellState();
        var second = new ShellState { Flags = mask };
        SHGetSetSettings(ref first, mask, false);
        SHGetSetSettings(ref second, mask, false);
        if (((first.Flags ^ second.Flags) & mask) != 0) throw new NotSupportedException(L.Get("ShellUnavailable"));
        return new((first.Flags & mask) != 0 ? "on" : "off");
    }

    public static void Write(string id, bool enabled)
    {
        uint mask = Mask(id);
        var state = new ShellState { Flags = enabled ? mask : 0 };
        SHGetSetSettings(ref state, mask, true);
    }

    [StructLayout(LayoutKind.Sequential, Size = 32)]
    struct ShellState { public uint Flags; }

    [DllImport("shell32.dll", ExactSpelling = true)]
    static extern void SHGetSetSettings(ref ShellState settings, uint mask, bool set);
}

public static class DisplaySettings
{
    // Fixed offsets in Win32 DEVMODEW. The frequency is an integer reported by the driver.
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    struct DisplayMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(184)] public uint Frequency;
    }
    [DllImport("user32.dll", ExactSpelling = true)]
    static extern bool EnumDisplaySettingsW(nint device, int mode, ref DisplayMode info);

    public static uint? CurrentHz()
    {
        var mode = new DisplayMode { Size = (ushort)Marshal.SizeOf<DisplayMode>() };
        return EnumDisplaySettingsW(0, -1, ref mode) && mode.Frequency > 1 ? mode.Frequency : null;
    }
}
