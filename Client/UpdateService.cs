using System.Reflection;
using System.Security.Cryptography;
using System.Text;
namespace PegasusFDR;

internal static class UpdateService
{
    private static readonly Uri ManifestUri = new("https://virtualpegasus.com/downloads/version.json");
    internal static Version InstalledVersion { get; } = Normalize(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0));
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
    private static HttpClient NewClient() => new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
    internal static async Task<UpdateManifest?> CheckAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        using var http = NewClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, ManifestUri);
        request.Headers.CacheControl = new() { NoCache = true };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var output = new MemoryStream();
        byte[] buffer = new byte[8192];
        int count;
        while ((count = await input.ReadAsync(buffer.AsMemory(), timeout.Token)) != 0)
        {
            if (output.Length + count > UpdateManifest.MaxManifestBytes) throw new InvalidDataException("Update manifest too large.");
            output.Write(buffer, 0, count);
        }
        var manifest = UpdateManifest.Parse(Encoding.UTF8.GetString(output.ToArray()).TrimStart('\uFEFF'));
        return manifest.IsNewerThan(InstalledVersion) ? manifest : null;
    }
    internal static async Task<string> DownloadAsync(UpdateManifest manifest, IProgress<int> progress, CancellationToken cancellation)
    {
        if (!manifest.IsNewerThan(InstalledVersion)) throw new InvalidOperationException("Update is not newer.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var ct = timeout.Token;
        string dir = Path.Combine(Path.GetTempPath(), "PegasusFDR-Update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string target = Path.Combine(dir, manifest.FileName);
        string partial = target + ".part";
        try
        {
            using var http = NewClient();
            using var response = await http.GetAsync(manifest.InstallerUri, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long declared && declared != manifest.Size)
                throw new InvalidDataException("Installer size differs from release manifest.");
            using var input = await response.Content.ReadAsStreamAsync(ct);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long received = 0;
            using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                byte[] buffer = new byte[65536];
                int count;
                int last = -1;
                while ((count = await input.ReadAsync(buffer.AsMemory(), ct)) != 0)
                {
                    received += count;
                    if (received > manifest.Size) throw new InvalidDataException("Installer is larger than expected.");
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), ct);
                    int percent = (int)(100 * received / manifest.Size);
                    if (percent != last) { last = percent; progress.Report(percent); }
                }
                await output.FlushAsync(ct);
            }
            if (received != manifest.Size || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(manifest.Sha256)))
                throw new InvalidDataException("Installer verification failed. Nothing was installed.");
            ct.ThrowIfCancellationRequested();
            File.Move(partial, target);
            return target;
        }
        catch
        {
            try { Directory.Delete(dir, true); } catch { }
            throw;
        }
    }
}
