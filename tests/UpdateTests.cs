using System.Net;
using System.Security.Cryptography;
using System.Text;
using HomeControl.Core;
using Xunit;

namespace HomeControl.Tests;

public sealed class UpdateTests : IDisposable
{
    const string Files = "https://github.com/Shadiul/home-control/releases/download/v9.1.0/";
    const string Setup = "HomeControl-9.1.0-setup-x64.exe";
    static readonly byte[] Installer = Encoding.ASCII.GetBytes(new string('x', 200_000));

    readonly string folder = Path.Combine(Path.GetTempPath(), "hc-update-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    static string SumsFile => $"{Sha(Installer)}  {Setup}\n";
    static Release Found => new(new Version(9, 1, 0), "", Files + Setup, Setup, Sha(Installer));

    /// <summary>Answers requests from a list of addresses, and remembers what was asked.</summary>
    sealed class FakeWeb(Func<string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<string> Asked = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(request.RequestUri!.ToString());
            return Task.FromResult(answer(request.RequestUri.ToString()));
        }
    }

    static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    static HttpResponseMessage Moved(string to) => new(HttpStatusCode.Found) { Headers = { Location = new Uri(to) } };

    /// <summary>GitHub as it really answers: release files are on another server of theirs.</summary>
    static FakeWeb Web(byte[] installer, string? sums = null, string latest = "https://github.com/Shadiul/home-control/releases/tag/v9.1.0",
                       string storage = "https://release-assets.githubusercontent.com/") => new(url =>
        url.EndsWith("/releases/latest") ? Moved(latest)
        : url.StartsWith(Files) ? Moved(storage + url[Files.Length..])
        : url.EndsWith("SHA256SUMS.txt") ? Ok(Encoding.ASCII.GetBytes(sums ?? SumsFile))
        : url.EndsWith(".exe") ? Ok(installer) : new HttpResponseMessage(HttpStatusCode.NotFound));

    static readonly IProgress<double> Quiet = new Progress<double>();

    [Fact]
    public async Task A_release_is_found_downloaded_checked_and_cleaned_up()
    {
        var web = Web(Installer);
        var source = new GitHubReleases(folder, web);
        var r = await source.LatestAsync(default);
        Assert.Equal((new Version(9, 1, 0), "https://github.com/Shadiul/home-control/releases/tag/v9.1.0"), (r!.Version, r.Page));

        string file = await source.DownloadAsync(r, Quiet, default);
        Assert.Equal(Installer, File.ReadAllBytes(file));
        Assert.Equal([Path.Combine(folder, Setup)], Directory.GetFiles(folder)); // no partial file left
        Assert.Equal(["https://github.com/Shadiul/home-control/releases/latest", Files + "SHA256SUMS.txt", "https://release-assets.githubusercontent.com/SHA256SUMS.txt",
                      Files + Setup, "https://release-assets.githubusercontent.com/" + Setup], web.Asked);

        await source.CleanUpAsync();
        Assert.False(Directory.Exists(folder));
        await source.CleanUpAsync(); // nothing there is fine
    }

    [Theory]
    [InlineData("https://github.com/Shadiul/home-control/releases/tag/v9.1.0", "9.1.0")]
    [InlineData("https://github.com/Shadiul/home-control/releases", null)] // nothing is published yet
    [InlineData("https://github.com/Shadiul/home-control/releases/tag/nightly", null)]
    [InlineData("https://github.com/Shadiul/home-control/releases/tag/v9.1.0-beta", null)]
    [InlineData("https://github.com/someone/home-control/releases/tag/v9.1.0", null)]
    [InlineData("https://github.com/someone/x?/Shadiul/home-control/releases/tag/v9.1.0", null)]
    [InlineData("https://github.com.example.com/Shadiul/home-control/releases/tag/v9.1.0", null)]
    [InlineData("http://github.com/Shadiul/home-control/releases/tag/v9.1.0", null)]
    public async Task Only_this_projects_published_releases_count(string latest, string? version)
    {
        Assert.Equal(version, GitHubReleases.VersionOf(new Uri(latest))?.ToString());
        Assert.Equal(version, (await new GitHubReleases(folder, Web(Installer, latest: latest)).LatestAsync(default))?.Version.ToString());
    }

