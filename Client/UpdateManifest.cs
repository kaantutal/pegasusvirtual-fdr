using System.Text.Json;
using System.Text.RegularExpressions;
namespace PegasusFDR;

internal sealed record UpdateManifest(Version Version, string Sha256, long Size, string Notes)
{
    internal const long MaxInstallerBytes = 250L * 1024 * 1024;
    internal const int MaxManifestBytes = 65536;
    internal string FileName => $"PegasusFDR-{Version.ToString(3)}-Setup.exe";
    internal Uri InstallerUri => new("https://virtualpegasus.com/downloads/" + FileName);
    internal static UpdateManifest Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var raw = root.GetProperty("version").GetString() ?? "";
        var hash = root.GetProperty("sha256").GetString() ?? "";
        var size = root.GetProperty("size").GetInt64();
        var notes = root.TryGetProperty("notes", out var n) ? n.GetString() ?? "" : "";
        if (!Regex.IsMatch(raw, @"\A(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\z") ||
            !System.Version.TryParse(raw, out var version) || version is null ||
            !Regex.IsMatch(hash, @"\A[0-9a-fA-F]{64}\z") || size <= 0 || size > MaxInstallerBytes || notes.Length > 4000)
            throw new InvalidDataException("Invalid update manifest.");
        var result = new UpdateManifest(version, hash.ToUpperInvariant(), size, notes);
        if (root.GetProperty("file").GetString() != result.FileName)
            throw new InvalidDataException("Unexpected installer name.");
        return result;
    }
    internal bool IsNewerThan(Version installed) => Version > installed;
}
