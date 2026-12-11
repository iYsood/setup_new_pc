using System.Diagnostics;
using System.Management;
using System.Net.NetworkInformation;
using System.ServiceProcess;
using System.Text.RegularExpressions;

namespace D7M.Core;

public record CfgFile(string Name, string Path, bool ReadOnly);

public record SvcStatus(
    string Key, bool Installed, string? ServiceName, bool Running, bool AutoStart, int? Pid, long? UptimeSec,
    string? Dir, string? Version, int[] Ports, bool Pending, string? PortConflict, List<CfgFile> Files, string[]? PendingWhy = null);

public static class ServiceManager
{
    // Why each service needs a restart: "ext|mysqli|on", "file|httpd.conf", "extfile|php.ini", "sec|ap.local" (the UI words them).
    private static readonly Dictionary<string, List<string>> PendingRestart = new();
    public static event Action<string, string>? ConfigChanged; // key, file
    private static readonly List<FileSystemWatcher> Watchers = new();
    private static readonly Dictionary<string, DateTime> OwnWrites = new(StringComparer.OrdinalIgnoreCase);

    private record WmiSvc(string Name, string PathName, string StartMode, int Pid, string State);

    private static List<WmiSvc> QueryServices(string where)
    {
        var list = new List<WmiSvc>();
        try
        {
            using var s = new ManagementObjectSearcher($"SELECT Name, PathName, StartMode, ProcessId, State FROM Win32_Service WHERE {where}");
            foreach (ManagementObject o in s.Get())
                list.Add(new WmiSvc((string)o["Name"], (string?)o["PathName"] ?? "", (string?)o["StartMode"] ?? "", Convert.ToInt32(o["ProcessId"] ?? 0), (string?)o["State"] ?? ""));
        }
        catch (Exception ex) { Log.Warn("Service query failed: " + ex.Message); }
        return list;
    }

