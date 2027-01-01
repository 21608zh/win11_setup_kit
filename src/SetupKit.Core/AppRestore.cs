using System.Text.RegularExpressions;

namespace SetupKit.Core;

public enum RestoreState
{
    Pending, Manual, Conflict, Installed, Ready, Unmatched, VersionMissing,
    MissingWinGet, Offline, SourceError, Agreement, CheckFailed, Failed, Unverified, Restored
}

public record RestoreItem(InstalledApp App, RestoreState State, string Detail = "")
{
    public bool Retryable => State is RestoreState.Failed or RestoreState.Unverified;
}

public interface IWinGet
{
    bool Available { get; }
    bool Online { get; }
    int Run(string[] arguments, CancellationToken token);
}

public sealed class AppRestore(IWinGet client)
{
    // WinGet's documented HRESULTs. An arbitrary nonzero exit code is never evidence of absence.
    const int NotFound = unchecked((int)0x8A150014);
    const int NoManifest = unchecked((int)0x8A150017);
    const int NoSource = unchecked((int)0x8A150012);
    const int NoSources = unchecked((int)0x8A150015);
    const int PackageAgreement = unchecked((int)0x8A150041);
    const int SourceAgreement = unchecked((int)0x8A150046);

    internal static (string Source, string Id) Key(InstalledApp app) =>
        (app.Source.ToUpperInvariant(), app.Id.ToUpperInvariant());

    internal static bool Valid(InstalledApp app) => !app.Portable &&
        Regex.IsMatch(app.Id, @"\A[A-Za-z0-9][A-Za-z0-9._+-]{0,199}\z") &&
        Regex.IsMatch(app.Source, @"\A[A-Za-z0-9][A-Za-z0-9._-]{0,79}\z") &&
        (app.Version == "" || Regex.IsMatch(app.Version, @"\A[A-Za-z0-9][A-Za-z0-9._+~-]{0,99}\z"));

    public static RestoreItem[] Import(BackupBundle bundle)
    {
        var rows = new List<RestoreItem>();
        foreach (var group in bundle.Software.Where(Valid).GroupBy(Key))
        {
            bool conflict = group.Select(a => a.Version).Distinct().Count() > 1;
            foreach (var app in group.DistinctBy(a => a.Version))
                rows.Add(new(app, conflict ? RestoreState.Conflict : RestoreState.Pending));
        }
        foreach (var app in bundle.Software.Where(a => !Valid(a)).Distinct())
            rows.Add(new(app, RestoreState.Manual));
        return rows.ToArray();
    }

    static string Code(int exit) => $"0x{exit:X8}";
    static RestoreItem Error(InstalledApp app, int exit, RestoreState fallback) =>
        new(app, exit switch
        {
            NoSource or NoSources => RestoreState.SourceError,
            SourceAgreement or PackageAgreement => RestoreState.Agreement,
            _ => fallback
        }, Code(exit));

    int Query(InstalledApp app, string action, CancellationToken token, bool version = true)
    {
        token.ThrowIfCancellationRequested();
        List<string> args = [action, "--id", app.Id, "--exact", "--source", app.Source, "--disable-interactivity"];
        if (action != "list" && version && app.Version.Length > 0) args.AddRange(["--version", app.Version]);
        if (action == "install") args.Add("--no-upgrade");
        return client.Run(args.ToArray(), token);
    }

    public RestoreItem Check(RestoreItem row, CancellationToken token = default) => Check(row, token, null);

    // Only the read-only preview shares a source check. Installation always does a fresh lookup.
    public Func<RestoreItem, CancellationToken, RestoreItem> BeginPreview()
    {
        var sources = new Dictionary<string, int>(StringComparer.Ordinal);
        return (item, token) => Check(item, token, sources);
    }

