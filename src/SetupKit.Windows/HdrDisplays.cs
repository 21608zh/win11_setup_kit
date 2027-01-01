using System.ComponentModel;
using System.Runtime.InteropServices;
using SetupKit.Core;

namespace SetupKit.Windows;

// QueryDisplayConfig uses one active path per target, including cloned displays.
// Only GET requests are used. No display, calibration or profile is changed.
public static class HdrDisplays
{
    const uint ActivePaths = 2;
    const int BufferChanged = 122;

    [StructLayout(LayoutKind.Sequential)]
    struct Endpoint { public uint Low, High, Id; }

    [StructLayout(LayoutKind.Explicit, Size = 72)]
    struct DisplayPath
    {
        [FieldOffset(0)] public Endpoint Source;
        [FieldOffset(20)] public Endpoint Target;
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    struct DisplayMode { public uint Type; }

    [StructLayout(LayoutKind.Sequential)]
    struct Header { public uint Type, Size; public Endpoint Device; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SourceName
    {
        public Header Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct TargetName
    {
        public Header Header;
        public uint Flags, Technology, Edid, Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Friendly;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Monitor;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ColorInfo
    {
        public Header Header;
        public uint Flags, Encoding, Bits, ActiveMode;
    }

    [DllImport("user32.dll")]
    static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")]
    static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DisplayPath[] paths,
        ref uint modeCount, [Out] DisplayMode[] modes, IntPtr topology);
    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo", ExactSpelling = true)]
    static extern int GetName(ref TargetName value);
    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo", ExactSpelling = true)]
    static extern int GetSource(ref SourceName value);
    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo", ExactSpelling = true)]
    static extern int GetColor(ref ColorInfo value);

    static Header Request<T>(uint type, Endpoint device) =>
        new() { Type = type, Size = (uint)Marshal.SizeOf<T>(), Device = device };

    static HdrState Color(Endpoint target)
    {
        // DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2 exposes HDR support and current color mode separately.
        var info = new ColorInfo { Header = Request<ColorInfo>(15, target) };
        if (GetColor(ref info) == 0) return HdrDisplay.Interpret(info.Flags, info.ActiveMode);
        // GET_ADVANCED_COLOR_INFO has the same prefix without the last DWORD.
        info = new ColorInfo { Header = Request<ColorInfo>(9, target) };
        info.Header.Size -= sizeof(uint);
        return GetColor(ref info) == 0 ? HdrDisplay.Interpret(info.Flags, null) : HdrState.Verify;
    }

    static HdrDisplay Describe(DisplayPath path, int index)
    {
        var target = path.Target;
        var name = new TargetName { Header = Request<TargetName>(2, target) };
        var source = new SourceName { Header = Request<SourceName>(1, path.Source) };
        string label = GetName(ref name) == 0 ? name.Friendly : "";
        int number = index + 1;
        if (GetSource(ref source) == 0 && source.Name.StartsWith(@"\\.\DISPLAY", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(source.Name.AsSpan(11), out var n)) number = n;
        string key = $"{target.High}-{target.Low}-{target.Id}-{name.Monitor}";
        return new(key, number, label, Color(target));
    }

    public static HdrDisplay[] Read()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            int code = GetDisplayConfigBufferSizes(ActivePaths, out uint count, out uint modes);
            if (code != 0) throw new Win32Exception(code);
            if (count == 0) return [];
            var paths = new DisplayPath[count];
            code = QueryDisplayConfig(ActivePaths, ref count, paths, ref modes, new DisplayMode[modes], IntPtr.Zero);
            if (code == BufferChanged) continue;
            if (code != 0) throw new Win32Exception(code);
            return paths.Take((int)count).Select(Describe).OrderBy(d => d.Number).ToArray();
        }
        throw new Win32Exception(BufferChanged);
    }
}
