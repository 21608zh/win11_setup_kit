namespace SetupKit.Core;

public enum HdrState { Unsupported, Off, Active, Limited, Verify }
public sealed record HdrDisplay(string Key, int Number, string Name, HdrState State)
{
    public string Label => L.Format("Hdr.Display", Number) + (Name.Length == 0 ? "" : "  ·  " + Name);

    // Legacy Advanced Color can indicate wide color gamut without HDR.
    public static HdrState Interpret(uint flags, uint? activeMode)
    {
        if ((flags & 8) != 0) return HdrState.Limited;
        if (activeMode == null) return (flags & 1) == 0 ? HdrState.Unsupported : HdrState.Verify;
        if ((flags & 16) == 0) return HdrState.Unsupported;
        return activeMode == 2 ? HdrState.Active : HdrState.Off;
    }
}

public enum WorkspaceState { Missing, Incomplete, Disabled, Blocked, Enabled, Unconfirmed, Unknown }

public static class OptionalTools
{
    public const string DirectX = "https://www.microsoft.com/en-us/download/details.aspx?id=35";
    public const string Calibration = "https://apps.microsoft.com/detail/9n7f2sm5d1lr";
    public const string Workspaces = "https://learn.microsoft.com/windows/powertoys/workspaces";
    public static readonly InstalledApp PowerToys = new("Microsoft PowerToys", "", "Microsoft.PowerToys", "winget");
}

public interface IOptionalTools
{
    HdrDisplay[] Displays();
    WorkspaceState Workspaces();
    void OpenCalibration();
}
