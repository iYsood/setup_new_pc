using System.Text.RegularExpressions;

namespace D7M.Linux;

/// <summary>Apache and MariaDB through systemd, with the same status shape the Windows app reports.</summary>
public static class LxServices
{
    private static readonly HashSet<string> Pending = new();

    public static string Unit(string key) => key == "maria" ? "mariadb"
        : Distro.Pm is "dnf" or "pacman" ? "httpd" : "apache2";

    private static async Task<Dictionary<string, string>> Show(string unit)
    {
        var o = await Sh.Out("systemctl", "show", unit, "--no-pager", "-p", "LoadState,ActiveState,UnitFileState,MainPID,ActiveEnterTimestampMonotonic");
        return o.Split('\n').Select(l => l.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1].Trim());
    }

    public static bool Installed(string key) => key == "maria"
        ? File.Exists("/usr/sbin/mariadbd") || File.Exists("/usr/bin/mariadbd") || File.Exists("/usr/sbin/mysqld")
        : File.Exists("/usr/sbin/apache2") || File.Exists("/usr/sbin/httpd") || File.Exists("/usr/bin/httpd");

    public static string ConfDir(string key) => key == "maria"
        ? (Directory.Exists("/etc/mysql") ? "/etc/mysql" : Directory.Exists("/etc/my.cnf.d") ? "/etc/my.cnf.d" : "/etc")
        : (Directory.Exists("/etc/apache2") ? "/etc/apache2" : "/etc/httpd");

    public static string DocRoot() => new[] { "/var/www/html", "/srv/http", "/srv/www/htdocs" }.FirstOrDefault(Directory.Exists) ?? "/var/www/html";

    public static List<(string name, string path, bool ro)> Files(string key)
    {
        var c = key == "apache"
            ? new (string, string, bool)[]
            {
                ("apache2.conf", "/etc/apache2/apache2.conf", false), ("httpd.conf", "/etc/apache2/httpd.conf", false), ("httpd.conf", "/etc/httpd/conf/httpd.conf", false),
                ("ports.conf", "/etc/apache2/ports.conf", false), ("listen.conf", "/etc/apache2/listen.conf", false),
                ("000-default.conf", "/etc/apache2/sites-available/000-default.conf", false),
                ("error.log", "/var/log/apache2/error.log", true), ("error_log", "/var/log/apache2/error_log", true), ("error_log", "/var/log/httpd/error_log", true),
            }
            : new (string, string, bool)[]
            {
                ("50-server.cnf", "/etc/mysql/mariadb.conf.d/50-server.cnf", false), ("mariadb-server.cnf", "/etc/my.cnf.d/mariadb-server.cnf", false),
                ("server.cnf", "/etc/my.cnf.d/server.cnf", false), ("my.cnf", "/etc/my.cnf", false),
            };
        var list = c.Where(f => File.Exists(f.Item2)).ToList();
        if (key == "apache")
        {
            var ini = new[] { "/etc/php.ini", "/etc/php/php.ini", "/etc/php8/apache2/php.ini" }.Concat(
                Directory.Exists("/etc/php") ? Directory.GetDirectories("/etc/php").OrderByDescending(d => d).Select(d => Path.Combine(d, "apache2", "php.ini")) : Array.Empty<string>())
                .FirstOrDefault(File.Exists);
            if (ini != null) list.Insert(Math.Min(2, list.Count), ("php.ini", ini, false));
        }
        return list;
    }

    private static List<int> Ports(string key)
    {
        var ports = new List<int>();
        if (key == "maria")
        {
            foreach (var f in Files("maria"))
                try { var m = Regex.Match(File.ReadAllText(f.path), @"^\s*port\s*=\s*(\d+)", RegexOptions.Multiline); if (m.Success) ports.Add(int.Parse(m.Groups[1].Value)); } catch { }
            return ports.Count > 0 ? ports.Distinct().ToList() : new() { 3306 };
        }
        foreach (var f in Files("apache").Where(f => !f.ro && f.name != "php.ini"))
            try { foreach (Match m in Regex.Matches(File.ReadAllText(f.path), @"^\s*Listen\s+(?:[\d.\[\]:]*:)?(\d+)", RegexOptions.Multiline)) ports.Add(int.Parse(m.Groups[1].Value)); } catch { }
        return ports.Count > 0 ? ports.Distinct().ToList() : new() { 80 };
    }

    public static async Task<object> StatusAsync(string key)
    {
        var unit = Unit(key);
        if (!Installed(key)) return new { key, installed = false, running = false, autoStart = false, ports = Array.Empty<int>(), pending = false, files = Array.Empty<object>() };
        var s = await Show(unit);
        var running = s.GetValueOrDefault("ActiveState") == "active";
        long? uptime = null;
        if (running && long.TryParse(s.GetValueOrDefault("ActiveEnterTimestampMonotonic"), out var us) && us > 0)
            uptime = (long)(Environment.TickCount64 / 1000.0 - us / 1e6);
        var ver = key == "apache"
            ? Regex.Match(await Sh.Out(File.Exists("/usr/sbin/apache2") ? "/usr/sbin/apache2" : Sh.Which("httpd") ?? "/usr/sbin/httpd", "-v"), @"Apache/([\d.]+)").Groups[1].Value
            : Regex.Match(await Sh.Out(Sh.Which("mariadb") ?? Sh.Which("mysql") ?? "mariadb", "--version"), @"(\d+\.\d+\.\d+)-MariaDB|Distrib (\d+\.\d+\.\d+)").Groups.Values.Skip(1).FirstOrDefault(g => g.Success)?.Value ?? "";
        int.TryParse(s.GetValueOrDefault("MainPID"), out var pid);
        lock (Pending)
            return new
            {
                key, installed = true, serviceName = unit, running, autoStart = s.GetValueOrDefault("UnitFileState") == "enabled",
                pid = pid > 0 ? pid : (int?)null, uptimeSec = uptime, dir = ConfDir(key), docRoot = key == "apache" ? DocRoot() : null,
                version = ver, ports = Ports(key), pending = Pending.Contains(key),
                files = Files(key).Select(f => new { name = f.name, path = f.path, readOnly = f.ro }),
            };
    }

    private static async Task Ctl(params string[] args)
    {
        var (code, o) = await Sh.RootAsync(new[] { "systemctl" }.Concat(args));
        if (code != 0) throw new Exception(Sh.Tail(o));
    }

    public static async Task StartAsync(string key) { await Ctl("start", Unit(key)); lock (Pending) Pending.Remove(key); Log.Ok($"{Unit(key)} started"); }
    public static async Task StopAsync(string key) { await Ctl("stop", Unit(key)); Log.Info($"{Unit(key)} stopped"); }
    public static async Task RestartAsync(string key)
    {
        if (key == "apache") { var (ok, output) = await TestApacheAsync(); if (!ok) throw new Exception("Apache config test failed: " + Sh.Tail(output)); }
        await Ctl("restart", Unit(key)); lock (Pending) Pending.Remove(key); Log.Ok($"{Unit(key)} restarted");
    }
    public static Task AutoAsync(string key, bool on) => Ctl(on ? "enable" : "disable", Unit(key));

    public static async Task<(bool ok, string output)> TestApacheAsync()
    {
        var ctl = Sh.Which("apachectl") ?? Sh.Which("apache2ctl") ?? "apachectl";
        var (code, o) = await Sh.RootAsync(new[] { ctl, "-t" });
        return (code == 0, o.Trim());
    }

    private static (string key, string name, string path, bool ro) Allowed(string path)
    {
        foreach (var k in new[] { "apache", "maria" })
            foreach (var f in Files(k))
                if (f.path == path) return (k, f.name, f.path, f.ro);
        throw new Exception("Not a D7M-managed file");
    }

    public static async Task<string> ReadAsync(string path)
    {
        var f = Allowed(path);
        try { return await File.ReadAllTextAsync(f.path); }
        catch (UnauthorizedAccessException)
        {
            var (code, o) = await Sh.RootAsync(new[] { "tail", "-n", "2000", f.path });
            if (code != 0) throw new Exception(Sh.Tail(o));
            return o;
        }
    }

    public static async Task<string> WriteAsync(string path, string text)
    {
        var f = Allowed(path);
        if (f.ro) throw new Exception("This file is read-only");
        var tmp = Path.Combine(Path.GetTempPath(), $"d7m-{Guid.NewGuid():N}.tmp");
        await File.WriteAllTextAsync(tmp, text);
        try
        {
            // cp keeps the destination's owner and mode.
            var (code, o) = await Sh.RootAsync(new[] { "cp", "--no-preserve=mode,ownership", tmp, f.path });
            if (code != 0) throw new Exception(Sh.Tail(o));
        }
        finally { try { File.Delete(tmp); } catch { } }
        lock (Pending) Pending.Add(f.key);
        Log.Info($"Saved {f.path}");
        return f.key;
    }

    public static async Task<bool> IsRunningAsync(string key) => (await Show(Unit(key))).GetValueOrDefault("ActiveState") == "active";
}
