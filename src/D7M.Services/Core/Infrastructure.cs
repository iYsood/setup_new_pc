using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Web.WebView2.Core;

namespace D7M.Core;

public static class Paths
{
    public static string Data { get; } = Ensure(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "D7M Services"));
    public static string Logs => Ensure(Path.Combine(Data, "logs"));
    public static string Downloads => Ensure(Path.Combine(Data, "downloads"));
    public static string WebViewData => Ensure(Path.Combine(Data, "webview"));
    public static string SettingsFile => Path.Combine(Data, "settings.json");
    public const string ApacheRoot = @"C:\Apache24";
    public const string PhpRoot = @"C:\php";
    public static string PhpCurrent => Path.Combine(PhpRoot, "current");
    public static string Ensure(string p) { Directory.CreateDirectory(p); return p; }
}

public static class Json
{
    public static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };
}

public record LogEntry(string Time, string Level, string Message);

public static class Log
{
    private static readonly object Gate = new();
    public static readonly List<LogEntry> Entries = new();
    public static event Action<LogEntry>? Added;

    public static void Info(string m) => Write("i", m);
    public static void Ok(string m) => Write("s", m);
    public static void Warn(string m) => Write("w", m);
    public static void Error(string m, Exception? ex = null) => Write("e", ex == null ? m : $"{m}: {ex.Message}", ex);

    private static void Write(string level, string message, Exception? ex = null)
    {
        var e = new LogEntry(DateTime.Now.ToString("HH:mm:ss"), level, message);
        lock (Gate)
        {
            Entries.Add(e);
            if (Entries.Count > 2000) Entries.RemoveAt(0);
            try
            {
                File.AppendAllText(Path.Combine(Paths.Logs, $"d7m-{DateTime.Now:yyyyMMdd}.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{(ex != null ? Environment.NewLine + ex : "")}{Environment.NewLine}");
            }
            catch { /* logging must never throw */ }
        }
        try { Added?.Invoke(e); } catch { }
    }
}

public class SettingsData
{
    public string Lang { get; set; } = "en";
    public string Theme { get; set; } = "light";
    public bool TrayOnClose { get; set; } = false;
    public List<string> VsWorkloads { get; set; } = new() { "net", "cpp" };
    public List<string> OfficeLangs { get; set; } = new() { "en-us", "ar-sa" };
    public bool ShowSplash { get; set; } = true;
    /// <summary>Light mode: "auto" (on for weak PCs), "on" or "off". The UI applies it.</summary>
    public string Lite { get; set; } = "auto";
    public List<CustomApp> CustomApps { get; set; } = new();
    public string UpdateRepo { get; set; } = "iYsood/setup_new_pc";
    public string GitHubToken { get; set; } = "";   // DPAPI-protected
    /// <summary>D7M's own updates: "auto", "notify" or "off" (see UpdateCore.Mode).</summary>
    public string AutoUpdate { get; set; } = "auto";
    public DateTime? LastUpdateCheck { get; set; }

    public static string LiteMode(string? v) => v is "on" or "off" ? v : "auto";
}

public static class Settings
{
    public static SettingsData Current { get; private set; } = new();
    public static void Load()
    {
        try
        {
            if (File.Exists(Paths.SettingsFile))
                Current = JsonSerializer.Deserialize<SettingsData>(File.ReadAllText(Paths.SettingsFile), Json.Opts) ?? new();
        }
        catch (Exception ex) { Log.Warn("Settings file was unreadable, using defaults: " + ex.Message); Current = new(); }
    }
    public static void Save()
    {
        try { File.WriteAllText(Paths.SettingsFile, JsonSerializer.Serialize(Current, Json.Opts)); }
        catch (Exception ex) { Log.Warn("Couldn't save settings: " + ex.Message); }
    }
}

public static class SingleInstance
{
    private const string Name = "D7M.Services.SingleInstance";
    private static Mutex? _mutex;
    public static event Action? Activated;

    public static bool TryAcquire()
    {
        _mutex = new Mutex(true, Name, out var created);
        if (!created) return false;
        _ = Task.Run(ListenAsync);
        return true;
    }

    private static async Task ListenAsync()
    {
        while (true)
        {
            try
            {
                using var server = new NamedPipeServerStream(Name, PipeDirection.In, 1);
                await server.WaitForConnectionAsync();
                Activated?.Invoke();
            }
            catch { await Task.Delay(500); }
        }
    }

