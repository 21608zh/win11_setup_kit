using CommunityToolkit.Mvvm.ComponentModel;
using SetupKit.Core;

namespace SetupKit.App;

public abstract class ToolReview : ObservableObject
{
    public abstract void Reload();
    protected void RefreshBindings() => OnPropertyChanged(string.Empty);
}

public sealed class HdrReview(IOptionalTools system) : ToolReview
{
    HdrDisplay? selected;
    bool verified;
    bool failed;
    bool changed;
    public HdrDisplay[] Displays { get; private set; } = [];
    public bool HasDisplays => Displays.Length > 0;
    public HdrDisplay? Selected
    {
        get => selected;
        set
        {
            // WPF clears selection while replacing the items source or changing languages.
            if (value == null || value == selected || !Displays.Contains(value)) return;
            selected = value;
            verified = changed = false;
            RefreshBindings();
        }
    }
    public bool NeedsCheck => selected?.State == HdrState.Verify;
    public bool Verified
    {
        get => verified;
        set
        {
            if (!NeedsCheck || !SetProperty(ref verified, value)) return;
            OnPropertyChanged(nameof(CanCalibrate));
        }
    }
    public bool CanCalibrate => selected?.State == HdrState.Active || (NeedsCheck && verified);
    public string Status => (changed ? L.Get("Hdr.Changed") + " " : "") +
        L.Get("Hdr." + (failed ? "Failed" : selected?.State.ToString() ?? "Empty"));

    public override void Reload()
    {
        failed = verified = changed = false;
        try { Displays = system.Displays(); }
        catch { Displays = []; failed = true; }
        selected = Displays.FirstOrDefault(d => d.Key == selected?.Key) ??
            Displays.FirstOrDefault(d => d.State == HdrState.Active) ??
            Displays.FirstOrDefault(d => d.State == HdrState.Off) ?? Displays.FirstOrDefault();
        RefreshBindings();
    }

    public bool Open()
    {
        if (!CanCalibrate) return false;
        var target = selected;
        bool confirmed = verified;
        Reload();
        if (selected != target)
        {
            changed = true;
            RefreshBindings();
            return false;
        }
        Verified = confirmed;
        if (!CanCalibrate) return false;
        system.OpenCalibration();
        return true;
    }
}

public sealed class WorkspaceReview(IOptionalTools system) : ToolReview
{
    public WorkspaceState State { get; private set; } = WorkspaceState.Unknown;
    public string Status => L.Get("Workspace." + State);
    public bool Missing => State == WorkspaceState.Missing;
    public bool ShowSteps => State is WorkspaceState.Enabled or WorkspaceState.Disabled or WorkspaceState.Unconfirmed;

    public override void Reload()
    {
        try { State = system.Workspaces(); }
        catch { State = WorkspaceState.Unknown; }
        RefreshBindings();
    }
}
