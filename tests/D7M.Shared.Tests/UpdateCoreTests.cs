using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using D7M.Core;

namespace D7M.Shared.Tests;

/// <summary>Self-update: picking the right release file and refusing any download that doesn't match GitHub's SHA-256.</summary>
public class UpdateCoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("d7m-upd-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    // The file names build.ps1 gives a release (1.4.0's, as GitHub lists them).
    private static Release Sample(string? setupDigest = "sha256:AB") => new("1.4.0", "notes", new[]
    {
        new ReleaseAsset("D7M-Services-1.4.0-arm64-portable.exe", "u1", 1, "1"),
        new ReleaseAsset("d7m-services-1.4.0-linux-arm64.tar.gz", "u2", 1, "2"),
        new ReleaseAsset("d7m-services-1.4.0-linux-x64.tar.gz", "u3", 1, "3"),
        new ReleaseAsset("D7M-Services-1.4.0-portable.exe", "u4", 1, "4"),
        new ReleaseAsset("D7M-Services-Setup-1.4.0.exe", "u5", 1, setupDigest),
    });

    [Theory]
    [InlineData(UpdateTarget.WindowsSetup, "D7M-Services-Setup-1.4.0.exe")]
    [InlineData(UpdateTarget.WindowsPortableX64, "D7M-Services-1.4.0-portable.exe")]
    [InlineData(UpdateTarget.WindowsPortableArm64, "D7M-Services-1.4.0-arm64-portable.exe")]
    [InlineData(UpdateTarget.LinuxX64, "d7m-services-1.4.0-linux-x64.tar.gz")]
    [InlineData(UpdateTarget.LinuxArm64, "d7m-services-1.4.0-linux-arm64.tar.gz")]
    public void Picks_the_file_for_each_kind_of_copy(UpdateTarget t, string name) => Assert.Equal(name, UpdateCore.Pick(Sample(), t)?.Name);

    [Theory]
    [InlineData(false, true, Architecture.X64, UpdateTarget.WindowsSetup)]
    [InlineData(false, true, Architecture.Arm64, UpdateTarget.WindowsSetup)]
    [InlineData(false, false, Architecture.X64, UpdateTarget.WindowsPortableX64)]
    [InlineData(false, false, Architecture.Arm64, UpdateTarget.WindowsPortableArm64)]
    [InlineData(true, false, Architecture.X64, UpdateTarget.LinuxX64)]
    [InlineData(true, false, Architecture.Arm64, UpdateTarget.LinuxArm64)]
    public void Target_follows_platform_install_and_cpu(bool linux, bool installed, Architecture arch, UpdateTarget want) =>
        Assert.Equal(want, UpdateCore.TargetFor(linux, installed, arch));

    [Theory]
    [InlineData("1.4.0", "1.3.0", true)]
    [InlineData("v1.10.0", "1.9.9", true)]
    [InlineData("1.4.0", "1.4.0", false)]
    [InlineData("1.3.9", "1.4.0", false)]
    [InlineData("nightly", "1.4.0", false)]
    public void Compares_versions_as_numbers(string latest, string current, bool newer) => Assert.Equal(newer, UpdateCore.IsNewer(latest, current));

    [Theory]
    [InlineData(null, "auto")]
    [InlineData("auto", "auto")]
    [InlineData("notify", "notify")]
    [InlineData("off", "off")]
    [InlineData("bogus", "auto")]
    public void Mode_defaults_to_automatic(string? v, string want) => Assert.Equal(want, UpdateCore.Mode(v));

    [Fact]
    public void Checks_again_after_six_hours_or_if_the_clock_went_back()
    {
        var now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(UpdateCore.Due(null, now));
        Assert.False(UpdateCore.Due(now.AddHours(-5), now));
        Assert.True(UpdateCore.Due(now.AddHours(-6), now));
        Assert.True(UpdateCore.Due(now.AddDays(2), now));
    }

    [Fact]
    public void Parses_a_github_release_with_digests()
    {
        var r = UpdateCore.Parse("""
            { "tag_name": "v1.5.0", "body": "## new",
              "assets": [ { "name": "D7M-Services-Setup-1.5.0.exe", "url": "https://api.github.com/x/1", "size": 10, "digest": "sha256:ABCDEF" },
                          { "name": "old.exe", "url": "https://api.github.com/x/2", "size": 5, "digest": null } ] }
            """);
        Assert.Equal("1.5.0", r.Version);
        Assert.Equal("## new", r.Notes);
        Assert.Equal(new ReleaseAsset("D7M-Services-Setup-1.5.0.exe", "https://api.github.com/x/1", 10, "abcdef"), r.Assets[0]);
        Assert.Null(r.Assets[1].Sha256);
    }

    // ---------- downloads ----------
    private sealed class FakeGitHub(byte[] body) : HttpMessageHandler
    {
        public int Requests;
        public string? Auth;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            Auth = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
        }
    }
    private static readonly byte[] Body = Encoding.UTF8.GetBytes("new D7M build");
    private static string Sha(byte[] b) => Convert.ToHexStringLower(SHA256.HashData(b));

    [Fact]
    public async Task Download_keeps_a_file_that_matches_and_reuses_it()
    {
        var gh = new FakeGitHub(Body);
        using var http = new HttpClient(gh);
        var asset = new ReleaseAsset("D7M-Services-Setup-9.0.0.exe", "https://api.github.com/a/1", Body.Length, Sha(Body));
        var progress = new List<double>();
        var file = await UpdateCore.DownloadAsync(http, asset, "tok", _dir, progress.Add, TestContext.Current.CancellationToken);
        Assert.Equal(Body, File.ReadAllBytes(file));
        Assert.Equal("Bearer tok", gh.Auth);
        Assert.Equal(100, progress.Last());
        await UpdateCore.DownloadAsync(http, asset, null, _dir, ct: TestContext.Current.CancellationToken);
        Assert.Equal(1, gh.Requests);   // already there and checked: not fetched again
    }

    [Fact]
    public async Task Download_refuses_a_file_that_doesnt_match()
    {
        using var http = new HttpClient(new FakeGitHub(Body));
        var asset = new ReleaseAsset("D7M-Services-Setup-9.0.0.exe", "https://api.github.com/a/2", Body.Length, Sha(Encoding.UTF8.GetBytes("something else")));
        Assert.Equal("upMismatch", (await Assert.ThrowsAsync<AppError>(() => UpdateCore.DownloadAsync(http, asset, null, _dir, ct: TestContext.Current.CancellationToken))).Key);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task Download_refuses_a_file_without_a_digest()
    {
        using var http = new HttpClient(new FakeGitHub(Body));
        Assert.Equal("upNoSha", (await Assert.ThrowsAsync<AppError>(() => UpdateCore.DownloadAsync(http, new ReleaseAsset("a.exe", "u", 1, null), null, _dir, ct: TestContext.Current.CancellationToken))).Key);
    }

    [Fact]
    public void Replaces_an_executable_and_keeps_the_old_one_until_cleanup()
    {
        var exe = Path.Combine(_dir, "app.exe"); var fresh = Path.Combine(_dir, "new.exe");
        File.WriteAllText(exe, "v1"); File.WriteAllText(fresh, "v2");
        UpdateCore.ReplaceExecutable(exe, fresh);
        Assert.Equal("v2", File.ReadAllText(exe));
        Assert.Equal("v1", File.ReadAllText(exe + ".old"));
        UpdateCore.CleanUpOld(exe);
        Assert.False(File.Exists(exe + ".old"));
    }

    [Fact]
    public void A_failed_replace_puts_the_old_executable_back()
    {
        var exe = Path.Combine(_dir, "app.exe");
        File.WriteAllText(exe, "v1");
        Assert.ThrowsAny<IOException>(() => UpdateCore.ReplaceExecutable(exe, Path.Combine(_dir, "missing.exe")));
        Assert.Equal("v1", File.ReadAllText(exe));
    }
}