    public static void SignalExisting()
    {
        // This copy was just started by the user, so it may hand the foreground to the running copy;
        // without this, Windows only flashes the running copy's taskbar button.
        AllowSetForegroundWindow(-1 /* ASFW_ANY */);
        try { using var c = new NamedPipeClientStream(".", Name, PipeDirection.Out); c.Connect(1500); }
        catch { }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}

public static class Shell
{
    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn($"Couldn't open {url}: {ex.Message}"); }
    }
    public static void OpenFolder(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path)) Process.Start("explorer.exe", $"\"{path}\"");
            else { Log.Warn($"Folder not found: {path}"); return; }
            Log.Info($"Opened {path} in File Explorer");
        }
        catch (Exception ex) { Log.Warn($"Couldn't open {path}: {ex.Message}"); }
    }
    /// <summary>Synchronous hidden run for quick commands (never call the async version with .Result from the UI thread).</summary>
    public static (int code, string output) RunSync(string exe, string args, int timeoutMs = 30000)
    {
        var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        var outTask = p.StandardOutput.ReadToEndAsync();
        var errTask = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } }
        return (p.HasExited ? p.ExitCode : -1, outTask.GetAwaiter().GetResult() + errTask.GetAwaiter().GetResult());
    }

    public static void Launch(string exe, string args = "")
    {
        try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) ?? "" }); }
        catch (Exception ex) { Log.Warn($"Couldn't start {exe}: {ex.Message}"); }
    }

    /// <summary>Runs a process hidden and returns exit code plus combined output.</summary>
    public static async Task<(int code, string output)> RunAsync(string exe, string args, string? cwd = null, CancellationToken ct = default, int timeoutMs = 0)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = cwd ?? Environment.CurrentDirectory,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        EnvPath.ApplyFreshPath(psi);
        using var p = new Process { StartInfo = psi };
        var sb = new StringBuilder();
        p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
        p.Start();
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeoutMs > 0) cts.CancelAfter(timeoutMs);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }
        lock (sb) return (p.ExitCode, sb.ToString());
    }
}

public static class Net
{
    public const string BrowserUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36 D7MServices/1.0";
    public static readonly HttpClient Http = Create();
    private static HttpClient Create()
    {
        var h = new HttpClientHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 10, AutomaticDecompression = System.Net.DecompressionMethods.All };
        var c = new HttpClient(h) { Timeout = TimeSpan.FromMinutes(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd(BrowserUA);
        return c;
    }
    public static async Task<string> GetStringAsync(string url, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (url.Contains("api.github.com")) req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var res = await Http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadAsStringAsync(ct);
    }
    public static async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct = default)
        => JsonDocument.Parse(await GetStringAsync(url, ct));

    /// <summary>True when the URL answers with a success status (only headers are read).</summary>
    public static async Task<bool> ReachableAsync(string url, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            using var res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            return res.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Returns the size in bytes of a remote file, or null when the server doesn't say.</summary>
    public static async Task<long?> HeadSizeAsync(string url, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Head, url);
            using var res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!res.IsSuccessStatusCode)
            {
                using var g = new HttpRequestMessage(HttpMethod.Get, url);
                using var r2 = await Http.SendAsync(g, HttpCompletionOption.ResponseHeadersRead, ct);
                return r2.IsSuccessStatusCode ? r2.Content.Headers.ContentLength : null;
            }
            return res.Content.Headers.ContentLength;
        }
        catch { return null; }
    }
}

public static class UiResources
{
    private static readonly Assembly Asm = typeof(UiResources).Assembly;
    private static readonly Dictionary<string, string> Map = BuildMap();

    private static Dictionary<string, string> BuildMap()
    {
        // Resources are embedded with LogicalName "ui/<relative path>" (folder separators may be '\').
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in Asm.GetManifestResourceNames())
            if (n.StartsWith("ui/", StringComparison.Ordinal)) d[n[3..].Replace('\\', '/')] = n;
        return d;
    }

    public static CoreWebView2WebResourceResponse Serve(CoreWebView2Environment env, string uri)
    {
        var path = Uri.UnescapeDataString(new Uri(uri).AbsolutePath.TrimStart('/'));
        if (path.Length == 0) path = "index.html";
        if (!Map.TryGetValue(path, out var res)) return env.CreateWebResourceResponse(null, 404, "Not found", "");
        var stream = Asm.GetManifestResourceStream(res)!;
        var mime = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".html" => "text/html; charset=utf-8", ".css" => "text/css; charset=utf-8", ".js" => "text/javascript; charset=utf-8",
            ".svg" => "image/svg+xml", ".woff2" => "font/woff2", ".png" => "image/png", ".ico" => "image/x-icon", ".json" => "application/json",
            _ => "application/octet-stream"
        };
        return env.CreateWebResourceResponse(stream, 200, "OK", $"Content-Type: {mime}\r\nCache-Control: no-cache");
    }
}

public static class WebViewRuntime
{
    public static bool IsInstalled()
    {
        try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
        catch { return false; }
    }
    public static async Task InstallAsync(Action<double> progress)
    {
        var file = Path.Combine(Paths.Downloads, "MicrosoftEdgeWebview2Setup.exe");
        await Downloader.DownloadAsync("https://go.microsoft.com/fwlink/p/?LinkId=2124703", file,
            (got, total, _) => progress(total > 0 ? got * 100.0 / total : -1), CancellationToken.None);
        progress(-1);
        var (code, _) = await Shell.RunAsync(file, "/silent /install");
        if (code != 0 && !IsInstalled()) throw new Exception($"WebView2 setup exited with code {code}");
    }
}

/// <summary>Small helper that keeps "fire and forget" tasks from crashing silently.</summary>
public static class Bg
{
    public static void Run(Func<Task> f, string what) => _ = Task.Run(async () =>
    {
        try { await f(); } catch (Exception ex) { Log.Error(what, ex); }
    });
}

public static class Cache<T>
{
    private static readonly ConcurrentDictionary<string, (DateTime at, T val)> Store = new();
    public static async Task<T> GetAsync(string key, TimeSpan ttl, Func<Task<T>> make)
    {
        if (Store.TryGetValue(key, out var e) && DateTime.UtcNow - e.at < ttl) return e.val;
        var v = await make();
        Store[key] = (DateTime.UtcNow, v);
        return v;
    }
}
