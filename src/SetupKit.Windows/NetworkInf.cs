using System.Runtime.InteropServices;
using System.Text;

namespace SetupKit.Windows;

// Ask SetupAPI to check the signed INF for the actual device on the running OS.
// Building a compatible list does not stage or install a driver.
internal static class NetworkInf
{
    static readonly Guid Net = new("4D36E972-E325-11CE-BFC1-08002BE10318");
    const uint Compatible = 2;
    const uint SingleInf = 0x00010000;
    const uint QuietInstall = 0x00800000;
    const string Api = "setupapi.dll";

    internal static InfCheck Inspect(string file, string instance)
    {
        if (file.Length >= 260 || !SetupDiGetINFClassW(file, out var category, new StringBuilder(256), 256, out _) ||
            category != Net) return new(DriverIssue.Class);
        var signer = new Signer { Size = Marshal.SizeOf<Signer>() };
        if (!SetupVerifyInfFileW(file, 0, ref signer) || string.IsNullOrWhiteSpace(signer.Name) ||
            string.IsNullOrWhiteSpace(signer.Catalog)) return new(DriverIssue.Signature);
        string catalog = Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileName(signer.Catalog));
        if (!catalog.EndsWith(".cat", StringComparison.OrdinalIgnoreCase) || !File.Exists(catalog) ||
            File.GetAttributes(catalog).HasFlag(FileAttributes.ReparsePoint)) return new(DriverIssue.Signature);

        var set = SetupDiCreateDeviceInfoList(0, 0);
        if (set == -1) return new(DriverIssue.Unreadable);
        try
        {
            var device = new Device { Size = Marshal.SizeOf<Device>() };
            var options = new Parameters { Size = Marshal.SizeOf<Parameters>() };
            if (!SetupDiOpenDeviceInfoW(set, instance, 0, 0, ref device) ||
                !SetupDiGetDeviceInstallParamsW(set, ref device, ref options)) return new(DriverIssue.Unreadable);
            options.Flags |= SingleInf | QuietInstall;
            options.Path = file;
            if (!SetupDiSetDeviceInstallParamsW(set, ref device, ref options) ||
                !SetupDiBuildDriverInfoList(set, ref device, Compatible)) return new(DriverIssue.Incompatible);
            try
            {
                var driver = new Driver { Size = Marshal.SizeOf<Driver>() };
                if (!SetupDiEnumDriverInfoW(set, ref device, Compatible, 0, ref driver))
                    return new(DriverIssue.Incompatible);
                ulong v = driver.Version;
                string version = $"{v >> 48}.{(v >> 32) & 65535}.{(v >> 16) & 65535}.{v & 65535}";
                return new(DriverIssue.None, signer.Name, driver.Provider, version);
            }
            finally { SetupDiDestroyDriverInfoList(set, ref device, Compatible); }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Signer
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Catalog;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Version;
        public uint Score;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Device
    {
        public int Size;
        public Guid Class;
        public uint DevInst;
        public nuint Reserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Parameters
    {
        public int Size;
        public uint Flags, FlagsEx;
        public nint Parent, Handler, Context, Queue, ClassReserved;
        public uint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Path;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Driver
    {
        public int Size, Type;
        public nuint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Manufacturer;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Provider;
        public System.Runtime.InteropServices.ComTypes.FILETIME Date;
        public ulong Version;
    }

    [DllImport(Api, CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern bool SetupDiGetINFClassW(string file, out Guid id, StringBuilder name, int length, out int needed);
    [DllImport(Api, CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern bool SetupVerifyInfFileW(string file, nint platform, ref Signer info);
    [DllImport(Api)] static extern nint SetupDiCreateDeviceInfoList(nint category, nint owner);
    [DllImport(Api, CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern bool SetupDiOpenDeviceInfoW(nint set, string id, nint owner, int flags, ref Device dev);
    [DllImport(Api, ExactSpelling = true)] static extern bool SetupDiGetDeviceInstallParamsW(nint set, ref Device dev, ref Parameters options);
    [DllImport(Api, ExactSpelling = true)] static extern bool SetupDiSetDeviceInstallParamsW(nint set, ref Device dev, ref Parameters options);
    [DllImport(Api)] static extern bool SetupDiBuildDriverInfoList(nint set, ref Device dev, uint type);
    [DllImport(Api, ExactSpelling = true)] static extern bool SetupDiEnumDriverInfoW(nint set, ref Device dev, uint type, uint index, ref Driver info);
    [DllImport(Api)] static extern bool SetupDiDestroyDriverInfoList(nint set, ref Device dev, uint type);
    [DllImport(Api)] static extern bool SetupDiDestroyDeviceInfoList(nint set);
}
