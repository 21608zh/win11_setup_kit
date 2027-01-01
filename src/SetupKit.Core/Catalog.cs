namespace SetupKit.Core;

public record Entry(string Id, string GroupKey, string Icon, string Page, string[] Options, string[]? Goals = null)
{
    public bool Guided => Goals != null;
    public bool Accepts(string target) => Options.Contains(target) || Goals?.Contains(target) == true ||
        (Id == Guide.DndTime && Guide.IsTimeRange(target));
    public bool Automatic => Options.Length > 0;
    public string Title => L.Get(Id + ".Title");
    public string Hint => L.Get(Id + ".Hint");
    public string Steps => L.Get(Id + ".Steps");
    public string Group => L.Get("Ui." + GroupKey);

    // Both languages remain searchable when the interface language changes.
    readonly string searchText = L.Index([Id + ".Title", Id + ".Hint", Id + ".Steps",
        Id + ".Keywords", "Ui." + GroupKey, .. Options, .. Goals ?? []]);

    public bool Matches(string query) => query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        .All(term => searchText.Contains(term, StringComparison.OrdinalIgnoreCase));
}

public static class Catalog
{
    public const string AC = "power.acMode", DC = "power.dcMode",
        Mouse = "mouse.enhancePointerPrecision", Folders = "folders.review",
        Warning = "sound.warning", Uac = "sound.uac",
        Extensions = "explorer.extensions", Hidden = "explorer.hidden",
        DefaultApps = "apps.defaults", Refresh = "display.refreshRate",
        Captures = "gaming.captures", StorageSense = "storage.sense";
    public static bool IsSound(string id) => id is Warning or Uac;
    public static bool IsToggle(string id) => id is Mouse or Extensions or Hidden || IsSound(id);
    static readonly string[] Toggle = ["off", "on"];
    static readonly string[] Modes = ["bestEfficiency", "balanced", "bestPerformance"];
    public static readonly Entry[] All = [
        new(AC, "PowerPage", "\uE945", "powersleep", Modes),
        new(DC, "PowerPage", "\uE850", "powersleep", Modes),
        new(Mouse, "PowerPage", "\uE962", "mousetouchpad", Toggle),
        new("start.reviewRecommendations", "DesktopPage", "\uE8A9", "personalization-start", []),
        new("widgets.hideTaskbarEntry", "DesktopPage", "\uECAA", "taskbar", []),
        new(Guide.TaskbarSearch, "DesktopPage", "\uE721", "taskbar", [], ["Guide.Hide", "Guide.Icon", "Guide.Label", "Guide.Box"]),
        new(Guide.TaskView, "DesktopPage", "\uE7C4", "taskbar", [], Toggle),
        new(Guide.Alignment, "DesktopPage", "\uE8E4", "taskbar", [], ["Guide.Left", "Guide.Center"]),
        new(Guide.AutoHide, "DesktopPage", "\uE76C", "taskbar", [], Toggle),
        new("notifications.reviewWindowsTips", "DesktopPage", "\uEA80", "notifications", []),
        new("notifications.apps", "DesktopPage", "\uEA8F", "notifications", []),
        new(Guide.DndGame, "DesktopPage", "\uE7FC", "notifications", [], Toggle),
        new(Guide.DndFull, "DesktopPage", "\uE740", "notifications", [], Toggle),
        new(Guide.DndTime, "DesktopPage", "\uE823", "notifications", [], Toggle),
        new(Guide.Priority, "DesktopPage", "\uEA8F", "notifications", [], []),
        new(Guide.LockBackground, "DesktopPage", "\uE83D", "lockscreen", [], ["Guide.Spotlight", "Guide.Picture", "Guide.Slideshow"]),
        new(Guide.LockTips, "DesktopPage", "\uE946", "lockscreen", [], Toggle),
        new(Guide.LockStatus, "DesktopPage", "\uE72E", "lockscreen", [], ["Guide.NoCards", "Guide.PickCards"]),
        new(Warning, "SoundPage", "\uE7E7", "sound-events", Toggle),
        new(Uac, "SoundPage", "\uEA18", "sound-events", Toggle),
        new(Extensions, "FilesPage", "\uE8A5", "folder-options", Toggle),
        new(Hidden, "FilesPage", "\uED1A", "folder-options", Toggle),
        new(Guide.ExplorerStart, "FilesPage", "\uE8B7", "folder-options", [], ["Guide.ThisPC", "Guide.Home"]),
        new(Guide.RecentFiles, "FilesPage", "\uE81C", "folder-options", [], Toggle),
        new(Folders, "FilesPage", "\uE8B7", "", []),
        new("apps.startup", "FilesPage", "\uE7E8", "startupapps", []),
        new(DefaultApps, "FilesPage", "\uE8B6", "defaultapps", []),
        new(StorageSense, "FilesPage", "\uEDA2", "storagesense", []),
        new("gaming.mode", "GamingPage", "\uE7FC", "gaming-gamemode", []),
        new(Refresh, "GamingPage", "\uE7F4", "display-advanced", []),
        new(Captures, "GamingPage", "\uE714", "gaming-gamedvr", []),
        new(Guide.Gpu, "GamingPage", "\uE7F4", "display-advancedgraphics", [], []),
        new(Guide.Windowed, "GamingPage", "\uE7FC", "display-advancedgraphics", [], Toggle),
        new(Guide.RememberWindows, "GamingPage", "\uE8A9", "display", [], Toggle),
        new(Guide.MinimizeWindows, "GamingPage", "\uE921", "display", [], Toggle),
        new(Guide.Hdr, "GamingPage", "\uE793", "display", [], []),
        new(Guide.Workspaces, "GamingPage", "\uE8A9", "workspaces-guide", [], []),
        new(Guide.ClipHistory, "PrivacyPage", "\uE77F", "clipboard", [], Toggle),
        new(Guide.ClipSync, "PrivacyPage", "\uE895", "clipboard", [], ["off", "Guide.ManualSync", "Guide.AutoSync"]),
        new(Guide.Camera, "PrivacyPage", "\uE722", "privacy-webcam", [], []),
        new(Guide.Microphone, "PrivacyPage", "\uE720", "privacy-microphone", [], []),
        new(Guide.Location, "PrivacyPage", "\uE707", "privacy-location", [], []),
        new(Guide.Index, "DiagnosticsPage", "\uE721", "search", [], ["Diag.Classic", "Diag.Enhanced"]),
        new(Guide.Bandwidth, "DiagnosticsPage", "\uE896", "delivery-optimization-advanced", [], []),
        new(Guide.ActiveHours, "DiagnosticsPage", "\uE823", "windowsupdate-activehours", [], ["Diag.Auto", "Diag.Manual"]),
        new(Guide.Metered, "DiagnosticsPage", "\uE701", "network-status", [], Toggle),
    ];
    public static Entry? Find(string id) => Array.Find(All, e => e.Id == id);
    public static readonly string[] FolderIds = ["Desktop", "Documents", "Downloads", "Music", "Pictures", "Videos"];
}
