using Microsoft.Win32;

namespace SetupKit.Windows;

public enum AppCpu { Unknown, X86, X64 }
public enum RuntimeState { Detected, NotDetected, Unknown }
public record RuntimeCheck(RuntimeState State, string Version = "");

public static class VisualCpp
{
    public const string Help = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist";
    public static string Download(AppCpu cpu) => cpu switch
    {
        AppCpu.X86 => "https://aka.ms/vc14/vc_redist.x86.exe",
        AppCpu.X64 => "https://aka.ms/vc14/vc_redist.x64.exe",
        _ => throw new ArgumentOutOfRangeException(nameof(cpu))
    };

    public static RuntimeCheck Check(AppCpu cpu)
    {
        if (cpu is not (AppCpu.X86 or AppCpu.X64)) return new(RuntimeState.Unknown);
        var path = @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\" + cpu.ToString().ToLowerInvariant();
        return Combine(new[] { RegistryView.Registry32, RegistryView.Registry64 }.Select(view =>
        {
            try
            {
                using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = machine.OpenSubKey(path, writable: false);
                if (key == null || key.GetValue("Installed") is 0) return new RuntimeCheck(RuntimeState.NotDetected);
                var version = (key.GetValue("Version") as string)?.TrimStart('v', 'V');
                if (key.GetValue("Installed") is 1 && Version.TryParse(version, out var parsed) && parsed.Major == 14)
                    return new RuntimeCheck(RuntimeState.Detected, parsed.ToString());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            return new RuntimeCheck(RuntimeState.Unknown);
        }));
    }

    public static RuntimeCheck Combine(IEnumerable<RuntimeCheck> views) =>
        views.OrderByDescending(r => r.State == RuntimeState.Detected)
            .ThenByDescending(r => r.State == RuntimeState.Unknown)
            .ThenByDescending(r => Version.TryParse(r.Version, out var v) ? v : null)
            .FirstOrDefault() ?? new(RuntimeState.Unknown);

    // Read a bounded part of the PE header. Do not load the image or follow its imports.
    public static AppCpu Architecture(Stream stream)
    {
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (stream.Length < 64 || reader.ReadUInt16() != 0x5A4D) return AppCpu.Unknown;
        stream.Position = 0x3c;
        int pe = reader.ReadInt32();
        if (pe < 64 || pe > stream.Length - 24) return AppCpu.Unknown;
        stream.Position = pe;
        if (reader.ReadUInt32() != 0x4550) return AppCpu.Unknown;
        ushort machine = reader.ReadUInt16();
        stream.Position = pe + 20L;
        ushort size = reader.ReadUInt16();
        ushort flags = reader.ReadUInt16();
        if ((flags & 0x2002) != 2 || size < 112 || pe + 24L + size > stream.Length) return AppCpu.Unknown;
        ushort magic = reader.ReadUInt16();
        if (machine == 0x8664 && magic == 0x20b) return AppCpu.X64;
        if (machine != 0x14c || magic != 0x10b) return AppCpu.Unknown;
        // Managed AnyCPU executables can use the same machine field as native x86.
        stream.Position = pe + 24L + 92;
        if (reader.ReadUInt32() > 14)
        {
            if (size < 216) return AppCpu.Unknown;
            stream.Position = pe + 24L + 96 + 14 * 8;
            if (reader.ReadUInt32() != 0) return AppCpu.Unknown;
        }
        return AppCpu.X86;
    }
}
