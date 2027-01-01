using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SetupKit.Core;

public enum PlatformScope { Target, Arm, Outside, Unknown }

public record ReleaseInfo(int Build, Architecture OS, Architecture Process, bool? Client)
{
    public static string Version => typeof(ReleaseInfo).Assembly.GetName().Version!.ToString(3);
    public PlatformScope Scope => (Build, Client, OS, Process) switch
    {
        (<= 0, _, _, _) or (_, null, _, _) => PlatformScope.Unknown,
        (< 22000, _, _, _) or (_, false, _, _) => PlatformScope.Outside,
        (_, _, Architecture.Arm64, _) => PlatformScope.Arm,
        (_, _, Architecture.X64, Architecture.X64) => PlatformScope.Target,
        _ => PlatformScope.Outside
    };

    public string Summary => L.Format("Release.Build", Version, Build, OS, Process);
    public string Status => L.Get("Release." + Scope);
}

public enum PackageState { Match, Mismatch, MissingChecksum, InvalidChecksum, WrongName, Unreadable, Cancelled }

public record PackageCheck(PackageState State, string FileName = "", string Digest = "")
{
    public string Summary => L.Get("Package." + State) +
        (Digest.Length == 0 ? "" : $"\n{FileName}\nSHA-256  {Digest}");

    // The sidecar provides data only. Never resolve or open a path from its contents.
    public static async Task<PackageCheck> VerifyAsync(string zip, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            string name = Path.GetFileName(zip);
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return new(PackageState.WrongName);
            string checksum;
            try
            {
                using var file = File.OpenRead(zip + ".sha256");
                if (file.Length is < 66 or > 1024) return new(PackageState.InvalidChecksum);
                byte[] data = new byte[file.Length];
                await file.ReadExactlyAsync(data, token);
                checksum = Encoding.UTF8.GetString(data);
            }
            catch (FileNotFoundException) { return new(PackageState.MissingChecksum); }
            var match = Regex.Match(checksum, @"\A([0-9a-fA-F]{64})  ([^\r\n]+)(?:\r?\n)?\z");
            if (!match.Success) return new(PackageState.InvalidChecksum);
            if (!name.Equals(match.Groups[2].Value, StringComparison.OrdinalIgnoreCase)) return new(PackageState.WrongName);

            using var stream = File.OpenRead(zip);
            var digest = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token));
            token.ThrowIfCancellationRequested();
            return new(digest.Equals(match.Groups[1].Value, StringComparison.OrdinalIgnoreCase)
                ? PackageState.Match : PackageState.Mismatch, name, digest);
        }
        catch (OperationCanceledException) { return new(PackageState.Cancelled); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return new(PackageState.Unreadable); }
    }
}
