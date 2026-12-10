using System.Text.Json;
using System.Text.RegularExpressions;

namespace D7M.Linux;

public record Detected(bool Installed, string? Version = null, string? Path = null);

public class LxApp
{
    public required string Id, Name, Icon;
    public string Source = "";
    public double EstimateMb = 30;
    /// <summary>Packages per package manager (apt, dnf, pacman, zypper). Null means Flathub.</summary>
    public Dictionary<string, string[]>? Pkgs;
    public string? Flatpak;
    public Func<Task<Detected>>? DetectFn;
    /// <summary>Root shell commands to run after the packages install (enable services and so on). Constants only.</summary>
    public Func<string?>? Post;
    public string[]? LaunchCmd;
    public bool Custom;

    public string Kind => Flatpak != null ? "Flatpak" : Distro.Pm ?? "—";
    public bool Available => Flatpak != null || (Distro.Pm != null && Pkgs != null && Pkgs.ContainsKey(Distro.Pm));

    public async Task<Detected> DetectAsync()
    {
        if (DetectFn != null) return await DetectFn();
        if (Flatpak != null) return LxApps.FlatpakInstalled(Flatpak) is { } v ? new Detected(true, v, Flatpak) : new Detected(false);
        return new Detected(false);
    }
}

public static class LxApps
{
    // "--version" output -> first x.y(.z) number.
    private static async Task<Detected> Ver(string exe, params string[] args)
    {
        var path = Sh.Which(exe);
        if (path == null) return new Detected(false);
        var o = await Sh.Out(path, args.Length == 0 ? new[] { "--version" } : args);
        return new Detected(true, Regex.Match(o, @"\d+\.\d+(\.\d+)?").Value is { Length: > 0 } v ? v : null, path);
    }

    private static string? ApacheBin() => Sh.Which("apache2") ?? Sh.Which("httpd") ?? (File.Exists("/usr/sbin/apache2") ? "/usr/sbin/apache2" : File.Exists("/usr/sbin/httpd") ? "/usr/sbin/httpd" : null);