    private static WmiSvc? Find(string key) => key switch
    {
        "apache" => QueryServices("PathName LIKE '%httpd.exe%'").OrderBy(s => s.Name == "Apache2.4" ? 0 : 1).FirstOrDefault(),
        "maria" => QueryServices("PathName LIKE '%mysqld.exe%' OR PathName LIKE '%mariadbd.exe%'").OrderBy(s => s.Name.StartsWith("MariaDB", StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault(),
        _ => null
    };

    /// <summary>The service's own exe (httpd.exe, mariadbd.exe), or null when it isn't installed as a service.</summary>
    public static string? ServiceExe(string key) => Find(key) is { } s ? ExeFromPathName(s.PathName) : null;

    public static string? ExeFromPathName(string pathName)
    {
        var m = Regex.Match(pathName, "^\"([^\"]+)\"|^(\\S+)");
        return m.Success ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) : null;
    }

    public static string? ApacheDir()
    {
        var s = Find("apache");
        var exe = s != null ? ExeFromPathName(s.PathName) : null;
        if (exe != null) return Path.GetDirectoryName(Path.GetDirectoryName(exe));
        return File.Exists(Path.Combine(Paths.ApacheRoot, "bin", "httpd.exe")) ? Paths.ApacheRoot : null;
    }

    public static (string? baseDir, string? myIni, string? errLog) MariaPaths()
    {
        var s = Find("maria");
        if (s == null) return (null, null, null);
        var exe = ExeFromPathName(s.PathName);
        var baseDir = exe != null ? Path.GetDirectoryName(Path.GetDirectoryName(exe)) : null;
        var m = Regex.Match(s.PathName, "--defaults-file=([^\"]+?)(?:\"|\\s+--|\\s*$)");
        var ini = m.Success ? m.Groups[1].Value : (baseDir != null ? Path.Combine(baseDir, "data", "my.ini") : null);
        string? err = null;
        var dataDir = ini != null ? Path.GetDirectoryName(ini) : null;
        if (dataDir != null && Directory.Exists(dataDir))
            err = Directory.GetFiles(dataDir, "*.err").OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
        return (baseDir, ini, err);
    }

    public static List<CfgFile> Files(string key)
    {
        var list = new List<CfgFile>();
        void Add(string name, string? path, bool ro = false) { if (path != null && File.Exists(path)) list.Add(new CfgFile(name, path, ro)); }
        if (key == "apache")
        {
            var d = ApacheDir();
            if (d != null)
            {
                Add("httpd.conf", Path.Combine(d, "conf", "httpd.conf"));
                Add("httpd-vhosts.conf", Path.Combine(d, "conf", "extra", "httpd-vhosts.conf"));
                Add("php.ini", Path.Combine(Paths.PhpCurrent, "php.ini"));
                Add("error.log", Path.Combine(d, "logs", "error.log"), true);
                Add("access.log", Path.Combine(d, "logs", "access.log"), true);
            }
        }
        else if (key == "maria")
        {
            var (_, ini, err) = MariaPaths();
            Add("my.ini", ini);
            if (err != null) Add(Path.GetFileName(err), err, true);
        }
        else if (key == "pma")
        {
            Add("config.inc.php", Path.Combine(DevTools.PmaDir, "config.inc.php"));
            if (ApacheDir() is { } d) Add("d7m-phpmyadmin.conf", Path.Combine(d, "conf", "extra", "d7m-phpmyadmin.conf"));
        }
        return list;
    }

    // ---------- phpMyAdmin (served by Apache at /phpmyadmin) ----------
    public const string PmaInclude = "conf/extra/d7m-phpmyadmin.conf";
    public static bool PmaEnabled()
    {
        var d = ApacheDir();
        if (d == null || !File.Exists(Path.Combine(d, "conf", "extra", "d7m-phpmyadmin.conf"))) return false;
        try { return Regex.IsMatch(File.ReadAllText(Path.Combine(d, "conf", "httpd.conf")), $@"(?m)^\s*Include(Optional)?\s+""?{Regex.Escape(PmaInclude)}""?\s*$"); }
        catch { return false; }
    }

    /// <summary>phpMyAdmin as a service row: "running" means its alias is on and Apache is serving it.</summary>
    public static SvcStatus PmaStatus()
    {
        var det = DevTools.DetectPma();
        var files = det.Installed ? Files("pma") : new List<CfgFile>();
        if (!det.Installed) return new SvcStatus("pma", false, null, false, false, null, null, null, null, Array.Empty<int>(), false, null, files);
        var enabled = PmaEnabled();
        var apache = Status("apache");
        return new SvcStatus("pma", true, "Alias /phpmyadmin", enabled && apache.Running, enabled, null, null, DevTools.PmaDir, det.Version,
            apache.Ports, false, enabled ? null : "off", files);
    }

    /// <summary>Turns the /phpmyadmin alias on or off in httpd.conf, then tests and reloads Apache (rolled back if Apache rejects it).</summary>
    public static async Task SetPmaEnabledAsync(bool on)
    {
        var d = ApacheDir() ?? throw new Exception("Apache isn't installed");
        if (!File.Exists(Path.Combine(DevTools.PmaDir, "index.php"))) throw new Exception("phpMyAdmin isn't installed");
        var conf = Path.Combine(d, "conf", "httpd.conf");
        var before = File.ReadAllText(conf);
        lock (OwnWrites) OwnWrites[conf] = DateTime.UtcNow;
        if (on) DevTools.EnsureInclude(d, PmaInclude);
        else File.WriteAllText(conf, Regex.Replace(before, $@"(?m)^[ \t]*Include(Optional)?[ \t]+""?{Regex.Escape(PmaInclude)}""?[ \t]*(\r?\n|$)", ""));
        try { await DevTools.ReloadApacheAsync(); }
        catch { lock (OwnWrites) OwnWrites[conf] = DateTime.UtcNow; File.WriteAllText(conf, before); throw; }
        Log.Ok(on ? "phpMyAdmin turned on at /phpmyadmin" : "phpMyAdmin turned off");
    }

    public static SvcStatus[] AllStatus() => new[] { Status("apache"), Status("maria"), PmaStatus() };

    public static SvcStatus Status(string key)
    {
        var s = Find(key);
        var files = Files(key);
        if (s == null)
            return new SvcStatus(key, false, null, false, false, null, null, key == "apache" ? ApacheDir() : null, null, Array.Empty<int>(), false, null, files);
        var running = s.State.Equals("Running", StringComparison.OrdinalIgnoreCase);
        long? uptime = null;
        if (running && s.Pid > 0)
            try { uptime = (long)(DateTime.Now - Process.GetProcessById(s.Pid).StartTime).TotalSeconds; } catch { }
        var exe = ExeFromPathName(s.PathName);
        var dir = key == "apache" ? ApacheDir() : MariaPaths().baseDir;
        var ports = key == "apache" ? ApachePorts(dir) : new[] { MariaPort() };
        string? conflict = null;
        if (!running)
            foreach (var p in ports)
            {
                var owner = PortOwner(p);
                if (owner != null) { conflict = $"{p}|{owner}"; break; }
            }
        string[] why;
        lock (PendingRestart) why = PendingRestart.TryGetValue(key, out var w) ? w.ToArray() : Array.Empty<string>();
        return new SvcStatus(key, true, s.Name, running, s.StartMode.Equals("Auto", StringComparison.OrdinalIgnoreCase),
            running ? s.Pid : null, uptime, dir, Reg.FileVersion(exe), ports, why.Length > 0, conflict, files, why);
    }

    public static int[] ApachePorts(string? dir, bool includeSites = true)
    {
        try
        {
            var conf = dir != null ? Path.Combine(dir, "conf", "httpd.conf") : null;
            if (conf == null || !File.Exists(conf)) return new[] { 80 };
            var ports = new List<int>();
            foreach (var line in File.ReadLines(conf))
            {
                var m = Regex.Match(line, @"^\s*Listen\s+(?:[\d.:\[\]]*:)?(\d+)", RegexOptions.IgnoreCase);
                if (m.Success) ports.Add(int.Parse(m.Groups[1].Value));
            }
            var ssl = Path.Combine(dir!, "conf", "extra", "httpd-ssl.conf");
            if (Regex.IsMatch(File.ReadAllText(conf), @"(?m)^[ \t]*Include[ \t]+conf/extra/httpd-ssl\.conf") && File.Exists(ssl))
                foreach (var line in File.ReadLines(ssl))
                {
                    var m = Regex.Match(line, @"^\s*Listen\s+(?:[\d.:\[\]]*:)?(\d+)", RegexOptions.IgnoreCase);
                    if (m.Success) ports.Add(int.Parse(m.Groups[1].Value));
                }
            var sites = Path.Combine(dir!, "conf", "extra", "d7m-sites.conf");
            if (includeSites && File.Exists(sites))
                foreach (var line in File.ReadLines(sites))
                {
                    // "Listen 127.0.0.1:443" when Apache is set to local only.
                    var m = Regex.Match(line, @"^\s*Listen\s+(?:[\d.:\[\]]*:)?(\d+)", RegexOptions.IgnoreCase);
                    if (m.Success) ports.Add(int.Parse(m.Groups[1].Value));
                }
            return ports.Count > 0 ? ports.Distinct().ToArray() : new[] { 80 };
        }
        catch { return new[] { 80 }; }
    }

    public static int MariaPort()
    {
        try
        {
            var ini = MariaPaths().myIni;
            if (ini != null && File.Exists(ini))
                foreach (var line in File.ReadLines(ini))
                {
                    var m = Regex.Match(line, @"^\s*port\s*=\s*(\d+)", RegexOptions.IgnoreCase);
                    if (m.Success) return int.Parse(m.Groups[1].Value);
                }
        }
        catch { }
        return 3306;
    }

    public static bool PortBusy(int port) =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port);