    RestoreItem Check(RestoreItem row, CancellationToken token, Dictionary<string, int>? sources)
    {
        var app = row.App;
        if (row.State is RestoreState.Conflict or RestoreState.Manual) return row;
        if (!Valid(app)) return new(app, RestoreState.Manual);
        try
        {
            token.ThrowIfCancellationRequested();
            if (!client.Available) return new(app, RestoreState.MissingWinGet);
            if (!client.Online) return new(app, RestoreState.Offline);
            if (sources == null || !sources.TryGetValue(app.Source, out int source))
            {
                source = client.Run(["source", "list", "--name", app.Source, "--disable-interactivity"], token);
                sources?.TryAdd(app.Source, source);
            }
            if (source != 0) return Error(app, source, RestoreState.SourceError);
            int list = Query(app, "list", token);
            if (list == 0) return new(app, RestoreState.Installed);
            if (list != NotFound) return Error(app, list, RestoreState.CheckFailed);
            int show = Query(app, "show", token);
            if (show == 0) return new(app, RestoreState.Ready);
            if (show is NotFound or NoManifest && app.Version.Length != 0)
            {
                // Only use the unversioned query to diagnose a missing version.
                show = Query(app, "show", token, false);
                if (show == 0) return new(app, RestoreState.VersionMissing);
            }
            return Error(app, show, show is NotFound or NoManifest ? RestoreState.Unmatched : RestoreState.CheckFailed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new(app, RestoreState.CheckFailed, ex.Message);
        }
    }

    // Called only on a user-approved row. Recheck the exact package just before installation.
    public RestoreItem Install(RestoreItem approved, CancellationToken token = default)
    {
        if (approved.State != RestoreState.Ready && !approved.Retryable) return approved;
        var current = Check(approved, token);
        if (current.State != RestoreState.Ready) return current;
        var app = current.App;
        token.ThrowIfCancellationRequested();
        try
        {
            // Never kill a running installer. Reconcile the result before respecting a request to stop.
            int exit = Query(app, "install", CancellationToken.None);
            int after = Query(app, "list", CancellationToken.None);
            if (after == 0) return new(app, exit == 0 ? RestoreState.Restored : RestoreState.Installed);
            return exit == 0 ? new(app, RestoreState.Unverified, Code(after)) : Error(app, exit, RestoreState.Failed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new(app, RestoreState.Unverified, ex.Message);
        }
    }
}

public record ComputerInfo(string Manufacturer, string Model, string[] Graphics, int? ActiveGpuCount = null)
{
    public string? SupportSite
    {
        get
        {
            string brand = Manufacturer.Trim().ToUpperInvariant();
            if (brand.Contains("LENOVO")) return "https://pcsupport.lenovo.com/";
            if (brand.Contains("DELL")) return "https://www.dell.com/support/home/en-us?app=drivers";
            if (brand is "HP" || brand.StartsWith("HP ") || brand.Contains("HEWLETT-PACKARD"))
                return "https://support.hp.com/us-en/drivers";
            if (brand.Contains("ASUS")) return "https://www.asus.com/support/download-center/";
            if (brand.Contains("ACER")) return "https://www.acer.com/us-en/support/drivers-and-manuals";
            if (brand.Contains("MICRO-STAR") || brand == "MSI") return "https://www.msi.com/support/download";
            if (brand.Contains("MICROSOFT") && Model.Contains("Surface", StringComparison.OrdinalIgnoreCase))
                return "https://support.microsoft.com/en-us/surface/download-drivers-and-firmware-for-surface-09bb2e09-2a4b-cb69-0951-078a7739e120";
            return null;
        }
    }

    public static string Component(string vendor) => vendor switch
    {
        "Intel" => "https://www.intel.com/content/www/us/en/download-center/home.html",
        "AMD" => "https://www.amd.com/en/support/download/drivers.html",
        "NVIDIA" => "https://www.nvidia.com/en-us/drivers/",
        _ => throw new ArgumentException(nameof(vendor))
    };
}