    public static readonly List<LxApp> Builtin = new()
    {
        new() { Id = "py", Name = "Python + pip", Icon = "ti-brand-python", Source = "python3, pip, venv", EstimateMb = 60,
            Pkgs = new() { ["apt"] = new[] { "python3", "python3-pip", "python3-venv" }, ["dnf"] = new[] { "python3", "python3-pip" }, ["pacman"] = new[] { "python", "python-pip" }, ["zypper"] = new[] { "python3", "python3-pip" } },
            DetectFn = () => Ver("python3") },
        new() { Id = "node", Name = "Node.js + npm", Icon = "ti-brand-nodejs", Source = "nodejs, npm", EstimateMb = 70,
            Pkgs = new() { ["apt"] = new[] { "nodejs", "npm" }, ["dnf"] = new[] { "nodejs", "npm" }, ["pacman"] = new[] { "nodejs", "npm" }, ["zypper"] = new[] { "nodejs-default", "npm-default" } },
            DetectFn = () => Ver("node") },
        new() { Id = "git", Name = "Git", Icon = "ti-brand-git", Source = "git", EstimateMb = 40,
            Pkgs = new() { ["apt"] = new[] { "git" }, ["dnf"] = new[] { "git" }, ["pacman"] = new[] { "git" }, ["zypper"] = new[] { "git" } },
            DetectFn = () => Ver("git") },
        new() { Id = "maria", Name = "MariaDB", Icon = "ti-database", Source = "mariadb-server", EstimateMb = 120,
            Pkgs = new() { ["apt"] = new[] { "mariadb-server", "mariadb-client" }, ["dnf"] = new[] { "mariadb-server" }, ["pacman"] = new[] { "mariadb" }, ["zypper"] = new[] { "mariadb", "mariadb-client" } },
            DetectFn = async () => (Sh.Which("mariadbd") ?? Sh.Which("mysqld") ?? (File.Exists("/usr/sbin/mariadbd") ? "/usr/sbin/mariadbd" : null)) is { } p ? await Ver(Sh.Which("mariadb") ?? p) : new Detected(false),
            // Arch ships an empty data directory; everyone gets the service started and enabled.
            Post = () => (Distro.Pm == "pacman" ? "[ -d /var/lib/mysql/mysql ] || mariadb-install-db --user=mysql --basedir=/usr --datadir=/var/lib/mysql; " : "") + "systemctl enable --now mariadb" },
        new() { Id = "apache", Name = "Apache", Icon = "ti-feather", Source = "apache2 / httpd", EstimateMb = 10,
            Pkgs = new() { ["apt"] = new[] { "apache2" }, ["dnf"] = new[] { "httpd" }, ["pacman"] = new[] { "apache" }, ["zypper"] = new[] { "apache2" } },
            DetectFn = async () => ApacheBin() is { } b ? await Ver(b, "-v") : new Detected(false),
            Post = () => $"systemctl enable --now {LxServices.Unit("apache")}" },
        new() { Id = "php", Name = "PHP", Icon = "ti-brand-php", Source = "php + Apache module + common extensions", EstimateMb = 40,
            Pkgs = new()
            {
                ["apt"] = new[] { "php", "libapache2-mod-php", "php-cli", "php-mysql", "php-mbstring", "php-xml", "php-curl", "php-zip", "php-gd", "php-intl" },
                ["dnf"] = new[] { "php", "php-cli", "php-mysqlnd", "php-mbstring", "php-xml", "php-gd", "php-intl", "php-pdo" },
                ["pacman"] = new[] { "php", "php-gd", "php-intl" },
                ["zypper"] = new[] { "php8", "php8-mysql", "php8-mbstring", "php8-curl", "php8-zip", "php8-gd", "php8-intl", "apache2-mod_php8" },
            },
            DetectFn = () => Ver("php"),
            Post = () => Distro.Pm is "dnf" or "apt" && LxServices.Installed("apache") ? $"systemctl try-restart {LxServices.Unit("apache")} || true" : null },
        new() { Id = "composer", Name = "Composer", Icon = "ti-package", Source = "composer", EstimateMb = 3,
            Pkgs = new() { ["apt"] = new[] { "composer" }, ["dnf"] = new[] { "composer" }, ["pacman"] = new[] { "composer" }, ["zypper"] = new[] { "php-composer2" } },
            DetectFn = () => Ver("composer") },
        new() { Id = "code", Name = "Visual Studio Code", Icon = "ti-brand-vscode", Source = "Flathub · com.visualstudio.code", EstimateMb = 400, Flatpak = "com.visualstudio.code" },
        new() { Id = "pulsar", Name = "Pulsar", Icon = "ti-atom-2", Source = "Flathub · dev.pulsar_edit.Pulsar", EstimateMb = 450, Flatpak = "dev.pulsar_edit.Pulsar" },
        new() { Id = "steam", Name = "Steam", Icon = "ti-brand-steam", Source = "Flathub · com.valvesoftware.Steam", EstimateMb = 600, Flatpak = "com.valvesoftware.Steam" },
    };

    public static IEnumerable<LxApp> All() => Builtin.Where(a => a.Available).Concat(Settings.Current.CustomApps.Select(ToApp));
    public static LxApp Find(string id) => All().FirstOrDefault(a => a.Id == id) ?? throw new Exception("Unknown app " + id);
    public static LxApp ToApp(CustomApp c) => new() { Id = "f:" + c.Id, Name = c.Name, Icon = "ti-package", Source = "Flathub · " + c.Id, EstimateMb = 200, Flatpak = c.Id, Custom = true };

