using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SetupKit.Core;

namespace SetupKit.Windows;

public sealed class WindowsSettings : ISettings
{
    readonly ISoundEvents sounds;
    public WindowsSettings() : this(new UserSoundEvents()) { }
    public WindowsSettings(ISoundEvents sounds) => this.sounds = sounds;

    static readonly Dictionary<string, Guid> Modes = new()
    {
        ["bestEfficiency"] = new("961cc777-2547-4f9d-8174-7d86181b8a7a"),
        ["balanced"] = Guid.Empty,
        ["bestPerformance"] = new("ded574b5-45a0-4f42-8737-46345c09c238")
    };

    public Value Read(string id)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            throw new NotSupportedException(L.Get("Windows11"));
        if (Catalog.IsSound(id))
        {
            var sound = sounds.Read(SoundEvent(id));
            return new(sound.Path.Length == 0 ? "off" : "on", Sound: sound);
        }
        if (id is Catalog.Extensions or Catalog.Hidden) return ExplorerSettings.Read(id);
        if (id == Catalog.Mouse)
        {
            int[] data = new int[3];
            if (!SystemParametersInfoW(3, 0, data, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (data[2] is < 0 or > 2) throw new NotSupportedException(L.Get("UnknownMouse"));
            return new(data[2] == 0 ? "off" : "on", data[0], data[1], data[2]);
        }
        if (id != Catalog.AC && id != Catalog.DC) throw new ArgumentException(nameof(id));
        if (id == Catalog.DC)
        {
            if (!GetSystemPowerStatus(out var status) || status.BatteryFlag == 255)
                throw new NotSupportedException(L.Get("BatteryError"));
            if ((status.BatteryFlag & 128) != 0) throw new NotSupportedException(L.Get("NoBattery"));
        }
        try
        {
            Guid guid;
            Check(id == Catalog.AC ? PowerGetUserConfiguredACPowerMode(out guid) : PowerGetUserConfiguredDCPowerMode(out guid));
            string? mode = Modes.FirstOrDefault(x => x.Value == guid).Key;
            return new(mode ?? throw new NotSupportedException(L.Get("UnsupportedMode")));
        }
        catch (EntryPointNotFoundException) { throw new NotSupportedException(L.Get("ManualPower")); }
    }

    public void Write(string id, Value value)
    {
        switch (id)
        {
            case Catalog.Warning:
            case Catalog.Uac:
                if (value.Sound == null || (value.Mode == "off") != (value.Sound.Path.Length == 0))
                    throw new InvalidOperationException(L.Get("InvalidChange"));
                sounds.Write(SoundEvent(id), value.Sound);
                break;
            case Catalog.Extensions:
            case Catalog.Hidden:
                ExplorerSettings.Write(id, value.Mode == "on");
                break;
            case Catalog.Mouse:
                if (!SystemParametersInfoW(4, 0, [value.Threshold1, value.Threshold2, value.Acceleration], 3))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                break;
            case Catalog.AC: Check(PowerSetUserConfiguredACPowerMode(Modes[value.Mode])); break;
            case Catalog.DC: Check(PowerSetUserConfiguredDCPowerMode(Modes[value.Mode])); break;
            default: throw new ArgumentException(nameof(id));
        }
    }

    static string SoundEvent(string id) => id switch
    {
        Catalog.Warning => "SystemExclamation",
        Catalog.Uac => "WindowsUAC",
        _ => throw new ArgumentException(nameof(id))
    };

    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int index);

    public static bool? HasBattery() => GetSystemPowerStatus(out var status) && status.BatteryFlag != 255
        ? (status.BatteryFlag & 128) == 0 : null;

    public static GuideContext ReadGuideContext()
    {
        const string explorer = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer";
        const string system = @"SOFTWARE\Policies\Microsoft\Windows\System";
        static object? ReadPolicy(RegistryKey hive, string path, string name)
        {
            try
            {
                using var key = hive.OpenSubKey(path, writable: false);
                return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                return null;
            }
        }

        return new(Environment.OSVersion.Version.Build,
            ReadPolicy(Registry.LocalMachine, explorer, "SettingsPageVisibility") as string,
            ReadPolicy(Registry.CurrentUser, explorer, "SettingsPageVisibility") as string,
            ReadPolicy(Registry.LocalMachine, system, "AllowClipboardHistory") is 0,
            ReadPolicy(Registry.LocalMachine, system, "AllowCrossDeviceClipboard") is 0,
            GetSystemMetrics(80)); // SM_CMONITORS counts visible displays.
    }

    public static ProcessStartInfo PageCommand(Entry entry, int? build = null)
    {
        if (entry.Page.Length == 0 || !ReferenceEquals(Catalog.Find(entry.Id), entry))
            throw new ArgumentException(nameof(entry));
        var control = Path.Combine(Environment.SystemDirectory, "control.exe");
        var page = new GuideContext(build ?? Environment.OSVersion.Version.Build).PageFor(entry);
        return page switch
        {
            "sound-events" => new ProcessStartInfo(control, "mmsys.cpl,,2"),
            "workspaces-guide" => new ProcessStartInfo(OptionalTools.Workspaces) { UseShellExecute = true },
            "folder-options" => new ProcessStartInfo(control, "folders"),
            _ => new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true }
        };
    }

    public static void OpenPage(Entry entry) => Process.Start(PageCommand(entry));

    static void Check(uint code)
    {
        if (code != 0) throw new Win32Exception((int)code);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PowerStatus
    {
        public byte Line, BatteryFlag, Percent, Saver;
        public int Remaining, Full;
    }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus status);
    [DllImport("powrprof.dll")] static extern uint PowerGetUserConfiguredACPowerMode(out Guid mode);
    [DllImport("powrprof.dll")] static extern uint PowerGetUserConfiguredDCPowerMode(out Guid mode);
    [DllImport("powrprof.dll")] static extern uint PowerSetUserConfiguredACPowerMode(in Guid mode);
    [DllImport("powrprof.dll")] static extern uint PowerSetUserConfiguredDCPowerMode(in Guid mode);
    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
    static extern bool SystemParametersInfoW(uint action, uint param, [In, Out] int[] values, uint flags);
}

public record KnownFolder(string Id, Guid Guid)
{
    public string Name => L.Get(Id);
    public static readonly KnownFolder[] All = [
        new("Desktop",new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641")),
        new("Documents",new("FDD39AD0-238F-46AF-ADB4-6C85480369C7")),
        new("Downloads",new("374DE290-123F-4565-9164-39C4925E467B")),
        new("Music",new("4BD8D571-6D19-48D3-BE97-422220080E43")),
        new("Pictures",new("33E28130-4E1E-4676-835A-98395C3BC3BB")),
        new("Videos",new("18989B1D-99B5-455B-841C-AB7C74E4DDFC"))
    ];
    public string? Location()
    {
        // KF_FLAG_DONT_VERIFY avoids creating folders or touching redirected network shares.
        int hr = SHGetKnownFolderPath(Guid, 0x4000, IntPtr.Zero, out var path);
        try { return hr < 0 ? null : Marshal.PtrToStringUni(path); }
        finally { Marshal.FreeCoTaskMem(path); }
    }
    public void Open()
    {
        var path = Location();
        if (path is null || !Directory.Exists(path)) throw new DirectoryNotFoundException(L.Get("MissingFolder"));
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);
}
