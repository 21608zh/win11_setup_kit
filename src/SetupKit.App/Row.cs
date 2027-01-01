using CommunityToolkit.Mvvm.ComponentModel;
using SetupKit.Core;
using SetupKit.Windows;

namespace SetupKit.App;

public record Option(string Key)
{
    public string Label => L.Get(Key);
}
public record FolderLine(KnownFolder Folder, string? Location, string? Hint)
{
    public bool CanMigrate => FolderMigration.Supported(Folder.Id);
    public string Path => Location ?? L.Get("Unreadable");
    public string Note => string.IsNullOrWhiteSpace(Hint) ? "" :
        string.Equals(Hint, Path, StringComparison.OrdinalIgnoreCase) ? L.Get("MatchPath") : L.Format("SuggestedPath", Hint);
}

public sealed class Row : ObservableObject
{
    public Entry Info { get; }
    public Option[] Options { get; }
    public event Action? Changed;
    public ToolReview? Review { get; }
    public Row(Entry info, IOptionalTools? optional = null)
    {
        Info = info;
        Review = info.Id switch
        {
            Guide.Hdr => new HdrReview(optional ?? new WindowsOptionalTools()),
            Guide.Workspaces => new WorkspaceReview(optional ?? new WindowsOptionalTools()),
            _ => null
        };
        Options = info.Options.Select(k => new Option(k)).ToArray();
        GoalOptions = info.Goals is { Length: > 0 }
            ? [new("Guide.Review"), .. info.Goals.Select(k => new Option(k))] : [];
    }

    GuideContext context = new(Environment.OSVersion.Version.Build);
    public void SetContext(GuideContext value)
    {
        context = value;
        OnPropertyChanged(nameof(PageLabel));
        OnPropertyChanged(nameof(CanVisit));
        RefreshAdvice();
    }
    public bool CanVisit => !context.Blocked(Info);
    public string PageLabel => L.Get(!CanVisit ? "Guide.PolicyHint" :
        Info.Id == Guide.Workspaces ? "Ui.WorkspaceGuide" : "Ui.OpenSettings");
    public void Visit(Action<Entry> open)
    {
        if (NeedsManual) Expanded = true;
        if (Info.Guided)
        {
            selected = true;
            done = false;
            Notify();
            if (!CanVisit) return;
        }
        open(Info);
    }

    public Option[] GoalOptions { get; }
    public bool HasGoals => GoalOptions.Length != 0;
    public bool Pending => Info.Guided && selected && !done;
    public bool HasGoal => Info.Guided && target != null;
    public string GoalText => HasGoal ? L.Format("Guide.Goal", Guide.Label(target!)) : "";
    public string ManualGoal
    {
        get => target == null ? "Guide.Review" : IsSchedule && Guide.IsTimeRange(target) ? "on" : target;
        set
        {
            if (value == ManualGoal || !GoalOptions.Any(o => o.Key == value)) return;
            SetGoal(value == "Guide.Review" ? null : value);
        }
    }

    void SetGoal(string? goal)
    {
        target = goal;
        selected = true;
        done = false;
        ResetHours();
        Notify();
    }

    public bool HasGameEditor => Info.Id is Guide.Gpu or Guide.Windowed;
    public string GameButton => L.Get(Info.Id == Guide.Gpu ? "Game.GpuEditor" : "Game.WindowedEditor");

    public bool IsTips => Info.Id == Guide.LockTips;
    public static Option[] BackgroundOptions { get; } =
        [new("Guide.Unknown"), new("Guide.Spotlight"), new("Guide.Picture"), new("Guide.Slideshow")];
    string backgroundKind = "Guide.Unknown";
    public string BackgroundKind
    {
        get => backgroundKind;
        set
        {
            if (BackgroundOptions.Any(o => o.Key == value) && SetProperty(ref backgroundKind, value))
                RefreshAdvice();
        }
    }
    void RefreshAdvice()
    {
        OnPropertyChanged(nameof(Advice));
        OnPropertyChanged(nameof(HasAdvice));
    }
    public string Advice => context.Advice(Info, backgroundKind);
    public bool HasAdvice => Advice.Length > 0;

