using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using SetupKit.Core;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("SetupKit.Tests")]

namespace SetupKit.Windows;

public record FolderVolume(string Serial, string Label, long Free);

public interface IFolderPlatform
{
    string Current(string id);
    FolderVolume Volume(string path);
    void Check(string id, string source, string target);
    void Redirect(string id, string target);
}

public sealed class FolderPlatform : IFolderPlatform
{
    static KnownFolder Folder(string id) => FolderMigration.Supported(id)
        ? KnownFolder.All.Single(f => f.Id == id) : throw new ArgumentException(nameof(id));

    public string Current(string id) => Folder(id).Location() ?? throw new IOException(L.Get("MissingFolder"));

    public FolderVolume Volume(string path)
    {
        string root = Path.GetPathRoot(path)!;
        var drive = new DriveInfo(root);
        var name = new StringBuilder(1024);
        if (drive.DriveType != DriveType.Fixed || !drive.IsReady || drive.DriveFormat != "NTFS" ||
            QueryDosDevice(root[..2], name, name.Capacity) == 0 ||
            !name.ToString().StartsWith(@"\Device\HarddiskVolume", StringComparison.OrdinalIgnoreCase))
            throw new IOException(L.Get("Move.Disk"));
        if (!GetVolumeInformation(root, null, 0, out uint serial, out _, out _, null, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return new(serial.ToString("X8"), drive.VolumeLabel, drive.AvailableFreeSpace);
    }

    public void Check(string id, string source, string target)
    {
        var manager = Manager();
        manager.GetFolder(Folder(id).Guid, out var folder);
        folder.GetRedirectionCapabilities(out uint flags);
        if ((flags & 1) == 0 || (flags & 0xfff00) != 0)
            throw new IOException(L.Get("Move.Policy"));

        bool Overlaps(string path) => FolderMigration.Overlap(source, path) || FolderMigration.Overlap(target, path);
        foreach (var other in KnownFolder.All.Where(f => f.Id != id))
        {
            if (other.Location() is not string path || Overlaps(path))
                throw new IOException(L.Get("Move.Overlap"));
        }
        foreach (var kind in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData })
        {
            string path = Environment.GetFolderPath(kind);
            if (path.Length > 0 && Overlaps(path)) throw new IOException(L.Get("Move.Overlap"));
        }
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (FolderMigration.Contains(source, home) || FolderMigration.Contains(target, home))
            throw new IOException(L.Get("Move.Overlap"));

        foreach (string path in SyncRoots())
            if (!string.IsNullOrWhiteSpace(path) && (!Path.IsPathFullyQualified(path) || Overlaps(path)))
                throw new IOException(L.Get("Move.Sync"));
    }

    static IEnumerable<string> SyncRoots()
    {
        foreach (string name in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
            yield return Environment.GetEnvironmentVariable(name) ?? "";
        using var accounts = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive\Accounts");
        foreach (string key in accounts?.GetSubKeyNames() ?? [])
        {
            using var account = accounts!.OpenSubKey(key);
            if (account?.GetValue("UserFolder") is string path) yield return path;
            else if (account?.GetValue("UserEmail") is string) throw new IOException(L.Get("Move.Sync"));
        }

        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var providers = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager");
            foreach (string key in providers?.GetSubKeyNames() ?? [])
            {
                using var roots = providers!.OpenSubKey(key + @"\UserSyncRoots");
                foreach (string name in roots?.GetValueNames() ?? [])
                    if (roots!.GetValue(name) is string path) yield return path;
            }
        }
    }

    static IKnownFolderManager Manager() => (IKnownFolderManager)Activator.CreateInstance(
        Type.GetTypeFromCLSID(new Guid("4DF0C730-DF9D-4AE3-9153-AA6B82E9795A"), true)!)!;

    internal delegate int ShellRedirect(in Guid id, nint owner, uint flags, string path,
        uint count, nint exclusions, out nint error);

    public void Redirect(string id, string target) => RedirectAndCheck(id, target, Manager().Redirect);

    internal static void RedirectAndCheck(string id, string target, ShellRedirect call)
    {
        Guid guid = Folder(id).Guid;
        // No shell copy, delete, ownership or ACL flags. CHECK_ONLY tests completion, not eligibility.
        Run(0);
        Run(0x10);
        void Run(uint flags)
        {
            int hr = call(guid, 0, flags, target, 0, 0, out var error);
            try
            {
                if (hr != 0)
                    throw new IOException($"{L.Get("Move.Uncertain")} (0x{hr:X8}) {Marshal.PtrToStringUni(error)}");
            }
            finally { Marshal.FreeCoTaskMem(error); }
        }
    }

    // Unused slots preserve the original IUnknown vtable order from ShObjIdl_core.h.
    [ComImport, Guid("8BE2D872-86AA-4d47-B776-32CCA40C7018"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IKnownFolderManager
    {
        void FolderIdFromCsidl();
        void FolderIdToCsidl();
        void GetFolderIds();
        void GetFolder(in Guid id, out IKnownFolder folder);
        void GetFolderByName();
        void RegisterFolder();
        void UnregisterFolder();
        void FindFolderFromPath();
        void FindFolderFromIDList();
        [PreserveSig]
        int Redirect(in Guid id, nint owner, uint flags, [MarshalAs(UnmanagedType.LPWStr)] string path,
            uint count, nint exclusions, out nint error);
    }

    [ComImport, Guid("3AA7AF7E-9B36-420c-A8E3-F77D4674A488"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IKnownFolder
    {
        void GetId();
        void GetCategory();
        void GetShellItem();
        void GetPath();
        void SetPath();
        void GetIDList();
        void GetFolderType();
        void GetRedirectionCapabilities(out uint flags);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint QueryDosDevice(string name, StringBuilder target, int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetVolumeInformation(string root, StringBuilder? name, int size, out uint serial,
        out uint maxLength, out uint flags, StringBuilder? fileSystem, int length);
}
