using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace D7M.Core;

/// <summary>One security option for the Services page. Restart: the service has to restart before it takes effect.</summary>
public record SecOpt(string Id, string Key, bool On, bool Restart);

/// <summary>
/// Security options for Apache and MariaDB (Windows Firewall rules, local-only binding, hardened headers)
/// and the MariaDB root password. Every config change is tested and rolled back when the service would reject it.
/// </summary>
public static class Security
{
    // ---------- status ----------
    public static object Status()
    {
        var opts = new List<SecOpt>();
        var a = ServiceManager.ApacheDir();
        if (a != null && File.Exists(HttpdConf(a)))
        {
            var sec = File.Exists(SecConf(a)) ? File.ReadAllText(SecConf(a)) : "";
            var included = Included(a);
            opts.Add(new("ap.fw", "apache", FirewallOn("apache"), false));
            opts.Add(new("ap.local", "apache", ApacheLocalOnly(a), true));
            opts.Add(new("ap.hide", "apache", included && sec.Contains("# d7m:hide"), true));
            opts.Add(new("ap.headers", "apache", included && sec.Contains("# d7m:headers"), true));
            opts.Add(new("ap.index", "apache", included && sec.Contains("# d7m:index"), true));
        }
        var ini = ServiceManager.MariaPaths().myIni;
        if (ini != null && File.Exists(ini))
        {
            opts.Add(new("ma.fw", "maria", FirewallOn("maria"), false));
            opts.Add(new("ma.local", "maria", IniValue(ini, "mysqld", "bind-address") is "127.0.0.1" or "localhost", true));
            opts.Add(new("ma.infile", "maria", IniValue(ini, "mysqld", "local[-_]infile") is "0" or "OFF" or "off", true));
        }
        return opts;
    }

    public static async Task SetAsync(string id, bool on)
    {
        switch (id)
        {
            case "ap.fw": await SetFirewallAsync("apache", on); break;
            case "ma.fw": await SetFirewallAsync("maria", on); break;
            case "ap.local": await SetApacheLocalAsync(on); break;
            case "ap.hide": case "ap.headers": case "ap.index": await SetApacheHardeningAsync(id, on); break;
            case "ma.local": SetMaria("bind-address", "bind-address", on ? "127.0.0.1" : null, id); break;
            case "ma.infile": SetMaria("local[-_]infile", "local_infile", on ? "0" : null, id); break;
            default: throw new ArgumentException("Unknown option " + id);
        }
    }

    // ---------- Windows Firewall ----------
    // A block rule wins over any allow rule (the MariaDB installer adds one), and Windows never filters
    // loopback traffic, so http://localhost and 127.0.0.1:3306 keep working while other devices are refused.
    private static string RuleName(string key) => key == "apache" ? "D7M - Block Apache from the network" : "D7M - Block MariaDB from the network";

    private static bool FirewallOn(string key)
    {
        try { return Shell.RunSync("netsh.exe", $"advfirewall firewall show rule name=\"{RuleName(key)}\"", 8000).code == 0; }
        catch { return false; }
    }

    private static async Task SetFirewallAsync(string key, bool on)
    {
        var name = RuleName(key);
        await Shell.RunAsync("netsh.exe", $"advfirewall firewall delete rule name=\"{name}\"", timeoutMs: 15000);
        if (on)
        {
            var exe = ServiceManager.ServiceExe(key) ?? throw new Exception((key == "apache" ? "Apache" : "MariaDB") + " isn't installed as a service");
            var (code, output) = await Shell.RunAsync("netsh.exe",
                $"advfirewall firewall add rule name=\"{name}\" dir=in action=block program=\"{exe}\" enable=yes profile=any", timeoutMs: 15000);
            if (code != 0) throw new Exception("Windows Firewall refused the rule (run D7M as administrator): " + output.Trim());
        }
        Log.Ok($"Windows Firewall: {(key == "apache" ? "Apache" : "MariaDB")} {(on ? "blocked from other devices" : "reachable from the network again")}");
    }