    public bool IsSchedule => Info.Id == Guide.DndTime;
    string startTime = "", endTime = "";
    public string StartTime { get => startTime; set { if (SetProperty(ref startTime, value)) ClearTimeError(); } }
    public string EndTime { get => endTime; set { if (SetProperty(ref endTime, value)) ClearTimeError(); } }
    public bool BadTime { get; private set; }
    void ClearTimeError()
    {
        if (!BadTime) return;
        BadTime = false;
        OnPropertyChanged(nameof(BadTime));
    }
    void ResetHours()
    {
        if (!IsSchedule) return;
        BadTime = false;
        (startTime, endTime) = target != null && Guide.IsTimeRange(target) ? (target[..5], target[6..]) : ("", "");
    }
    public void SaveTime()
    {
        if (!IsSchedule) return;
        var range = StartTime + "-" + EndTime;
        if (Guide.IsTimeRange(range)) SetGoal(range);
        else
        {
            BadTime = true;
            OnPropertyChanged(nameof(BadTime));
        }
    }

    bool selected, done, expanded;
    string? target, error;
    Value? current;
    uint? frequency;
    FolderLine[] folders = [];
    public FolderLine[] Folders => folders;
    public bool IsFolder => Info.Id == Catalog.Folders;
    public bool HasPage => !IsFolder;
    public double OptionWidth => L.IsEnglish && Info.Id is Catalog.AC or Catalog.DC ? 183 : 117;
    public bool Available => current != null;
    public bool NeedsManual => !Available;
    public bool ShowManualButton => NeedsManual && HasPage;
    public bool IsComplete => Selected && (Available ? target == current!.Mode : Done);
    public string ToggleText => L.Format("Toggle", Info.Title);
    public string SelectText => Selected ? L.Get("Remove") : L.Get("Add");
    public string CurrentText => Available ? L.Format("Current", current!.Label) :
        error ?? (IsFolder ? L.Get("CheckPaths") : L.Get("Manual"));
    public string Hint => frequency.HasValue ? L.Format("Frequency", frequency.Value) + "  " + Info.Hint :
        error == null ? Info.Hint : Info.Hint + "  " + L.LocalizeMessage(error)
        + (selected && target != null ? " · " + L.Format("Goal", L.Get(target)) : "");
    public string? Target
    {
        get => target;
        set
        {
            if (value == null || !Info.Options.Contains(value) || target == value) return;
            target = value;
            selected = true;
            Notify();
        }
    }
    public bool Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            if (!selected)
            {
                done = false;
                target = current?.Mode;
                ResetHours();
            }
            Notify();
        }
    }
    public bool Done
    {
        get => done;
        set
        {
            if (done == value) return;
            done = value;
            if (value) selected = true;
            Notify();
        }
    }
    public bool Expanded
    {
        get => expanded;
        set
        {
            if (value && !expanded) Review?.Reload();
            SetProperty(ref expanded, value);
        }
    }

    void Notify()
    {
        OnPropertyChanged(string.Empty);
        Changed?.Invoke();
    }

    public Change? Plan() => selected && current != null && target != null && target != current.Mode ?
        new(Info.Id, current, current.WithMode(Info.Id, target)) : null;

    public void Refresh(ISettings system, Profile profile, bool reset = false, bool completed = false)
    {
        if (reset)
        {
            target = profile.Target(Info.Id);
            selected = target != null || profile.Checklist.Contains(Info.Id);
            done = selected && completed;
            expanded = false;
            ResetHours();
        }
        if (expanded) Review?.Reload();
        if (Info.Automatic)
        {
            error = null;
            try
            {
                current = system.Read(Info.Id);
                if (!selected || target == null) target = current.Mode;
            }
            catch (Exception ex)
            {
                current = null;
                error = ex.Message;
            }
        }
        if (Info.Id == Catalog.Refresh) frequency = DisplaySettings.CurrentHz();
        if (IsFolder)
        {
            folders = KnownFolder.All.Select(f => new FolderLine(f, f.Location(), profile.FolderHints.GetValueOrDefault(f.Id))).ToArray();
        }
        OnPropertyChanged(string.Empty);
    }
}

public record HistoryLine(Snapshot Record)
{
    public string Title => Record.Change.Summary;
    public string Detail => $"{Record.Time.LocalDateTime:yyyy-MM-dd  HH:mm:ss}     {L.LocalizeMessage(Record.Message)}";
    public bool CanUndo => Record.Status == Status.Applied;
    public string State => Record.Status switch
    {
        Status.Applied => L.Get("Applied"),
        Status.Restored => L.Get("Restored"),
        Status.Failed => L.Get("Failed"),
        _ => L.Get("Unclear")
    };
}