    [Fact]
    public async Task A_release_without_a_checksum_for_the_installer_is_ignored()
    {
        Assert.Null(await new GitHubReleases(folder, Web(Installer, sums: $"{Sha(Installer)}  something-else.exe\n")).LatestAsync(default));
        var noSums = new FakeWeb(url => url.EndsWith("latest") ? Moved("https://github.com/Shadiul/home-control/releases/tag/v9.1.0") : new HttpResponseMessage(HttpStatusCode.NotFound));
        Assert.Null(await new GitHubReleases(folder, noSums).LatestAsync(default));
    }

    [Fact]
    public async Task Bad_downloads_are_refused_and_deleted()
    {
        async Task<string> Fails(FakeWeb web)
        {
            var e = await Assert.ThrowsAsync<LedException>(() => new GitHubReleases(folder, web).DownloadAsync(Found, Quiet, default));
            Assert.False(Directory.Exists(folder)); // nothing is kept
            return e.Message;
        }
        var changed = (byte[])Installer.Clone();
        changed[5] ^= 1;
        Assert.Contains("doesn't match", await Fails(Web(changed)));
        Assert.Contains("doesn't match", await Fails(Web(Installer[..^10])));
        Assert.Contains("doesn't match", await Fails(Web([.. Installer, 1])));
        Assert.Contains("interrupted", await Fails(new FakeWeb(_ => new HttpResponseMessage(HttpStatusCode.BadGateway))));
        foreach (var elsewhere in new[] { "https://example.com/", "http://release-assets.githubusercontent.com/", "https://githubusercontent.com.example.com/" })
            Assert.Contains("another website", await Fails(Web(Installer, storage: elsewhere)));
        Assert.Contains("elsewhere", await Fails(new FakeWeb(url => Moved(url)))); // round and round
    }

    [Fact]
    public async Task Cancelling_a_download_deletes_it()
    {
        using var stop = new CancellationTokenSource();
        var source = new GitHubReleases(folder, Web(Installer));
        var progress = new Stop(stop);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.DownloadAsync(Found, progress, stop.Token));
        Assert.False(Directory.Exists(folder));
    }

    sealed class Stop(CancellationTokenSource cts) : IProgress<double>
    {
        public void Report(double value) => cts.Cancel();
    }

    [Fact]
    public async Task Githubs_answers_are_explained()
    {
        Task<Release?> Ask(HttpStatusCode code) => new GitHubReleases(folder, new FakeWeb(_ => new HttpResponseMessage(code))).LatestAsync(default);
        Assert.Null(await Ask(HttpStatusCode.NotFound)); // nothing is published yet
        Assert.Contains("error (429)", (await Assert.ThrowsAsync<LedException>(() => Ask(HttpStatusCode.TooManyRequests))).Message);
        Assert.Contains("error (500)", (await Assert.ThrowsAsync<LedException>(() => Ask(HttpStatusCode.InternalServerError))).Message);
        var offline = new GitHubReleases(folder, new FakeWeb(_ => throw new HttpRequestException("no")));
        Assert.Contains("Can't reach GitHub", (await Assert.ThrowsAsync<LedException>(() => offline.LatestAsync(default))).Message);
    }

    [Theory]
    [InlineData("{0}  {1}\n", true)]
    [InlineData("{0} *{1}\r\n", true)]
    [InlineData("ffff  {1}\n", false)]
    [InlineData("{0}  other.exe\n", false)]
    public void Checksum_files_are_read(string line, bool found) =>
        Assert.Equal(found ? Sha(Installer) : null, GitHubReleases.ChecksumOf(Setup, "# comment\n" + string.Format(line, Sha(Installer).ToUpperInvariant(), Setup)));

    [Fact]
    public void Update_settings_are_kept()
    {
        var c = AppConfig.Parse("{}");
        Assert.True(c.Updates.Auto);
        (c.Updates.Auto, c.Updates.Dismissed, c.Updates.LastVersion) = (false, "9.1.0", "2.10.0");
        var again = AppConfig.Parse(c.ToText()).Updates;
        Assert.Equal((false, "9.1.0", "2.10.0"), (again.Auto, again.Dismissed, again.LastVersion));
    }

    [Fact]
    public void Version_ten_is_newer_than_nine() => Assert.True(new Version("2.10.0") > new Version("2.9.0"));
}
