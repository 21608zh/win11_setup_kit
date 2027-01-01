namespace SetupKit.Core;

// Sound paths and registry types belong to local undo records, never to portable profiles.
public record SoundMapping(string Path, bool Expandable, string Scheme, string DefaultPath);

public record Value(string Mode, int Threshold1 = 0, int Threshold2 = 0, int Acceleration = 0,
    SoundMapping? Sound = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => L.Get(Mode);
    public Value WithMode(string id, string mode)
    {
        if (mode == Mode) return this;
        if (id == Catalog.Mouse) return this with { Mode = mode, Acceleration = mode == "on" ? 1 : 0 };
        if (Catalog.IsSound(id) && Sound != null)
            return new(mode, Sound: Sound with { Path = mode == "off" ? "" : Sound.DefaultPath });
        return new(mode);
    }
}

public interface ISettings
{
    Value Read(string id);
    void Write(string id, Value value);
}

public record Change(string Id, Value Before, Value After)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Title => Catalog.Find(Id)!.Title;
    [System.Text.Json.Serialization.JsonIgnore]
    public string Summary => $"{Title}　{Before.Label} → {After.Label}";
}
public enum Status { Pending, Applied, Failed, Unclear, Restoring, Restored }
public record Snapshot(Change Change, Guid Batch, DateTimeOffset Time, Status Status, string Message);

public sealed class Engine(ISettings system, string directory)
{
    string FileFor(Snapshot s) => Path.Combine(directory, $"{s.Batch:N}-{s.Change.Id}.json");
    void Save(Snapshot s) => Storage.Write(FileFor(s), System.Text.Json.JsonSerializer.Serialize(s, Storage.Json));
    public int InvalidRecords { get; private set; }
    public List<Snapshot> History()
    {
        InvalidRecords = 0;
        List<Snapshot> records = [];
        if (!Directory.Exists(directory)) return records;
        foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
        {
            try
            {
                var s = System.Text.Json.JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(file), Storage.Json)!;
                if (!Valid(s.Change) || file != FileFor(s) || !Enum.IsDefined(s.Status))
                    throw new InvalidDataException();
                records.Add(s);
            }
            catch { InvalidRecords++; }
        }
        return records.OrderByDescending(x => x.Time).ToList();
    }

    static bool Valid(Change c)
    {
        bool Good(Value v)
        {
            if (Catalog.Find(c.Id)?.Options.Contains(v.Mode) != true) return false;
            if (Catalog.IsSound(c.Id))
                return v.Sound is { Path: not null, DefaultPath.Length: > 0, Scheme: not null }
                    && (v.Mode == "off") == (v.Sound.Path.Length == 0);
            return v.Sound == null && (c.Id != Catalog.Mouse || (v.Acceleration is >= 0 and <= 2 &&
                (v.Mode == "off") == (v.Acceleration == 0) && v.Threshold1 >= 0 && v.Threshold2 >= 0));
        }
        return Good(c.Before) && Good(c.After) && c.Before.Mode != c.After.Mode
            && (!Catalog.IsSound(c.Id) || c.Before.WithMode(c.Id, c.After.Mode) == c.After);
    }

    public Snapshot Apply(Change change, Guid batch)
    {
        if (!Valid(change)) throw new InvalidOperationException(L.Get("InvalidChange"));
        var record = new Snapshot(change, batch, DateTimeOffset.Now, Status.Pending, L.Get("SavedOriginal"));
        if (File.Exists(FileFor(record))) throw new InvalidOperationException(L.Get("BatchDone"));
        return Execute(record, false);
    }

    public Snapshot Undo(Snapshot s)
    {
        if (!Valid(s.Change) || s.Status != Status.Applied || !File.Exists(FileFor(s)))
            throw new InvalidOperationException(L.Get("NothingToUndo"));
        return Execute(s with { Status = Status.Restoring, Message = L.Get("Restoring") }, true);
    }

    Snapshot Execute(Snapshot record, bool undo)
    {
        var c = record.Change;
        var source = undo ? c.After : c.Before;
        var target = undo ? c.Before : c.After;
        if (system.Read(c.Id) != source)
            throw new InvalidOperationException(L.Get("Conflict"));
        Save(record); // No system write without a durable snapshot.
        string? issue = null;
        try { system.Write(c.Id, target); }
        catch (Exception ex) { issue = ex.Message; }
        return Verify(record, issue);
    }

    public Snapshot Verify(Snapshot record, string? issue = null)
    {
        bool undo = record.Status == Status.Restoring;
        Status state;
        string message;
        try
        {
            var current = system.Read(record.Change.Id);
            if (current == record.Change.After)
            {
                state = Status.Applied;
                message = undo ? L.Get("UndoFailed") + issue : L.Get("Verified");
            }
            else if (current == record.Change.Before)
            {
                state = undo ? Status.Restored : Status.Failed;
                message = undo ? L.Get("Recovered") : issue ?? L.Get("Rejected");
            }
            else { state = Status.Unclear; message = L.Get("Unexpected"); }
        }
        catch (Exception ex)
        {
            state = record.Status;
            message = L.Get("CannotRead") + ex.Message;
        }
        var result = record with { Status = state, Message = message };
        Save(result);
        return result;
    }
}
