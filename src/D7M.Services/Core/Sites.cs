using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace D7M.Core;

public record Site(string Name, string Root, bool Https);
public record SiteView(string Name, string Root, string DocRoot, bool Https, bool RootExists, string Url);

/// <summary>Local sites: Apache virtual hosts, hosts-file entries and mkcert HTTPS certificates.</summary>
public static class Sites
{
    private static string HostsFile => Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts");
    public static string Tools => Paths.Ensure(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "D7M Services", "tools"));
    private static string Mkcert => Path.Combine(Tools, "mkcert.exe");

    private static string Apache() => ServiceManager.ApacheDir() ?? throw new Exception("Install Apache first.");
    private static string Store(string a) => Path.Combine(a, "conf", "d7m-sites.json");
    private static string ConfFile(string a) => Path.Combine(a, "conf", "extra", "d7m-sites.conf");
    private static string CertDir(string a) => Paths.Ensure(Path.Combine(a, "conf", "d7m-certs"));

    public static List<Site> Load()
    {
        var a = ServiceManager.ApacheDir();
        if (a == null || !File.Exists(Store(a))) return new();
        try { return JsonSerializer.Deserialize<List<Site>>(File.ReadAllText(Store(a)), Json.Opts) ?? new(); }
        catch { return new(); }
    }

    /// <summary>Laravel/Symfony-style projects serve from /public.</summary>
    public static string DocRoot(string root) =>
        File.Exists(Path.Combine(root, "public", "index.php")) && (File.Exists(Path.Combine(root, "artisan")) || File.Exists(Path.Combine(root, "composer.json")))
            ? Path.Combine(root, "public") : root;

    public static List<SiteView> List()
    {
        var a = ServiceManager.ApacheDir();
        var http = a != null ? ServiceManager.ApachePorts(a).FirstOrDefault(p => p != 443, 80) : 80;
        return Load().Select(s => new SiteView(s.Name, s.Root, DocRoot(s.Root), s.Https, Directory.Exists(s.Root),
            s.Https ? $"https://{s.Name}/" : $"http://{s.Name}{(http != 80 ? ":" + http : "")}/")).ToList();
    }

    public static bool MkcertReady => File.Exists(Mkcert);

    public static async Task AddAsync(string name, string? root, bool https)
    {
        name = name.Trim().ToLowerInvariant();
        if (!Regex.IsMatch(name, @"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$"))
            throw new Exception("Use a name like myapp.test (letters, numbers, dashes and a dot).");
        if (name is "localhost") throw new Exception("localhost is already served by Apache.");
        var list = Load();
        if (list.Any(s => s.Name == name)) throw new Exception($"{name} already exists.");
        root = string.IsNullOrWhiteSpace(root) ? Path.Combine(@"C:\sites", name.Split('.')[0]) : root.Trim();
        if (!Directory.Exists(root))
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "index.php"),
                $"<!doctype html><meta charset=\"utf-8\"><title>{name}</title><body style=\"font-family:system-ui;padding:48px\"><h1>{name} works</h1><p><?= 'PHP ' . PHP_VERSION ?> · edit <code>{root.Replace("\\", "\\\\")}\\index.php</code></p>");
        }
        list.Add(new Site(name, root, https));
        await ApplyAsync(list);
        Log.Ok($"Site {name} added ({root})");
    }

    public static async Task RemoveAsync(string name)
    {
        var list = Load();
        if (list.RemoveAll(s => s.Name == name) == 0) return;
        await ApplyAsync(list);
        Log.Info($"Site {name} removed (its folder was kept)");
    }

    public static async Task SetHttpsAsync(string name, bool on)
    {
        var list = Load().Select(s => s.Name == name ? s with { Https = on } : s).ToList();
        await ApplyAsync(list);
        Log.Info($"Site {name}: HTTPS {(on ? "on" : "off")}");
    }

    /// <summary>Writes Apache config, hosts entries and certificates for the list. Rolls back if Apache rejects the config.</summary>
    private static async Task ApplyAsync(List<Site> list)
    {
        var a = Apache();
        if (list.Any(s => s.Https)) await EnsureCertsAsync(list.Where(s => s.Https).Select(s => s.Name).ToList(), a);

        var conf = ConfFile(a);
        var httpd = Path.Combine(a, "conf", "httpd.conf");
        var oldConf = File.Exists(conf) ? File.ReadAllText(conf) : null;
        var oldHttpd = File.ReadAllText(httpd);
        var oldStore = File.Exists(Store(a)) ? File.ReadAllText(Store(a)) : null;
        var oldHosts = File.ReadAllText(HostsFile);

        File.WriteAllText(conf, BuildConf(a, list, oldHttpd));
        File.WriteAllText(Store(a), JsonSerializer.Serialize(list, new JsonSerializerOptions(Json.Opts) { WriteIndented = true }));
        DevTools.EnsureInclude(a, "conf/extra/d7m-sites.conf");
        WriteHosts(list.Select(s => s.Name));
        try { await DevTools.ReloadApacheAsync(); }
        catch
        {
            if (oldConf != null) File.WriteAllText(conf, oldConf); else File.Delete(conf);
            ServiceManager.NoteOwnWrite(httpd);
            File.WriteAllText(httpd, oldHttpd);
            if (oldStore != null) File.WriteAllText(Store(a), oldStore); else File.Delete(Store(a));
            File.WriteAllText(HostsFile, oldHosts);
            throw;
        }
    }

    /// <summary>The d7m-sites.conf text for a site list.</summary>
    internal static string BuildConf(string a, List<Site> list, string oldHttpd)
    {
        var ports = ServiceManager.ApachePorts(a, includeSites: false);
        var http = ports.FirstOrDefault(p => p != 443, 80);
        var sb = new StringBuilder("# Local sites · managed by D7M Services. Edit them in D7M; changes here are overwritten.\r\n\r\n");
        if (list.Any(s => s.Https))
        {
            sb.Append("<IfModule !ssl_module>\r\n    LoadModule ssl_module modules/mod_ssl.so\r\n</IfModule>\r\n");
            sb.Append("<IfModule !socache_shmcb_module>\r\n    LoadModule socache_shmcb_module modules/mod_socache_shmcb.so\r\n</IfModule>\r\n");
            // Another Listen 443 (from httpd-ssl.conf) would make Apache refuse to start.
            if (!ports.Contains(443)) sb.Append(Security.ApacheLocalOnly(a) ? "Listen 127.0.0.1:443\r\n" : "Listen 443\r\n");
            sb.Append("\r\n");
        }
        foreach (var s in list)
        {
            var doc = DocRoot(s.Root).Replace('\\', '/');
            var dir = $"    <Directory \"{doc}\">\r\n        Options Indexes FollowSymLinks\r\n        AllowOverride All\r\n        Require all granted\r\n    </Directory>\r\n";
            sb.Append($"<VirtualHost *:{http}>\r\n    ServerName {s.Name}\r\n    DocumentRoot \"{doc}\"\r\n{dir}</VirtualHost>\r\n");
            if (s.Https)
            {
                var cd = CertDir(a).Replace('\\', '/');
                sb.Append($"<VirtualHost *:443>\r\n    ServerName {s.Name}\r\n    DocumentRoot \"{doc}\"\r\n    SSLEngine on\r\n    SSLCertificateFile \"{cd}/{s.Name}.pem\"\r\n    SSLCertificateKeyFile \"{cd}/{s.Name}-key.pem\"\r\n{dir}</VirtualHost>\r\n");
            }
            sb.Append("\r\n");
        }
        // A plain "localhost" vhost must come first so http://localhost keeps working once name-based vhosts exist.
        var vhosts = Path.Combine(a, "conf", "extra", "httpd-vhosts.conf");
        var vhostsIncluded = Regex.IsMatch(oldHttpd, @"(?m)^\s*Include\s+conf/extra/httpd-vhosts\.conf");
        if (!vhostsIncluded || !File.Exists(vhosts) || !File.ReadAllText(vhosts).Contains("ServerName localhost"))
            sb.Insert(0, $"<VirtualHost *:{http}>\r\n    ServerName localhost\r\n    DocumentRoot \"${{SRVROOT}}/htdocs\"\r\n</VirtualHost>\r\n\r\n");

        return sb.ToString();
    }

    private static void WriteHosts(IEnumerable<string> names)
    {
        var lines = File.ReadAllLines(HostsFile).Where(l => !l.TrimEnd().EndsWith("# D7M")).ToList();
        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1])) lines.RemoveAt(lines.Count - 1);
        var add = names.SelectMany(n => new[] { $"127.0.0.1\t{n}\t# D7M", $"::1\t{n}\t# D7M" }).ToList();
        if (add.Count > 0) { lines.Add(""); lines.AddRange(add); }
        File.WriteAllText(HostsFile, string.Join("\r\n", lines) + "\r\n");
    }

    /// <summary>Downloads mkcert once, trusts its local CA, and makes a certificate per site.</summary>
    private static async Task EnsureCertsAsync(List<string> names, string apache)
    {
        if (!File.Exists(Mkcert))
        {
            var a = await GitHub.LatestAssetAsync("FiloSottile/mkcert", n => n.EndsWith("-windows-amd64.exe"), CancellationToken.None);
            await Downloader.DownloadAsync(a.url, Mkcert, (_, _, _) => { }, CancellationToken.None);
            Log.Ok($"mkcert {a.tag} downloaded");
        }
        var caRoot = Paths.Ensure(Path.Combine(Tools, "mkcert-ca"));
        var env = new Dictionary<string, string> { ["CAROOT"] = caRoot };
        if (!File.Exists(Path.Combine(caRoot, "rootCA.pem")) || !Trusted)
        {
            // Windows asks once to trust the new local certificate authority.
            var (code, output) = await RunMkcert("-install", env);
            if (code != 0) throw new Exception("mkcert couldn't install its local CA: " + output.Trim());
            Trusted = true;
            Log.Ok("Local HTTPS certificate authority trusted");
        }
        foreach (var n in names)
        {
            var pem = Path.Combine(CertDir(apache), n + ".pem");
            if (File.Exists(pem)) continue;
            var (code, output) = await RunMkcert($"-cert-file \"{pem}\" -key-file \"{Path.Combine(CertDir(apache), n + "-key.pem")}\" {n}", env);
            if (code != 0) throw new Exception($"Certificate for {n} failed: " + output.Trim());
        }
    }

    private static bool Trusted
    {
        get => File.Exists(Path.Combine(Tools, "mkcert-ca", "trusted.d7m"));
        set { if (value) File.WriteAllText(Path.Combine(Tools, "mkcert-ca", "trusted.d7m"), DateTime.Now.ToString("s")); }
    }

    private static async Task<(int, string)> RunMkcert(string args, Dictionary<string, string> env)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(Mkcert, args)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;
        using var p = System.Diagnostics.Process.Start(psi)!;
        var o = await p.StandardOutput.ReadToEndAsync() + await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, o);
    }
}
