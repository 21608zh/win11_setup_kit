using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace SetupKit.Core;

public enum Diagnostic { Battery, Requests, LastWake, Timers, Wifi, Storage }
public enum Finding { Ready, NoData, Denied, Unsupported, Failed, Cancelled, Partial, NotRun }
public enum Utility { TaskManager, DeviceManager, Info, Cleanup, StorageSense, Power, AdminRequests, AdminTimers }
public enum SpaceKind { Temp, Downloads, Previous }

public record Capacity(long? Design, long? Full, string Period = "")
{
    public string Pair => $"{Design?.ToString("N0") ?? "—"} / {Full?.ToString("N0") ?? "—"} mWh";
}

public record BatteryData(Capacity[] Batteries, Capacity[] History)
{
    public static BatteryData Read(Stream stream)
    {
        using var reader = XmlReader.Create(stream, new() { DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null, MaxCharactersInDocument = 32 * 1024 * 1024 });
        var doc = XDocument.Load(reader);
        static string? Field(XElement e, params string[] names) =>
            e.Attributes().FirstOrDefault(a => names.Contains(a.Name.LocalName))?.Value ??
            e.Elements().FirstOrDefault(a => names.Contains(a.Name.LocalName))?.Value;
        static long? Amount(string? raw) => long.TryParse(raw, out var n) && n is > 0 and < uint.MaxValue ? n : null;
        static Capacity Parse(XElement e)
        {
            var date = Field(e, "LocalStartDate", "StartDate", "StartTime", "Start", "Date", "PeriodStart");
            return new(Amount(Field(e, "DesignCapacity", "DesignedCapacity")),
                Amount(Field(e, "FullChargeCapacity", "FullChargedCapacity", "ChargeCapacity", "FullCharge")),
                DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
                    ? time.ToString("yyyy-MM-dd") : "");
        }
        var current = doc.Descendants().Where(e => e.Name.LocalName == "Battery" &&
            e.Parent?.Name.LocalName == "Batteries").Select(Parse).ToArray();
        var history = doc.Descendants().Where(e => e.Name.LocalName is "History" or "CapacityHistory" or "BatteryCapacityHistory")
            .SelectMany(e => e.Descendants()).Select(Parse).Where(e => e.Full != null)
            .OrderBy(e => e.Period).TakeLast(12).ToArray();
        return new(current, history);
    }

    public Finding State => Batteries.All(c => c.Full == null && c.Design == null) && History.Length == 0
        ? Finding.NoData : Batteries.Length == 0 || Batteries.Any(c => c.Full == null || c.Design == null)
        ? Finding.Partial : Finding.Ready;

    public string Summary()
    {
        var lines = Batteries.Select((c, i) => L.Format("Diag.Pair", i + 1, c.Pair)).ToList();
        if (History.Length < 2) lines.Add(L.Get("Diag.ShortHistory"));
        else
        {
            lines.Add(L.Format("Diag.Trend", (History[^1].Full!.Value - History[0].Full!.Value).ToString("+#,0;-#,0;0"), History.Length));
        }
        return string.Join(Environment.NewLine, lines);
    }
}

public record SpaceEstimate(SpaceKind Kind, Finding State, long Bytes)
{
    public bool Measured => State is Finding.Ready or Finding.Partial;
    public string Size => Measured ? $"{Bytes / 1048576d:N1} MiB" +
        (State == Finding.Partial ? " · " + L.Get("Diag.Partial") : "") : L.Get("Diag." + State);
}

public record DiagnosticResult(Finding State, string Output = "", BatteryData? Battery = null,
    SpaceEstimate[]? Space = null, bool ReportAvailable = false)
{
    public string Display => L.Get("Diag." + State) +
        (Battery != null ? Environment.NewLine + Battery.Summary() : Output.Length == 0 ? "" : Environment.NewLine + Output);

    public static DiagnosticResult Power(Diagnostic kind, int exit, string output, bool elevated)
    {
        var value = output.Trim();
        if (exit != 0)
        {
            bool denied = exit is 5 or 740 || (!elevated && kind is Diagnostic.Requests or Diagnostic.Timers)
                || Regex.IsMatch(value, @"access is denied|administrator|elevated|管理员|拒绝访问|提升的", RegexOptions.IgnoreCase);
            return new(denied ? Finding.Denied : Finding.Failed);
        }
        bool empty = value.Length == 0 || kind switch
        {
            Diagnostic.LastWake => Regex.IsMatch(value, @"(?:count|计数|数量)\s*[-:：]\s*0\s*(?:$|\r?\n)", RegexOptions.IgnoreCase),
            Diagnostic.Timers => Regex.IsMatch(value, @"no active wake timers|没有活动的唤醒|没有.*唤醒计时器", RegexOptions.IgnoreCase),
            Diagnostic.Requests => value.Split('\n').All(s => Regex.IsMatch(s.Trim(),
                @"^(?:.*[:：]|none\.?|无[。.]?|没有。?)?$", RegexOptions.IgnoreCase)),
            _ => false
        };
        return new(empty ? Finding.NoData : Finding.Ready, value);
    }
}

public interface IDiagnosticPlatform
{
    DiagnosticResult Run(Diagnostic kind, CancellationToken token);
    void OpenReport(Diagnostic kind);
    void Launch(Utility tool);
}

// Deliberately do not accept command output, file paths or user strings for export.
public record Compatibility(int Build, Architecture Architecture, bool? Battery, bool? Wifi,
    int Displays, int Readable, int Automatic, int Hidden, bool WinGet)
{
    public string Preview(IEnumerable<KeyValuePair<Diagnostic, Finding>> results)
    {
        string Yes(bool? flag) => L.Get("Diag." + (flag == true ? "Yes" : flag == false ? "No" : "Unknown"));
        var text = new StringBuilder()
            .AppendLine("Win11 Setup Kit  " + typeof(Compatibility).Assembly.GetName().Version?.ToString(3))
            .AppendLine(L.Format("Diag.Build", Build, Architecture))
            .AppendLine(L.Format("Diag.Hardware", Yes(Battery), Yes(Wifi), Displays > 0 ? Displays : L.Get("Diag.Unknown")))
            .AppendLine(L.Format("Diag.Settings", Readable, Automatic, Hidden))
            .AppendLine("WinGet   ·   " + Yes(WinGet));
        var states = results.ToDictionary();
        foreach (var kind in Enum.GetValues<Diagnostic>())
            text.AppendLine(L.Get("Diag." + kind) + "   ·   " + L.Get("Diag." + states.GetValueOrDefault(kind, Finding.NotRun)));
        return text.ToString().TrimEnd();
    }
}
