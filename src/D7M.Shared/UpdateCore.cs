using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace D7M.Core;

/// <summary>A file attached to a GitHub release. ApiUrl downloads it (also from a private repo, with a token);
/// Sha256 is the digest GitHub computed when it was uploaded.</summary>
public record ReleaseAsset(string Name, string ApiUrl, long Size, string? Sha256);

public record Release(string Version, string? Notes, IReadOnlyList<ReleaseAsset> Assets);

/// <summary>Which file of a release updates this copy of D7M.</summary>
public enum UpdateTarget { WindowsSetup, WindowsPortableX64, WindowsPortableArm64, LinuxX64, LinuxArm64 }

/// <summary>Self-update logic shared by the Windows and Linux hosts: reading the latest release, picking the file for
/// this copy, downloading it and checking it against GitHub's SHA-256. Each host applies the file its own way.</summary>
public static class UpdateCore
{
    /// <summary>How often D7M looks for a new version while it runs.</summary>
    public static readonly TimeSpan CheckEvery = TimeSpan.FromHours(6);

    /// <summary>"auto" downloads a new version and installs it when D7M closes (or on Restart now), "notify" only says
    /// one is out, "off" never checks on its own.</summary>
    public static string Mode(string? v) => v is "notify" or "off" ? v : "auto";

    public static bool Due(DateTime? last, DateTime now) => last is not { } l || now - l >= CheckEvery || l > now;

    public static bool IsNewer(string latest, string current) =>
        Version.TryParse(latest.TrimStart('v'), out var l) && Version.TryParse(current.TrimStart('v'), out var c) && l > c;

    public static UpdateTarget TargetFor(bool linux, bool installed, Architecture arch) => (linux, installed, arch) switch
    {
        (true, _, Architecture.Arm64) => UpdateTarget.LinuxArm64,
        (true, _, _) => UpdateTarget.LinuxX64,
        (false, true, _) => UpdateTarget.WindowsSetup,      // the setup is x64; it also runs on ARM64 Windows
        (false, false, Architecture.Arm64) => UpdateTarget.WindowsPortableArm64,
        _ => UpdateTarget.WindowsPortableX64,
    };

    /// <summary>The release file for a target, by the names build.ps1 gives them.</summary>
    public static ReleaseAsset? Pick(Release r, UpdateTarget t) => r.Assets.FirstOrDefault(a =>
    {
        var n = a.Name.ToLowerInvariant();
        return t switch
        {
            UpdateTarget.WindowsSetup => n.Contains("setup") && n.EndsWith(".exe"),
            UpdateTarget.WindowsPortableArm64 => n.EndsWith("-arm64-portable.exe"),
            UpdateTarget.WindowsPortableX64 => n.EndsWith("-portable.exe") && !n.Contains("arm64"),
            UpdateTarget.LinuxArm64 => n.EndsWith("linux-arm64.tar.gz"),
            UpdateTarget.LinuxX64 => n.EndsWith("linux-x64.tar.gz"),
            _ => false,
        };
    });

    public static Release Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        static string? Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var assets = root.TryGetProperty("assets", out var arr) && arr.ValueKind == JsonValueKind.Array
            ? arr.EnumerateArray().Select(a => new ReleaseAsset(
                Str(a, "name") ?? "", Str(a, "url") ?? "", a.TryGetProperty("size", out var s) && s.TryGetInt64(out var sz) ? sz : 0,
                Str(a, "digest") is { } d && d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? d[7..].ToLowerInvariant() : null)).ToList()
            : new List<ReleaseAsset>();
        return new Release((Str(root, "tag_name") ?? "").TrimStart('v'), Str(root, "body"), assets);
    }

    private static HttpRequestMessage Req(string url, string accept, string? token)
    {
        var r = new HttpRequestMessage(HttpMethod.Get, url);
        r.Headers.Accept.ParseAdd(accept);
        r.Headers.UserAgent.ParseAdd("D7M-Services");
        if (!string.IsNullOrEmpty(token)) r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return r;
    }

    /// <summary>The newest release, or null when GitHub answers 404 (the repo is private and there's no token).</summary>
    public static async Task<Release?> LatestAsync(HttpClient http, string repo, string? token, CancellationToken ct = default)
    {
        using var res = await http.SendAsync(Req($"https://api.github.com/repos/{repo}/releases/latest", "application/vnd.github+json", token), ct);
        if (res.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        res.EnsureSuccessStatusCode();
        return Parse(await res.Content.ReadAsStringAsync(ct));
    }

    /// <summary>Downloads an asset into a folder and checks its SHA-256. A file already there with the right digest
    /// isn't downloaded again. Throws, and leaves nothing behind, if the digest is missing or doesn't match.</summary>
    public static async Task<string> DownloadAsync(HttpClient http, ReleaseAsset asset, string? token, string dir, Action<double>? progress = null, CancellationToken ct = default)
    {
        if (asset.Sha256 == null) throw new InvalidOperationException("GitHub has no SHA-256 for " + asset.Name + ", so it can't be checked.");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, Path.GetFileName(asset.Name));
        if (File.Exists(file) && await Sha256Async(file, ct) == asset.Sha256) { progress?.Invoke(100); return file; }
        var part = file + ".part";
        try
        {
            using (var res = await http.SendAsync(Req(asset.ApiUrl, "application/octet-stream", token), HttpCompletionOption.ResponseHeadersRead, ct))
            {
                res.EnsureSuccessStatusCode();
                var total = res.Content.Headers.ContentLength ?? asset.Size;
                await using var src = await res.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(part);
                var buf = new byte[1 << 18]; long got = 0; int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    got += n;
                    if (total > 0) progress?.Invoke(Math.Min(100, got * 100.0 / total));
                }
            }
            var sum = await Sha256Async(part, ct);
            if (sum != asset.Sha256) throw new InvalidDataException($"{asset.Name} doesn't match GitHub's SHA-256 (got {sum}), so it wasn't used.");
            File.Move(part, file, overwrite: true);
            return file;
        }
        finally { try { File.Delete(part); } catch { } }
    }

    public static async Task<string> Sha256Async(string file, CancellationToken ct = default)
    {
        await using var s = File.OpenRead(file);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(s, ct));
    }

    /// <summary>Swaps a running executable for a new one: the running file is renamed to .old (Windows allows that,
    /// Linux too), the new one takes its name. Puts the old one back if the swap fails.</summary>
    public static void ReplaceExecutable(string running, string fresh)
    {
        var old = running + ".old";
        try { File.Delete(old); } catch { }
        File.Move(running, old);
        try { File.Copy(fresh, running, overwrite: true); }
        catch { try { File.Move(old, running, overwrite: true); } catch { } throw; }
    }

    /// <summary>Removes the .old file a previous update left next to the executable.</summary>
    public static void CleanUpOld(string running)
    {
        try { File.Delete(running + ".old"); } catch { }
    }

    /// <summary>A copy started by an update waits for the copy that started it to close, so they don't both run.</summary>
    public static void WaitForPreviousCopy(string? pid)
    {
        if (!int.TryParse(pid, out var id)) return;
        try { using var p = System.Diagnostics.Process.GetProcessById(id); p.WaitForExit(20_000); } catch { /* already gone */ }
    }
}
