using Microsoft.Win32;
using SetupKit.Core;
using System.Runtime.InteropServices;

namespace SetupKit.Windows;

public static class ReleasePlatform
{
    public static ReleaseInfo Read()
    {
        bool? client = null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key?.GetValue("InstallationType") is string type && type.Length > 0)
                client = type.Equals("Client", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return new(Environment.OSVersion.Version.Build, RuntimeInformation.OSArchitecture,
            RuntimeInformation.ProcessArchitecture, client);
    }
}