    // ---------- Apache ----------
    private const string SecInclude = "conf/extra/d7m-security.conf";
    private static string HttpdConf(string a) => Path.Combine(a, "conf", "httpd.conf");
    private static string SecConf(string a) => Path.Combine(a, "conf", "extra", "d7m-security.conf");
    private static string SslConf(string a) => Path.Combine(a, "conf", "extra", "httpd-ssl.conf");
    private static string SitesConf(string a) => Path.Combine(a, "conf", "extra", "d7m-sites.conf");
    private static readonly Regex ListenRx = new(@"(?m)^([ \t]*Listen[ \t]+)(?:\d{1,3}(?:\.\d{1,3}){3}:|\[[^\]]*\]:)?(\d+)", RegexOptions.IgnoreCase);

    private static bool Included(string a) =>
        Regex.IsMatch(File.ReadAllText(HttpdConf(a)), $@"(?m)^\s*Include(Optional)?\s+""?{Regex.Escape(SecInclude)}""?\s*$");

    /// <summary>True when every Listen line in httpd.conf binds to 127.0.0.1 or [::1].</summary>
    public static bool ApacheLocalOnly(string a)
    {
        try
        {
            var lines = ListenRx.Matches(File.ReadAllText(HttpdConf(a))).Select(m => m.Value).ToList();
            return lines.Count > 0 && lines.All(l => Regex.IsMatch(l, @"Listen\s+(127\.0\.0\.1|\[::1\]):", RegexOptions.IgnoreCase));
        }
        catch { return false; }
    }

    private static async Task SetApacheLocalAsync(bool on)
    {
        var a = ServiceManager.ApacheDir() ?? throw new Exception("Apache isn't installed");
        var files = new[] { HttpdConf(a), SslConf(a), SitesConf(a) }.Where(File.Exists).ToList();
        await ChangeApacheFilesAsync(a, files, f => ListenRx.Replace(f, m => m.Groups[1].Value + (on ? "127.0.0.1:" : "") + m.Groups[2].Value), "ap.local");
        Log.Ok(on ? "Apache: listens on 127.0.0.1 only (applies after a restart)" : "Apache: listens on every network again (applies after a restart)");
    }

    private static async Task SetApacheHardeningAsync(string id, bool on)
    {
        var a = ServiceManager.ApacheDir() ?? throw new Exception("Apache isn't installed");
        var sec = File.Exists(SecConf(a)) && Included(a) ? File.ReadAllText(SecConf(a)) : "";
        var set = new[] { "hide", "headers", "index" }.Where(x => sec.Contains("# d7m:" + x)).ToHashSet();
        var name = id[3..];
        if (on) set.Add(name); else set.Remove(name);

        var before = new Dictionary<string, string?> { [SecConf(a)] = File.Exists(SecConf(a)) ? File.ReadAllText(SecConf(a)) : null, [HttpdConf(a)] = File.ReadAllText(HttpdConf(a)) };
        ServiceManager.NoteOwnWrite(SecConf(a));
        File.WriteAllText(SecConf(a), BuildSecConf(a, set));
        DevTools.EnsureInclude(a, SecInclude);
        // X-Powered-By also comes from PHP itself; expose_php covers it when mod_headers isn't loaded.
        string? ini = Path.Combine(Paths.PhpCurrent, "php.ini");
        if (name == "hide" && File.Exists(ini)) before[ini] = File.ReadAllText(ini); else ini = null;
        if (ini != null)
        {
            var text = File.ReadAllText(ini);
            text = Regex.IsMatch(text, @"(?m)^\s*;?\s*expose_php\s*=.*$")
                ? Regex.Replace(text, @"(?m)^\s*;?\s*expose_php\s*=.*$", $"expose_php = {(on ? "Off" : "On")}")
                : text.TrimEnd() + $"\r\nexpose_php = {(on ? "Off" : "On")}\r\n";
            ServiceManager.NoteOwnWrite(ini);
            File.WriteAllText(ini, text);
        }
        await TestOrRollbackAsync(before);
        ServiceManager.MarkPending("apache", "sec|" + id);
        Log.Ok($"Apache security: {name} {(on ? "on" : "off")} (applies after a restart)");
    }

