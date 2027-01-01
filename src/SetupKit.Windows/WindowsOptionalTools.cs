using Microsoft.Win32;
using SetupKit.Core;
using System.Text.Json;

namespace SetupKit.Windows;

public sealed class WindowsOptionalTools : IOptionalTools
{
    public HdrDisplay[] Displays() => HdrDisplays.Read();
    public void OpenCalibration() => SetupPlatform.Open(OptionalTools.Calibration);

    public WorkspaceState Workspaces()
    {
        try
        {
            const string policy = @"Software\Policies\PowerToys";
            using var machine = Registry.LocalMachine.OpenSubKey(policy);
            using var user = Registry.CurrentUser.OpenSubKey(policy);
            object? Read(string key) => machine?.GetValue(key) ?? user?.GetValue(key);
            var managed = Read("ConfigureEnabledUtilityWorkspaces") ?? Read("ConfigureGlobalUtilityEnabledState");
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var roots = new List<string>
            {
                Path.Combine(local, "Programs", "PowerToys"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerToys")
            };
            // For custom installations, use the running application's directory as a detection hint only.
            foreach (var process in System.Diagnostics.Process.GetProcessesByName("PowerToys"))
            {
                using (process)
                {
                    try
                    {
                        if (Path.GetDirectoryName(process.MainModule?.FileName) is string root)
                            roots.Insert(0, root);
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                }
            }
            return Inspect(roots, Path.Combine(local, "Microsoft", "PowerToys", "settings.json"), managed as int?);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        { return WorkspaceState.Unknown; }
    }

    public static WorkspaceState Inspect(IEnumerable<string> roots, string settings, int? policy = null)
    {
        if (policy == 0) return WorkspaceState.Blocked;
        var installs = roots.Where(p => File.Exists(Path.Combine(p, "PowerToys.exe"))).ToArray();
        if (installs.Length == 0) return WorkspaceState.Missing;
        if (!installs.Any(p => File.Exists(Path.Combine(p, "PowerToys.WorkspacesModuleInterface.dll")) &&
            (File.Exists(Path.Combine(p, "WinUI3Apps", "PowerToys.WorkspacesEditor.exe")) ||
             File.Exists(Path.Combine(p, "PowerToys.WorkspacesEditor.exe")))))
            return WorkspaceState.Incomplete;
        if (policy == 1) return WorkspaceState.Enabled;
        try
        {
            if (!File.Exists(settings)) return WorkspaceState.Unconfirmed;
            using var file = new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > 1024 * 1024) return WorkspaceState.Unconfirmed;
            using var doc = JsonDocument.Parse(file);
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("enabled", out var modules) || modules.ValueKind != JsonValueKind.Object ||
                !modules.TryGetProperty("Workspaces", out var enabled))
                return WorkspaceState.Unconfirmed;
            return enabled.ValueKind switch
            {
                JsonValueKind.True => WorkspaceState.Enabled,
                JsonValueKind.False => WorkspaceState.Disabled,
                _ => WorkspaceState.Unconfirmed
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { return WorkspaceState.Unconfirmed; }
    }
}
