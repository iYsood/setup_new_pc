using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;

namespace D7M.Core;

public record UpdateInfo(string Current, string? Latest, bool Available, string? Notes, string? Error, string? AssetApiUrl, long Size);

/// <summary>Checks this app's GitHub releases and installs a newer setup.</summary>
public static class SelfUpdate
{
    public static string Current => typeof(SelfUpdate).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    private static HttpRequestMessage Req(string url, string accept)
    {
        var r = new HttpRequestMessage(HttpMethod.Get, url);
        r.Headers.Accept.ParseAdd(accept);
        var token = Secret.Unprotect(Settings.Current.GitHubToken);
        if (!string.IsNullOrEmpty(token)) r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return r;
    }

    public static async Task<UpdateInfo> CheckAsync()
    {
        try
        {
            using var res = await Net.Http.SendAsync(Req($"https://api.github.com/repos/{Settings.Current.UpdateRepo}/releases/latest", "application/vnd.github+json"));
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound)
                return new UpdateInfo(Current, null, false, null, "private", null, 0);
            res.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var tag = doc.RootElement.GetProperty("tag_name").GetString()!.TrimStart('v');
            var asset = doc.RootElement.GetProperty("assets").EnumerateArray().FirstOrDefault(a => a.GetProperty("name").GetString()!.Contains("Setup", StringComparison.OrdinalIgnoreCase));
            var newer = Version.TryParse(tag, out var lv) && Version.TryParse(Current, out var cv) && lv > cv;
            return new UpdateInfo(Current, tag, newer && asset.ValueKind != JsonValueKind.Undefined,
                doc.RootElement.TryGetProperty("body", out var b) ? b.GetString() : null, null,
                asset.ValueKind != JsonValueKind.Undefined ? asset.GetProperty("url").GetString() : null,
                asset.ValueKind != JsonValueKind.Undefined ? asset.GetProperty("size").GetInt64() : 0);
        }
        catch (Exception ex) { return new UpdateInfo(Current, null, false, null, ex.Message, null, 0); }
    }

    /// <summary>Downloads the new setup and runs it silently; the setup closes this app and restarts it.</summary>
    public static async Task InstallAsync(Action<double> progress)
    {
        var info = await CheckAsync();
        if (!info.Available || info.AssetApiUrl == null) throw new Exception("No newer version to install.");
        var file = Path.Combine(Paths.Downloads, "self", $"D7M-Services-Setup-{info.Latest}.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using (var res = await Net.Http.SendAsync(Req(info.AssetApiUrl, "application/octet-stream"), HttpCompletionOption.ResponseHeadersRead))
        {
            res.EnsureSuccessStatusCode();
            var total = res.Content.Headers.ContentLength ?? info.Size;
            await using var src = await res.Content.ReadAsStreamAsync();
            await using var dst = File.Create(file);
            var buf = new byte[1 << 18]; long got = 0; int n;
            while ((n = await src.ReadAsync(buf)) > 0) { await dst.WriteAsync(buf.AsMemory(0, n)); got += n; if (total > 0) progress(got * 100.0 / total); }
        }
        Log.Info($"Installing D7M Services {info.Latest}");
        Process.Start(new ProcessStartInfo(file, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS") { UseShellExecute = true });
    }
}
