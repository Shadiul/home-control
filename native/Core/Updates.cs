using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace HomeControl.Core;

/// <summary>A published version of the app.</summary>
/// <param name="Page">Its page on GitHub, with the release notes.</param>
/// <param name="Setup">The installer's download address.</param>
/// <param name="Sha256">The installer's checksum from the release's SHA256SUMS.txt, in lower case.</param>
public sealed record Release(Version Version, string Page, string Setup, string SetupName, string Sha256);

/// <summary>Where updates come from and how they're installed. The demo has a pretend one.</summary>
public interface IUpdateSource
{
    /// <summary>The newest published release, or null when there's none the app can install.</summary>
    Task<Release?> LatestAsync(CancellationToken ct);

    /// <summary>Downloads its installer and checks it. Returns the file. Throws <see cref="LedException"/> when it can't be trusted.</summary>
    Task<string> DownloadAsync(Release release, IProgress<double> progress, CancellationToken ct);

    /// <summary>Deletes everything downloaded.</summary>
    Task CleanUpAsync();
}

/// <summary>
/// The app's releases on GitHub. It only asks which release is the newest: nothing about the user or their devices
/// is sent. Downloads go to a folder of their own, which is emptied after an update, and after one that failed.
/// </summary>
/// <remarks>
/// It uses the website, not GitHub's API: the API allows 60 requests an hour per internet address, and many
/// providers share one address between all their customers.
/// </remarks>
public sealed partial class GitHubReleases : IUpdateSource
{
    public const string Repo = "Shadiul/home-control";
    const long MaxSize = 400_000_000;
    const string Sums = "SHA256SUMS.txt";

    static readonly string Releases = $"https://github.com/{Repo}/releases";

    readonly HttpClient http;
    readonly string folder;

