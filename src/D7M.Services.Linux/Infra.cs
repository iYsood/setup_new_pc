using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace D7M.Linux;

public static class Paths
{
    public static string Data { get; } = Ensure(Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x : Path.Combine(Home, ".config"), "d7m-services"));
    public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string Logs => Ensure(Path.Combine(Data, "logs"));
    public static string SettingsFile => Path.Combine(Data, "settings.json");
    public static string Ensure(string p) { Directory.CreateDirectory(p); return p; }
}

public static class Json
{
    public static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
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
            catch { }
        }
        try { Added?.Invoke(e); } catch { }
    }
}

public record CustomApp(string Id, string Name, string? Icon = null);

public class SettingsData
{
    public string Lang { get; set; } = "en";
    public string Theme { get; set; } = "light";
    public bool ShowSplash { get; set; } = true;
    /// <summary>Light mode: "auto" (on for weak PCs), "on" or "off". The UI applies it.</summary>
    public string Lite { get; set; } = "auto";
    public List<CustomApp> CustomApps { get; set; } = new();
    public string UpdateRepo { get; set; } = "iYsood/setup_new_pc";
    /// <summary>D7M's own updates: "auto", "notify" or "off".</summary>
    public string AutoUpdate { get; set; } = "auto";
    public DateTime? LastUpdateCheck { get; set; }
}

public static class Settings
{
    public static SettingsData Current { get; private set; } = new();
    public static void Load()
    {
        try { if (File.Exists(Paths.SettingsFile)) Current = JsonSerializer.Deserialize<SettingsData>(File.ReadAllText(Paths.SettingsFile), Json.Opts) ?? new(); }
        catch (Exception ex) { Log.Warn("Settings file was unreadable, using defaults: " + ex.Message); Current = new(); }
    }
    public static void Save()
    {
        try { File.WriteAllText(Paths.SettingsFile, JsonSerializer.Serialize(Current, Json.Opts)); }
        catch (Exception ex) { Log.Warn("Couldn't save settings: " + ex.Message); }
    }
}

/// <summary>Runs processes. Arguments are passed as a list (no shell), except where a root shell script is built from constants.</summary>
public static class Sh
{
    public static bool IsRoot => Environment.UserName == "root" || Environment.GetEnvironmentVariable("EUID") == "0" || Geteuid() == 0;
    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "geteuid")] private static extern uint geteuid();
    private static uint Geteuid() { try { return geteuid(); } catch { return 1; } }

    public static string? Which(string exe)
    {
        foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin").Split(':').Concat(new[] { "/usr/sbin", "/sbin", "/usr/local/bin" }))
        {
            var p = Path.Combine(d, exe);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    public static async Task<(int code, string output)> RunAsync(string exe, IEnumerable<string> args, Action<string>? line = null,
        CancellationToken ct = default, int timeoutMs = 120_000, Dictionary<string, string>? env = null)
    {
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["LC_ALL"] = "C";
        if (env != null) foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;
        var sb = new StringBuilder();
        using var p = new Process { StartInfo = psi };
        void On(string? s) { if (s == null) return; lock (sb) sb.AppendLine(s); try { line?.Invoke(s); } catch { } }
        p.OutputDataReceived += (_, e) => On(e.Data);
        p.ErrorDataReceived += (_, e) => On(e.Data);
        try { p.Start(); }
        catch (Exception ex) { return (-1, ex.Message); }
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch { }
            if (ct.IsCancellationRequested) throw;
            return (-1, sb + "\nTimed out");
        }
        return (p.ExitCode, sb.ToString());
    }

    public static Task<(int code, string output)> RunAsync(string exe, params string[] args) => RunAsync(exe, (IEnumerable<string>)args);

    public static async Task<string> Out(string exe, params string[] args)
    {
        if (!exe.StartsWith('/') && Which(exe) == null) return "";
        try { var (c, o) = await RunAsync(exe, args, timeoutMs: 15_000); return c == 0 ? o.Trim() : ""; } catch { return ""; }
    }

    /// <summary>Runs a command as root: directly when D7M already is root, otherwise through pkexec (graphical password prompt).</summary>
    public static Task<(int code, string output)> RootAsync(IEnumerable<string> cmd, Action<string>? line = null, CancellationToken ct = default, int timeoutMs = 1_800_000)
    {
        var list = cmd.ToList();
        if (IsRoot) return RunAsync(list[0], list.Skip(1), line, ct, timeoutMs);
        if (Which("pkexec") == null) throw new Exception("pkexec was not found. Install polkit, or start D7M with sudo.");
        return RunAsync("pkexec", list, line, ct, timeoutMs);
    }

    /// <summary>Runs a root shell script in one password prompt. Only ever built from constants and validated names.</summary>
    public static Task<(int code, string output)> RootShAsync(string script, Action<string>? line = null, CancellationToken ct = default)
        => RootAsync(new[] { "/bin/sh", "-c", script }, line, ct);

    public static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { target }, UseShellExecute = false }); }
        catch (Exception ex) { Log.Warn($"Couldn't open {target}: {ex.Message}"); }
    }

    public static string Tail(string output) => output.Trim().Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "failed";

    public static readonly Regex SafeName = new(@"^[A-Za-z0-9][A-Za-z0-9._+\-]*$");
}

/// <summary>Which Linux this is and which package manager it uses.</summary>
public static class Distro
{
    public static readonly Dictionary<string, string> OsRelease = Read();
    public static string Id => OsRelease.GetValueOrDefault("ID", "linux");
    public static string Like => OsRelease.GetValueOrDefault("ID_LIKE", "");
    public static string Pretty => OsRelease.GetValueOrDefault("PRETTY_NAME", "Linux");
    public static bool Is(string family) => Id == family || Like.Split(' ').Contains(family);

    /// <summary>apt | dnf | pacman | zypper | null</summary>
    public static string? Pm { get; } =
        Sh.Which("apt-get") != null ? "apt" : Sh.Which("dnf") != null ? "dnf" : Sh.Which("pacman") != null ? "pacman" : Sh.Which("zypper") != null ? "zypper" : null;

    private static Dictionary<string, string> Read()
    {
        var d = new Dictionary<string, string>();
        foreach (var f in new[] { "/etc/os-release", "/usr/lib/os-release" })
        {
            if (!File.Exists(f)) continue;
            foreach (var l in File.ReadAllLines(f))
            {
                var i = l.IndexOf('=');
                if (i > 0) d[l[..i]] = l[(i + 1)..].Trim('"');
            }
            break;
        }
        return d;
    }

    /// <summary>Root shell script that installs packages non-interactively with this distro's package manager.</summary>
    public static string InstallScript(IEnumerable<string> pkgs)
    {
        var list = pkgs.ToList();
        if (list.Any(p => !Sh.SafeName.IsMatch(p))) throw new Exception("Invalid package name");
        var names = string.Join(' ', list);
        return Pm switch
        {
            "apt" => $"export DEBIAN_FRONTEND=noninteractive; apt-get update -q && apt-get install -y -q -o APT::Status-Fd=1 {names}",
            "dnf" => $"dnf install -y {names}",
            "pacman" => $"pacman -Sy --noconfirm --needed {names}",
            "zypper" => $"zypper --non-interactive install --no-recommends {names}",
            _ => throw new Exception("No supported package manager (apt, dnf, pacman or zypper) was found."),
        };
    }
}