    // ---------------------------------------------------------------- Flathub
    private static Dictionary<string, string>? _flatpaks;
    public static async Task RefreshFlatpaksAsync()
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Sh.Which("flatpak") != null)
            foreach (var l in (await Sh.Out("flatpak", "list", "--app", "--columns=application,version")).Split('\n'))
            {
                var p = l.Split('\t');
                if (p[0].Trim().Length > 0) d[p[0].Trim()] = p.Length > 1 && p[1].Trim().Length > 0 ? p[1].Trim() : "installed";
            }
        _flatpaks = d;
    }
    public static string? FlatpakInstalled(string id) => _flatpaks != null && _flatpaks.TryGetValue(id, out var v) ? v : null;

    public static readonly (string Id, string Name)[] Suggested =
    {
        ("org.mozilla.firefox", "Firefox"), ("com.google.Chrome", "Google Chrome"), ("org.videolan.VLC", "VLC"), ("com.obsproject.Studio", "OBS Studio"),
        ("org.gimp.GIMP", "GIMP"), ("org.libreoffice.LibreOffice", "LibreOffice"), ("com.spotify.Client", "Spotify"), ("org.telegram.desktop", "Telegram"),
        ("com.heidisql.HeidiSQL", "HeidiSQL"), ("io.dbeaver.DBeaverCommunity", "DBeaver"), ("com.getpostman.Postman", "Postman"), ("org.blender.Blender", "Blender"),
    };

    public static async Task<List<object>> SearchFlathubAsync(string q)
    {
        if (Sh.Which("flatpak") == null) throw new Exception("Flatpak isn't installed yet. Install any Flathub app from the list first, or install flatpak.");
        var (code, o) = await Sh.RunAsync("flatpak", new[] { "search", "--columns=name,application,version", q }, timeoutMs: 60_000);
        if (code != 0) throw new Exception(Sh.Tail(o));
        return o.Split('\n').Select(l => l.Split('\t')).Where(p => p.Length >= 2 && p[1].Contains('.'))
            .Select(p => (object)new { name = p[0].Trim(), id = p[1].Trim(), version = p.Length > 2 ? p[2].Trim() : null }).Take(30).ToList();
    }
}

// ---------------------------------------------------------------- install queue
public class Job
{
    public required string Key, Label;
    public string Kind = "native", State = "queued", Phase = "install";
    public double P; public string? Detail, Error; public long Got, Total; public double Speed;
    public bool HasPkgs => false;
    public DateTime Started;
}

public static class LxInstaller
{
    private static readonly List<Job> Queue = new();
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static bool _running;
    private static DateTime _batchStart;
    private static CancellationTokenSource _cts = new();
    public static event Action<Job>? Updated;
    public static event Action? QueueChanged;
    public static event Action<Job>? Finished;
    public static event Action<object>? BatchDone;

    public static List<Job> Snapshot() { lock (Queue) return Queue.ToList(); }

    public static void Enqueue(string id)
    {
        var app = LxApps.Find(id);
        lock (Queue)
        {
            if (Queue.Any(j => j.Key == id && j.State is "queued" or "active")) return;
            Queue.RemoveAll(j => j.Key == id);
            if (!Queue.Any(j => j.State is "queued" or "active")) { Queue.Clear(); _batchStart = DateTime.Now; }
            Queue.Add(new Job { Key = id, Label = app.Name });
        }
        QueueChanged?.Invoke();
        _ = RunAsync();
    }

    public static void Cancel(string key)
    {
        lock (Queue)
        {
            var j = Queue.FirstOrDefault(x => x.Key == key);
            if (j == null) return;
            if (j.State == "queued") { j.State = "cancelled"; Queue.Remove(j); }
            else if (j.State == "active") _cts.Cancel();
        }
        QueueChanged?.Invoke();
    }