    internal static string BuildSecConf(string a, HashSet<string> set)
    {
        var sb = new StringBuilder("# Security options · managed by D7M Services (Services > Security). Changes here are overwritten.\r\n");
        if (set.Contains("hide"))
            sb.Append("\r\n# d7m:hide\r\nServerTokens Prod\r\nServerSignature Off\r\n<IfModule headers_module>\r\n    Header always unset X-Powered-By\r\n    Header unset X-Powered-By\r\n</IfModule>\r\n");
        if (set.Contains("headers"))
            sb.Append("\r\n# d7m:headers\r\nTraceEnable Off\r\n<IfModule headers_module>\r\n    Header always set X-Content-Type-Options \"nosniff\"\r\n    Header always set X-Frame-Options \"SAMEORIGIN\"\r\n    Header always set Referrer-Policy \"strict-origin-when-cross-origin\"\r\n</IfModule>\r\n");
        if (set.Contains("index"))
        {
            var m = Regex.Match(File.ReadAllText(HttpdConf(a)), @"(?m)^\s*DocumentRoot\s+""?([^""\r\n]+?)""?\s*$");
            var root = m.Success ? m.Groups[1].Value : "${SRVROOT}/htdocs";
            sb.Append($"\r\n# d7m:index\r\n<Directory \"{root}\">\r\n    Options -Indexes\r\n</Directory>\r\n");
        }
        return sb.ToString();
    }

    private static async Task ChangeApacheFilesAsync(string a, List<string> files, Func<string, string> change, string id)
    {
        var before = files.ToDictionary(f => f, f => (string?)File.ReadAllText(f));
        foreach (var f in files)
        {
            var next = change(before[f]!);
            if (next == before[f]) continue;
            ServiceManager.NoteOwnWrite(f);
            File.WriteAllText(f, next);
        }
        await TestOrRollbackAsync(before);
        ServiceManager.MarkPending("apache", "sec|" + id);
    }

    /// <summary>Runs httpd -t; when Apache rejects the change, every file goes back to how it was.</summary>
    private static async Task TestOrRollbackAsync(Dictionary<string, string?> before)
    {
        var (ok, output) = await ServiceManager.TestApacheConfig();
        if (ok) return;
        foreach (var (f, text) in before)
        {
            ServiceManager.NoteOwnWrite(f);
            if (text == null) File.Delete(f); else File.WriteAllText(f, text);
        }
        throw new Exception("Apache rejected the change, so nothing was changed: " + output);
    }

    // ---------- MariaDB my.ini ----------
    internal static string? IniValue(string ini, string section, string keyPattern)
    {
        string? cur = null, val = null;
        foreach (var raw in File.ReadLines(ini))
        {
            var line = raw.Trim();
            var s = Regex.Match(line, @"^\[(.+)\]$");
            if (s.Success) { cur = s.Groups[1].Value.Trim(); continue; }
            if (!string.Equals(cur, section, StringComparison.OrdinalIgnoreCase)) continue;
            var m = Regex.Match(line, $@"^(?:{keyPattern})\s*=\s*(.*)$", RegexOptions.IgnoreCase);
            if (m.Success) val = m.Groups[1].Value.Trim().Trim('"');
        }
        return val;
    }