    /// <summary>Name of the process listening on a TCP port, or null when the port is free.</summary>
    public static string? PortOwner(int port)
    {
        if (!PortBusy(port)) return null;
        try
        {
            var psi = new ProcessStartInfo("netstat.exe", "-ano -p TCP") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var p = Process.Start(psi)!;
            var text = p.StandardOutput.ReadToEnd();
            p.WaitForExit(4000);
            foreach (var line in text.Split('\n'))
            {
                var m = Regex.Match(line, $@"TCP\s+\S+:{port}\s+\S+\s+LISTENING\s+(\d+)");
                if (!m.Success) continue;
                var pid = int.Parse(m.Groups[1].Value);
                if (pid == 4) return "System (IIS / http.sys)";
                try { return Process.GetProcessById(pid).ProcessName + ".exe"; } catch { return $"PID {pid}"; }
            }
        }
        catch { }
        return "another program";
    }

    public static async Task StartAsync(string key)
    {
        var s = Find(key) ?? throw new InvalidOperationException("Service isn't installed");
        if (key == "apache") await TestApacheConfigOrThrow();
        using var sc = new ServiceController(s.Name);
        if (sc.Status != ServiceControllerStatus.Running)
        {
            sc.Start();
            await Task.Run(() => sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(40)));
        }
        lock (PendingRestart) PendingRestart.Remove(key);
        Log.Ok($"{s.Name} service started");
    }

    public static async Task StopAsync(string key)
    {
        var s = Find(key) ?? throw new InvalidOperationException("Service isn't installed");
        using var sc = new ServiceController(s.Name);
        if (sc.Status != ServiceControllerStatus.Stopped)
        {
            sc.Stop();
            await Task.Run(() => sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(40)));
        }
        Log.Warn($"{s.Name} service stopped");
    }

    public static async Task RestartAsync(string key)
    {
        if (key == "apache") await TestApacheConfigOrThrow();
        await StopAsync(key);
        await StartAsync(key);
        Log.Ok($"{(key == "apache" ? "Apache" : "MariaDB")} restarted");
    }

    public static async Task SetAutoStartAsync(string key, bool on)
    {
        var s = Find(key) ?? throw new InvalidOperationException("Service isn't installed");
        var (code, output) = await Shell.RunAsync("sc.exe", $"config \"{s.Name}\" start= {(on ? "auto" : "demand")}");
        if (code != 0) throw new Exception(output.Trim());
        Log.Info($"{s.Name} start type set to {(on ? "automatic" : "manual")}");
    }

    public static async Task<(bool ok, string output)> TestApacheConfig()
    {
        var d = ApacheDir();
        if (d == null) return (false, "Apache isn't installed");
        var (code, output) = await Shell.RunAsync(Path.Combine(d, "bin", "httpd.exe"), "-t", Path.Combine(d, "bin"), timeoutMs: 20000);
        return (code == 0, output.Trim());
    }

    private static async Task TestApacheConfigOrThrow()
    {
        var (ok, output) = await TestApacheConfig();
        if (!ok) throw new Exception("Apache config test failed: " + output);
        Log.Ok("httpd -t: Syntax OK");
    }

    public static void MarkPending(string key, string why)
    {
        lock (PendingRestart)
        {
            if (!PendingRestart.TryGetValue(key, out var list)) PendingRestart[key] = list = new();
            list.Remove(why);
            list.Add(why);
        }
    }

    public static bool IsRunning(string key)
    {
        var s = Find(key);
        return s != null && s.State.Equals("Running", StringComparison.OrdinalIgnoreCase);
    }

    // ---------- config files ----------
    public static string ReadFile(string path)
    {
        if (!IsKnownFile(path)) throw new UnauthorizedAccessException("D7M only opens the service config and log files.");
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        var text = sr.ReadToEnd();
        const int max = 400_000;
        return text.Length > max ? "… (showing the last 400 KB)\n" + text[^max..] : text;
    }

    public static string WriteFile(string path, string text)
    {
        var known = AllFiles().FirstOrDefault(f => f.file.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (known.file == null || known.file.ReadOnly) throw new UnauthorizedAccessException("This file can't be edited here.");
        var backup = path + ".d7m.bak";
        if (!File.Exists(backup)) File.Copy(path, backup);
        lock (OwnWrites) OwnWrites[path] = DateTime.UtcNow;
        File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        Log.Info($"{Path.GetFileName(path)} saved ({Path.GetDirectoryName(path)})");
        if (known.key == "pma")
        {
            if (!path.EndsWith(".conf", StringComparison.OrdinalIgnoreCase)) return "pma";
            MarkPending("apache", "file|" + Path.GetFileName(path));
            return "apache";
        }
        MarkPending(known.key, "file|" + Path.GetFileName(path));
        return known.key;
    }

    // Marks a file D7M is about to write so the watcher doesn't report it as changed by another program.
    // php.ini is watched through the "current" link, so mark that path too.
    public static void NoteOwnWrite(string path)
    {
        lock (OwnWrites)
        {
            OwnWrites[Path.GetFullPath(path)] = DateTime.UtcNow;
            if (Path.GetFileName(path).Equals("php.ini", StringComparison.OrdinalIgnoreCase))
                OwnWrites[Path.Combine(Paths.PhpCurrent, "php.ini")] = DateTime.UtcNow;
        }
    }

    private static IEnumerable<(string key, CfgFile file)> AllFiles() =>
        Files("apache").Select(f => ("apache", f)).Concat(Files("maria").Select(f => ("maria", f))).Concat(Files("pma").Select(f => ("pma", f)));

    private static bool IsKnownFile(string path) => AllFiles().Any(f => f.file.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    public static void Watch()
    {
        foreach (var w in Watchers) w.Dispose();
        Watchers.Clear();
        foreach (var (key, f) in AllFiles().Where(x => !x.file.ReadOnly))
        {
            try
            {
                var w = new FileSystemWatcher(Path.GetDirectoryName(f.Path)!, Path.GetFileName(f.Path))
                { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size, EnableRaisingEvents = true };
                w.Changed += (_, e) =>
                {
                    lock (OwnWrites)
                        if (OwnWrites.TryGetValue(e.FullPath, out var at) && DateTime.UtcNow - at < TimeSpan.FromSeconds(3)) return;
                    MarkPending(key, "extfile|" + f.Name);
                    Log.Warn($"{f.Name} was changed outside D7M");
                    ConfigChanged?.Invoke(key, f.Name);
                };
                Watchers.Add(w);
            }
            catch { }
        }
    }
}