    private static async Task RunAsync()
    {
        if (!await Gate.WaitAsync(0)) return;
        try
        {
            _running = true;
            while (true)
            {
                Job? j;
                lock (Queue) j = Queue.FirstOrDefault(x => x.State == "queued");
                if (j == null) break;
                _cts = new CancellationTokenSource();
                j.State = "active"; j.Started = DateTime.Now; j.P = 0; j.Detail = null;
                QueueChanged?.Invoke();
                try
                {
                    await InstallAsync(LxApps.Find(j.Key), j, _cts.Token);
                    j.State = "done"; j.P = 100;
                    Log.Ok($"{j.Label} installed");
                }
                catch (OperationCanceledException) { j.State = "failed"; j.Error = "Cancelled"; Log.Warn($"{j.Label}: cancelled"); }
                catch (Exception ex) { j.State = "failed"; j.Error = ex.Message; Log.Error($"{j.Label} failed", ex); }
                Updated?.Invoke(j);
                Finished?.Invoke(j);
                QueueChanged?.Invoke();
            }
            List<Job> done;
            lock (Queue) done = Queue.ToList();
            if (done.Count > 0)
            {
                var file = Path.Combine(Paths.Logs, $"report-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                var items = done.Select(x => new { label = x.Label, state = x.State, error = x.Error, seconds = (int)(DateTime.Now - x.Started).TotalSeconds }).ToList();
                try { File.WriteAllText(file, JsonSerializer.Serialize(items, Json.Opts)); } catch { }
                BatchDone?.Invoke(new { items, started = _batchStart, ended = DateTime.Now, unattended = false, file = Paths.Logs });
            }
        }
        finally { _running = false; Gate.Release(); }
    }

    public static bool AnyLive() { lock (Queue) return _running || Queue.Any(j => j.State is "queued" or "active"); }

    private static void Report(Job j, double p, string? detail)
    {
        j.P = Math.Max(j.P, Math.Min(99, p));
        if (detail != null) j.Detail = detail.Length > 120 ? detail[..120] : detail;
        Updated?.Invoke(j);
    }

    private static async Task InstallAsync(LxApp app, Job j, CancellationToken ct)
    {
        if (app.Flatpak != null) { await FlatpakAsync(app.Flatpak, j, ct); await LxApps.RefreshFlatpaksAsync(); return; }
        var pkgs = app.Pkgs![Distro.Pm!];
        var script = Distro.InstallScript(pkgs);
        if (app.Post?.Invoke() is { Length: > 0 } post) script += " && " + post;
        Report(j, 1, "Waiting for your password (pkexec)…");
        int lines = 0;
        var (code, output) = await Sh.RootShAsync(script, l =>
        {
            // apt: APT::Status-Fd lines "dlstatus:n:percent:text" / "pmstatus:pkg:percent:text"
            var m = Regex.Match(l, @"^(dl|pm)status:[^:]*:([\d.]+):(.*)$");
            if (m.Success)
            {
                var pct = double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                Report(j, m.Groups[1].Value == "dl" ? pct * .4 : 40 + pct * .6, m.Groups[3].Value);
                return;
            }
            var t = l.Trim();
            if (t.Length == 0) return;
            lines++;
            Report(j, 95 * (1 - Math.Exp(-lines / 60.0)), t);
        }, ct);
        if (code == 126 || code == 127 && output.Contains("pkexec")) throw new Exception("Authentication was cancelled");
        if (code != 0) throw new Exception(Sh.Tail(output));
    }

    private static async Task FlatpakAsync(string id, Job j, CancellationToken ct)
    {
        if (!Sh.SafeName.IsMatch(id)) throw new Exception("Invalid Flathub id");
        if (Sh.Which("flatpak") == null)
        {
            Report(j, 1, "Installing Flatpak first (asks for your password)…");
            var (c0, o0) = await Sh.RootShAsync(Distro.InstallScript(new[] { "flatpak" }), null, ct);
            if (c0 != 0) throw new Exception("Couldn't install flatpak: " + Sh.Tail(o0));
        }
        // Per-user install: no root needed for the app itself.
        await Sh.RunAsync("flatpak", new[] { "remote-add", "--user", "--if-not-exists", "flathub", "https://dl.flathub.org/repo/flathub.flatpakrepo" }, ct: ct);
        int lines = 0;
        var (code, output) = await Sh.RunAsync("flatpak", new[] { "install", "--user", "-y", "--noninteractive", "flathub", id }, l =>
        {
            var m = Regex.Match(l, @"(\d{1,3})%");
            if (m.Success) Report(j, double.Parse(m.Groups[1].Value) * .97, l.Trim());
            else if (l.Trim().Length > 0) Report(j, 90 * (1 - Math.Exp(-++lines / 40.0)), l.Trim());
        }, ct, 3_600_000);
        if (code != 0) throw new Exception(Sh.Tail(output));
    }
}