    /// <summary>Sets (or removes, when value is null) a key in the [mysqld] section of my.ini.</summary>
    private static void SetMaria(string keyPattern, string key, string? value, string id)
    {
        var ini = ServiceManager.MariaPaths().myIni;
        if (ini == null || !File.Exists(ini)) throw new Exception("MariaDB isn't installed");
        var lines = File.ReadAllLines(ini).ToList();
        int start = -1, end = lines.Count;
        for (int i = 0; i < lines.Count; i++)
        {
            var t = lines[i].Trim();
            if (!t.StartsWith('[')) continue;
            if (start >= 0) { end = i; break; }
            if (t.Equals("[mysqld]", StringComparison.OrdinalIgnoreCase)) start = i;
        }
        if (start < 0) { lines.Add("[mysqld]"); start = lines.Count - 1; end = lines.Count; }
        var rx = new Regex($@"^\s*(?:{keyPattern})\s*=", RegexOptions.IgnoreCase);
        for (int i = end - 1; i > start; i--) if (rx.IsMatch(lines[i])) lines.RemoveAt(i);
        if (value != null)
        {
            var at = start + 1;
            while (at < lines.Count && at < end && !lines[at].TrimStart().StartsWith('[') && lines[at].Trim().Length > 0) at++;
            lines.Insert(Math.Min(at, lines.Count), $"{key}={value}");
        }
        ServiceManager.NoteOwnWrite(ini);
        File.WriteAllText(ini, string.Join("\r\n", lines) + "\r\n");
        ServiceManager.MarkPending("maria", "sec|" + id);
        Log.Ok($"MariaDB: {key} {(value != null ? "= " + value : "removed")} (applies after a restart)");
    }

    // ---------- MariaDB root password ----------
    /// <summary>
    /// Changes the password of every root account. The current password goes to the client through MYSQL_PWD and the
    /// SQL through stdin, so neither shows up in a command line; neither is ever logged.
    /// </summary>
    public static async Task ChangeRootPasswordAsync(string current, string next)
    {
        if (string.IsNullOrEmpty(next)) throw new Exception("The new password is empty");
        if (!ServiceManager.IsRunning("maria")) throw new Exception("Start MariaDB first");
        var dir = ServiceManager.MariaPaths().baseDir ?? throw new Exception("MariaDB isn't installed");
        var client = new[] { "mariadb.exe", "mysql.exe" }.Select(x => Path.Combine(dir, "bin", x)).FirstOrDefault(File.Exists)
            ?? throw new Exception("The MariaDB client (mariadb.exe) wasn't found in " + Path.Combine(dir, "bin"));

        var (code, output) = await SqlAsync(client, current, "SELECT Host FROM mysql.user WHERE User='root';");
        if (code != 0)
            throw new Exception(output.Contains("Access denied", StringComparison.OrdinalIgnoreCase) ? "The current password is wrong" : output.Trim());
        var hosts = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
        if (hosts.Count == 0) hosts.Add("localhost");

        var sql = new StringBuilder();
        foreach (var h in hosts) sql.Append($"ALTER USER 'root'@'{Esc(h)}' IDENTIFIED BY '{Esc(next)}';\n");
        sql.Append("FLUSH PRIVILEGES;\n");
        (code, output) = await SqlAsync(client, current, sql.ToString());
        if (code != 0) throw new Exception(output.Trim());
        Log.Ok($"MariaDB: root password changed ({hosts.Count} account{(hosts.Count == 1 ? "" : "s")})");
    }

    private static string Esc(string s) => s.Replace("\\", "\\\\").Replace("'", "\\'");

    private static async Task<(int code, string output)> SqlAsync(string client, string password, string sql)
    {
        var psi = new ProcessStartInfo(client, $"--user=root --host=localhost --protocol=TCP --port={ServiceManager.MariaPort()} --batch --skip-column-names --connect-timeout=10")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        psi.Environment["MYSQL_PWD"] = password;
        using var p = Process.Start(psi)!;
        await p.StandardInput.WriteAsync(sql);
        p.StandardInput.Close();
        var outTask = p.StandardOutput.ReadToEndAsync();
        var errTask = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw new Exception("MariaDB didn't answer in 30 seconds"); }
        return (p.ExitCode, await outTask + await errTask);
    }
}
