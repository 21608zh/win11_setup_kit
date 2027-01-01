using System.Globalization;

namespace SetupKit.Core;

// Checklist targets are reminders. Only Entry.Options is an allowlist for Engine.Apply.
public static class Guide
{
    public const string TaskbarSearch = "taskbar.search";
    public const string TaskView = "taskbar.taskView";
    public const string Alignment = "taskbar.alignment";
    public const string AutoHide = "taskbar.autoHide";
    public const string DndGame = "dnd.games";
    public const string DndFull = "dnd.fullScreen";
    public const string DndTime = "dnd.schedule";
    public const string Priority = "dnd.priority";
    public const string LockBackground = "lock.background";
    public const string LockTips = "lock.tips";
    public const string LockStatus = "lock.status";
    public const string ExplorerStart = "explorer.start";
    public const string RecentFiles = "explorer.recent";
    public const string ClipHistory = "clipboard.history";
    public const string ClipSync = "clipboard.sync";
    public const string Camera = "privacy.camera";
    public const string Microphone = "privacy.microphone";
    public const string Location = "privacy.location";

    public const string Gpu = "gaming.gpu";
    public const string Windowed = "gaming.windowed";
    public const string RememberWindows = "display.rememberWindows";
    public const string MinimizeWindows = "display.minimizeWindows";

    public const string Index = "search.index";
    public const string Bandwidth = "updates.bandwidth";
    public const string ActiveHours = "updates.activeHours";
    public const string Metered = "network.metered";

    public const string Hdr = "display.hdrCalibration";
    public const string Workspaces = "desktop.workspaces";

    public static bool IsTimeRange(string value)
    {
        return value.Length == 11 && value[5] == '-' &&
            TimeOnly.TryParseExact(value[..5], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) &&
            TimeOnly.TryParseExact(value[6..], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) &&
            start != end;
    }

    public static string Label(string target) => IsTimeRange(target)
        ? $"{L.Get("on")} · {target[..5]} – {target[6..]}" : L.Get(target);
}

// A build number can suggest the relevant terminology, but feature rollouts vary.
// The lock screen background is reported by the user, never inferred from a planned change.
public record GuideContext(int Build, string? MachinePages = null, string? UserPages = null,
    bool HistoryDisabled = false, bool SyncDisabled = false, int DisplayCount = 0)
{
    static bool Hidden(string page, string? policy)
    {
        if (string.IsNullOrWhiteSpace(policy)) return false;
        var parts = policy.Split(':', 2, StringSplitOptions.TrimEntries);
        if (parts.Length != 2) return false;
        bool listed = parts[1].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Contains(page, StringComparer.OrdinalIgnoreCase);
        return parts[0].ToLowerInvariant() switch { "hide" => listed, "showonly" => !listed, _ => false };
    }

    public string PageFor(Entry entry) => Build is >= 22000 and < 22621 &&
        entry.Id is Guide.DndGame or Guide.DndTime or Guide.DndFull or Guide.Priority ? "quiethours" : entry.Page;

    public bool Blocked(Entry entry) => entry.Guided && entry.Page is not ("folder-options" or "workspaces-guide") &&
        (Hidden(PageFor(entry), MachinePages) || Hidden(PageFor(entry), UserPages));

    public string Advice(Entry entry, string background)
    {
        if (!entry.Guided) return "";
        if (Blocked(entry)) return L.Get("Guide.HiddenPage");
        if (Build < 22000) return L.Get("Windows11");
        if (entry.Id is Guide.RememberWindows or Guide.MinimizeWindows)
            return DisplayCount > 1 ? L.Format("Game.Screens", DisplayCount) :
                L.Get(DisplayCount == 1 ? "Game.OneScreen" : "Game.NoScreenInfo");
        string key = entry.Id switch
        {
            Guide.Windowed when Build < 22621 => "OldGraphics",
            Guide.ClipHistory when HistoryDisabled => "NoHistory",
            Guide.ClipSync when SyncDisabled => "NoSync",
            Guide.ClipSync when HistoryDisabled => "NoHistory",
            Guide.LockTips => background switch
            {
                "Guide.Spotlight" => "TipsSpotlight",
                "Guide.Picture" => "TipsPicture",
                "Guide.Slideshow" => "TipsSlides",
                _ => "TipsUnknown"
            },
            Guide.LockStatus => Build >= 26100 ? "WidgetsNew" : "WidgetsOld",
            Guide.LockBackground => "LockPolicy",
            Guide.ExplorerStart when Build < 22621 => "QuickAccess",
            Guide.DndGame or Guide.DndTime or Guide.DndFull or Guide.Priority when Build < 22621 => "FocusAssist",
            _ => ""
        };
        if (key.Length == 0) return "";
        var advice = L.Get("Guide." + key);
        return entry.Page == "lockscreen" ? L.Format("Guide.Build", Build, advice) : advice;
    }
}