    /// <param name="folder">Where downloads go. Everything in it is deleted by <see cref="CleanUpAsync"/>.</param>
    public GitHubReleases(string folder, HttpMessageHandler? handler = null)
    {
        this.folder = folder;
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false }); // see GetAsync
        http.Timeout = Timeout.InfiniteTimeSpan; // a slow download is fine; a stalled one is caught below
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HomeControl");
    }

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name, "Updates");

    [GeneratedRegex(@"/releases/tag/v(\d{1,5}\.\d{1,5}\.\d{1,5})$")]
    private static partial Regex TagPage();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256();

    /// <summary>Only GitHub, over HTTPS: its site, and the servers it keeps release files on.</summary>
    public static bool IsGitHub(Uri u) => u is { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true }
        && (u.Host == "github.com" || u.Host.EndsWith(".githubusercontent.com", StringComparison.Ordinal));

    /// <summary>Follows redirects itself, so that a release file can't lead anywhere but GitHub.</summary>
    async Task<HttpResponseMessage> GetAsync(string address, CancellationToken ct)
    {
        var url = new Uri(address);
        for (int hop = 0; hop < 5; hop++)
        {
            if (!IsGitHub(url)) throw new LedException("The release points to another website, so it wasn't downloaded.");
            var reply = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)reply.StatusCode is < 300 or >= 400 || reply.Headers.Location is not { } next) return reply;
            reply.Dispose();
            url = new Uri(url, next);
        }
        throw new LedException("GitHub kept sending the download elsewhere. Try again later.");
    }

    public async Task<Release?> LatestAsync(CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            // The site sends "latest" on to the newest published release (never a draft or a pre-release),
            // or to the list of releases when there's none.
            using var reply = await http.GetAsync(Releases + "/latest", HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (reply.StatusCode == HttpStatusCode.NotFound) return null;
            if (reply.Headers.Location is not { } location) throw new LedException($"GitHub answered with an error ({(int)reply.StatusCode}). Try again later.");
            if (VersionOf(new Uri(new Uri(Releases), location)) is not { } version) return null;

            string files = $"{Releases}/download/v{version}/", name = $"HomeControl-{version}-setup-x64.exe";
            using var sums = await GetAsync(files + Sums, limit.Token);
            if (!sums.IsSuccessStatusCode || sums.Content.Headers.ContentLength > 100_000) return null;
            return ChecksumOf(name, await sums.Content.ReadAsStringAsync(limit.Token)) is { } sha
                ? new Release(version, $"{Releases}/tag/v{version}", files + name, name, sha) : null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new LedException("Can't reach GitHub. Check the internet connection.");
        }
    }

    /// <summary>The version of a release's page, or null when it isn't a page of this project's releases.</summary>
    public static Version? VersionOf(Uri page) =>
        IsGitHub(page) && page.Host == "github.com" && page.AbsoluteUri.StartsWith(Releases + "/tag/", StringComparison.Ordinal)
        && TagPage().Match(page.AbsolutePath) is { Success: true } m && Version.TryParse(m.Groups[1].Value, out var v) ? v : null;

    /// <summary>A file's checksum from a SHA256SUMS.txt, in lower case, or null when it isn't listed.</summary>
    public static string? ChecksumOf(string name, string sums)
    {
        foreach (var line in sums.Split('\n'))
        {
            var parts = line.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && parts[1].TrimStart('*') == name && Sha256().IsMatch(parts[0].ToLowerInvariant())) return parts[0].ToLowerInvariant();
        }
        return null;
    }

    public async Task<string> DownloadAsync(Release release, IProgress<double> progress, CancellationToken ct)
    {
        string file = Path.Combine(folder, release.SetupName), partial = file + ".part";
        using var stalled = CancellationTokenSource.CreateLinkedTokenSource(ct);
        void Alive() => stalled.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            await CleanUpAsync();
            Directory.CreateDirectory(folder);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long done = 0;
            Alive();
            using (var reply = await GetAsync(release.Setup, stalled.Token))
            {
                reply.EnsureSuccessStatusCode();
                long size = reply.Content.Headers.ContentLength ?? 0;
                await using var from = await reply.Content.ReadAsStreamAsync(stalled.Token);
                await using var to = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
                var buffer = new byte[1 << 16];
                int n;
                while ((n = await from.ReadAsync(buffer, stalled.Token)) > 0)
                {
                    Alive();
                    done += n;
                    if (done > MaxSize) throw new LedException("The download is far larger than it should be, so it was stopped.");
                    hash.AppendData(buffer, 0, n);
                    await to.WriteAsync(buffer.AsMemory(0, n), stalled.Token);
                    if (size > 0) progress.Report(Math.Min(1, done / (double)size));
                }
            }
            if (Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant() != release.Sha256)
                throw new LedException("The download doesn't match its checksum, so it was deleted. Try again.");
            File.Move(partial, file, overwrite: true);
            return file;
        }
        catch (Exception e)
        {
            await CleanUpAsync();
            throw e switch
            {
                LedException => e,
                OperationCanceledException when ct.IsCancellationRequested => e,
                HttpRequestException or OperationCanceledException => new LedException("The download was interrupted. Check the internet connection and try again."),
                IOException or UnauthorizedAccessException => new LedException("Couldn't save the download: " + e.Message),
                _ => e,
            };
        }
    }

    /// <summary>The installer that just updated the app can still hold its own file for a moment, so this tries a few times.</summary>
    public async Task CleanUpAsync()
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt + 1));
            }
        }
    }
}

/// <summary>Updates in demo mode: there's always a newer version, and it's never really downloaded.</summary>
public sealed class DemoReleases : IUpdateSource
{
    public async Task<Release?> LatestAsync(CancellationToken ct)
    {
        await Task.Delay(900, ct);
        var now = Version.Parse(AppInfo.Version);
        return new Release(new Version(now.Major, now.Minor + 1, 0), $"https://github.com/{GitHubReleases.Repo}/releases", "", "", "");
    }

    public async Task<string> DownloadAsync(Release release, IProgress<double> progress, CancellationToken ct)
    {
        for (int i = 1; i <= 20; i++)
        {
            await Task.Delay(120, ct);
            progress.Report(i / 20.0);
        }
        return "";
    }

    public Task CleanUpAsync() => Task.CompletedTask;
}
