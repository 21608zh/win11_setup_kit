using System.Text.Json;
using SetupKit.Core;

namespace SetupKit.Windows;

public enum MigrationStage { Preparing, Switching, Complete }
public record MigrationRecord(string Id, string Source, string Target, string FromSerial, string ToSerial,
    bool Copy, int Total, int Existing, Guid Run, MigrationStage Stage);
public record MigrationProgress(int Done, int Total, string Name);

public sealed partial class FolderMigration
{
    string Latest(string id) => Supported(id) ? Path.Combine(logDirectory, id + ".json")
        : throw new ArgumentException(nameof(id));
    public string Report(Guid run) => Path.Combine(logDirectory, run.ToString("N") + ".log");

    public MigrationRecord? Last(string id)
    {
        if (!File.Exists(Latest(id))) return null;
        var entry = JsonSerializer.Deserialize<MigrationRecord>(File.ReadAllText(Latest(id)), Storage.Json);
        return entry?.Id == id ? entry : throw Error("Changed");
    }

    void Save(MigrationRecord entry) =>
        Storage.Write(Latest(entry.Id), JsonSerializer.Serialize(entry, Storage.Json));

    public void CheckHistory(MigrationRecord entry, bool reverse)
    {
        if (Last(entry.Id) != entry || (!reverse && entry.Stage == MigrationStage.Complete) ||
            !Paths.Equals(platform.Current(entry.Id), reverse ? entry.Target : entry.Source) ||
            platform.Volume(Normalize(entry.Source)).Serial != entry.FromSerial ||
            platform.Volume(Normalize(entry.Target)).Serial != entry.ToSerial)
            throw Error("Changed");
    }

    static bool Unchanged(FolderTree a, FolderTree b) => Paths.Equals(a.Path, b.Path) &&
        a.Volume.Serial == b.Volume.Serial && a.Items.Count == b.Items.Count &&
        a.Items.All(pair => b.Items.TryGetValue(pair.Key, out var item) && pair.Value == item);

    static void EnsureWritable(string path)
    {
        Inspect(path, true);
        Directory.CreateDirectory(path);
        Inspect(path, false);
        using var probe = new FileStream(Path.Combine(path, Guid.NewGuid().ToString("N") + ".tmp"),
            FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        probe.WriteByte(0);
        probe.Flush(true);
    }

    static void Transfer(string source, string destination, CancellationToken token)
    {
        Inspect(Path.GetDirectoryName(source)!, false);
        Inspect(Path.GetDirectoryName(destination)!, false);
        CheckAttributes(source, File.GetAttributes(source));
        string temp = Path.Combine(Path.GetDirectoryName(destination)!, Guid.NewGuid().ToString("N") + ".partial");
        // Native Windows copy retains named streams such as Zone.Identifier.
        File.Copy(source, temp, overwrite: false);
        try
        {
            if (!Same(source, temp, token)) throw Error("Verify", source);
            File.Move(temp, destination, overwrite: false);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.SetAttributes(temp, FileAttributes.Normal);
                File.Delete(temp);
            }
        }
    }

    public void Apply(MigrationPlan approved, IProgress<MigrationProgress>? progress = null,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var plan = Preview(approved.Id, approved.Target.Path, approved.Copy, token);
        if (!approved.Ready || !plan.Ready || !Unchanged(approved.Source, plan.Source) ||
            !Unchanged(approved.Target, plan.Target) || !approved.Pending.ToHashSet(Paths).SetEquals(plan.Pending))
            throw Error("Changed");

        var a = plan.Source;
        var b = plan.Target;
        void VerifyLocations()
        {
            if (!Paths.Equals(platform.Current(plan.Id), a.Path) ||
                platform.Volume(a.Path).Serial != a.Volume.Serial || platform.Volume(b.Path).Serial != b.Volume.Serial)
                throw Error("Changed");
        }
        VerifyLocations();
        var record = new MigrationRecord(plan.Id, a.Path, b.Path, a.Volume.Serial, b.Volume.Serial,
            plan.Copy, plan.Pending.Length, plan.Copy ? a.Files - plan.Pending.Length : 0,
            Guid.NewGuid(), MigrationStage.Preparing);
        Save(record);
        using var report = new StreamWriter(new FileStream(Report(record.Run), FileMode.CreateNew, FileAccess.Write, FileShare.Read));
        report.WriteLine("status\trelative path");
        var pending = plan.Pending.ToHashSet(Paths);
        foreach (var (name, item) in a.Items)
            if (!item.Directory)
                report.WriteLine($"{(!plan.Copy ? "retained" : pending.Contains(name) ? "pending" : "identical")}\t{name}");
        report.Flush();

        token.ThrowIfCancellationRequested();
        EnsureWritable(b.Path);
        if (plan.Copy)
        {
            foreach (var item in a.Items.Values.Where(i => i.Directory))
            {
                token.ThrowIfCancellationRequested();
                string path = Path.Combine(b.Path, item.Name);
                Inspect(path, true);
                Directory.CreateDirectory(path);
            }

            int done = 0;
            foreach (string name in plan.Pending)
            {
                token.ThrowIfCancellationRequested();
                progress?.Report(new(done, record.Total, name));
                try
                {
                    Transfer(Path.Combine(a.Path, name), Path.Combine(b.Path, name), token);
                    report.WriteLine($"copied\t{name}");
                    report.Flush();
                    progress?.Report(new(++done, record.Total, name));
                }
                catch
                {
                    report.WriteLine($"interrupted\t{name}");
                    throw;
                }
            }
        }

        // Re-enumerate both trees. In copy mode Preview re-hashes every corresponding file.
        var final = Preview(plan.Id, b.Path, plan.Copy, token);
        if (!Unchanged(a, final.Source) || b.Volume.Serial != final.Target.Volume.Serial ||
            final.Pending.Length != 0 || final.Conflicts.Length != 0 ||
            b.Items.Any(pair => !final.Target.Items.TryGetValue(pair.Key, out var item) || item != pair.Value))
            throw Error("Changed");
        var expected = b.Items.Keys.ToHashSet(Paths);
        if (plan.Copy) expected.UnionWith(a.Items.Keys);
        if (!expected.SetEquals(final.Target.Items.Keys)) throw Error("Changed");
        VerifyLocations();
        platform.Check(plan.Id, a.Path, b.Path);
        token.ThrowIfCancellationRequested();
        record = record with { Stage = MigrationStage.Switching };
        Save(record);
        // The shell call and readback form a non-cancellable step. Never auto-reverse a partial switch.
        try { platform.Redirect(plan.Id, b.Path); }
        catch (Exception ex)
        {
            // A shell error can occur after the path has already changed.
            throw new IOException(L.Get("Move.Uncertain") + " " +
                L.Format("Move.From", platform.Current(plan.Id)) + " " + ex.Message, ex);
        }
        if (!Paths.Equals(platform.Current(plan.Id), b.Path) ||
            platform.Volume(b.Path).Serial != b.Volume.Serial) throw Error("Uncertain");
        Save(record with { Stage = MigrationStage.Complete });
    }
}
