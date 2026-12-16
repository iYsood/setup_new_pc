using System.Text.Json;
using System.Text.RegularExpressions;

namespace D7M.Core;

public record PhpBuild(string Version, bool Ts, string Arch, string Url, long? Size, string Vc);
public record PhpBranch(string Branch, string Status, string? Eol, string Vc, List<string> Patches, bool Latest);
public record PhpInstalled(string Branch, string Version, bool Ts, string Arch, string Dir);
public record PhpPick(string Branch, string Version, bool Ts, string Arch);

public static class PhpManager
{
    private const string Base = "https://windows.php.net/downloads/releases/";
    private static readonly string[] DefaultExt = { "curl", "fileinfo", "gd", "intl", "mbstring", "mysqli", "openssl", "pdo_mysql", "sodium", "zip" };
    public static readonly string[] KnownExt = { "bz2", "curl", "exif", "fileinfo", "gd", "gettext", "gmp", "intl", "mbstring", "mysqli", "odbc", "openssl", "pdo_mysql", "pdo_pgsql", "pdo_sqlite", "pgsql", "soap", "sockets", "sodium", "sqlite3", "xsl", "zip" };

    private static List<PhpBuild>? _builds;

    private static async Task<List<PhpBuild>> BuildsAsync(CancellationToken ct = default)
    {
        if (_builds != null) return _builds;
        var list = new List<PhpBuild>();
        // Current releases, with sizes.
        using (var doc = await Net.GetJsonAsync(Base + "releases.json", ct))
        {
            foreach (var br in doc.RootElement.EnumerateObject())
            {
                var ver = br.Value.GetProperty("version").GetString()!;
                foreach (var build in br.Value.EnumerateObject())
                {
                    var m = Regex.Match(build.Name, @"^(ts|nts)-(v[cs]\d+)-(x64|x86)$");
                    if (!m.Success || !build.Value.TryGetProperty("zip", out var zip)) continue;
                    list.Add(new PhpBuild(ver, m.Groups[1].Value == "ts", m.Groups[3].Value, Base + zip.GetProperty("path").GetString(),
                        ParseSize(zip.TryGetProperty("size", out var s) ? s.GetString() : null), m.Groups[2].Value.ToUpperInvariant()));
                }
            }
        }
        // Archived releases, back to 7.0.
        var html = await Net.GetStringAsync(Base + "archives/", ct);
        foreach (Match m in Regex.Matches(html, @"php-(\d+\.\d+\.\d+)(-nts)?-Win32-((?:vc|VC|vs|VS)\d+)-(x64|x86)\.zip"))
        {
            var v = m.Groups[1].Value;
            if (!v.StartsWith("7.") && !v.StartsWith("8.") && !v.StartsWith("9.")) continue;
            var ts = !m.Groups[2].Success;
            var arch = m.Groups[4].Value;
            if (list.Any(b => b.Version == v && b.Ts == ts && b.Arch == arch)) continue;
            list.Add(new PhpBuild(v, ts, arch, Base + "archives/" + m.Value, null, m.Groups[3].Value.ToUpperInvariant()));
        }
        return _builds = list;
    }

    private static long? ParseSize(string? s)
    {
        if (s == null) return null;
        var m = Regex.Match(s, @"([\d.]+)\s*MB");
        return m.Success ? (long)(double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) * 1024 * 1024) : null;
    }

    private static string BranchOf(string v) => string.Join('.', v.Split('.').Take(2));
    private static Version V(string v) => Version.TryParse(v, out var x) ? x : new Version(0, 0);

    public static async Task<List<PhpBranch>> BranchesAsync(CancellationToken ct = default)
    {
        var builds = await BuildsAsync(ct);
        Dictionary<string, (string? support, string? eol)> life = new();
        try
        {
            using var doc = await Net.GetJsonAsync("https://endoflife.date/api/php.json", ct);
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                string? S(string n) => e.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
                life[e.GetProperty("cycle").GetString()!] = (S("support"), S("eol"));
            }
        }
        catch (Exception ex) { Log.Warn("Couldn't read PHP support dates: " + ex.Message); }

        var today = DateTime.UtcNow.Date;
        var branches = builds.Where(b => b.Ts && b.Arch == "x64").GroupBy(b => BranchOf(b.Version))
            .Where(g => V(g.Key) >= new Version(7, 0))
            .OrderByDescending(g => V(g.Key)).ToList();
        var result = new List<PhpBranch>();
        for (int i = 0; i < branches.Count; i++)
        {
            var g = branches[i];
            var patches = g.Select(b => b.Version).Distinct().OrderByDescending(V).ToList();
            string status = "eol";
            string? eol = null;
            if (life.TryGetValue(g.Key, out var l))
            {
                eol = l.eol;
                if (DateTime.TryParse(l.eol, out var e) && e >= today)
                    status = DateTime.TryParse(l.support, out var s) && s >= today ? "active" : "security";
            }
            else if (i < 2) status = "active";
            result.Add(new PhpBranch(g.Key, status, eol, g.First().Vc, patches, i == 0));
        }
        return result;
    }

    public static List<PhpInstalled> Installed()
    {
        var list = new List<PhpInstalled>();
        if (!Directory.Exists(Paths.PhpRoot)) return list;
        foreach (var d in Directory.GetDirectories(Paths.PhpRoot))
        {
            var name = Path.GetFileName(d);
            if (!Regex.IsMatch(name, @"^\d+\.\d+$")) continue;
            var exe = Path.Combine(d, "php.exe");
            if (!File.Exists(exe)) continue;
            var ts = Directory.GetFiles(d, "php*ts.dll").Length > 0;
            var arch = File.Exists(Path.Combine(d, "x86.d7m")) ? "x86" : "x64";
            list.Add(new PhpInstalled(name, Reg.FileVersion(exe) ?? name, ts, arch, d));
        }
        return list.OrderByDescending(x => V(x.Branch)).ToList();
    }

    public static string? Active()
    {
        var t = Junction.Target(Paths.PhpCurrent);
        return t == null ? null : Path.GetFileName(t.TrimEnd('\\'));
    }

    /// <summary>A php.exe on PATH that D7M doesn't manage (for example C:\php8.3).</summary>
    public static (string path, string? version)? External()
    {
        foreach (var dir in EnvPath.Dirs())
        {
            var exe = Path.Combine(dir, "php.exe");
            if (!File.Exists(exe)) continue;
            var full = Path.GetFullPath(exe);
            if (full.StartsWith(Paths.PhpRoot + "\\", StringComparison.OrdinalIgnoreCase)) return null; // ours wins on PATH
            return (full, Reg.FileVersion(full));
        }
        return null;
    }

    public static async Task<string> UrlAsync(PhpPick p)
    {
        var b = (await BuildsAsync()).FirstOrDefault(x => x.Version == p.Version && x.Ts == p.Ts && x.Arch == p.Arch);
        return b?.Url ?? throw new AppError("phpNoBuild", p.Version);
    }

    public static async Task<long> SizeOfAsync(IEnumerable<PhpPick> picks)
    {
        var builds = await BuildsAsync();
        long sum = 0;
        foreach (var p in picks)
            sum += builds.FirstOrDefault(b => b.Version == p.Version && b.Ts == p.Ts && b.Arch == p.Arch)?.Size ?? 30L * 1024 * 1024;
        return sum;
    }

    public static async Task InstallAsync(List<PhpPick> picks, string? active, InstallCtx ctx)
    {
        var builds = await BuildsAsync(ctx.Ct);
        var files = new List<(PhpPick pick, string zip)>();
        foreach (var p in picks)
        {
            var b = builds.FirstOrDefault(x => x.Version == p.Version && x.Ts == p.Ts && x.Arch == p.Arch)
                    ?? throw new AppError("phpNoBuild", $"{p.Version} {(p.Ts ? "TS" : "NTS")} {p.Arch}");
            files.Add((p, await ctx.DownloadAsync(b.Url, Path.GetFileName(new Uri(b.Url).LocalPath), $"PHP {p.Version}")));
        }
        // VC++ runtime check: PHP refuses to start without it.
        await Runtimes.EnsureVcRedistAsync(ctx);
        int i = 0;
        foreach (var (p, zip) in files)
        {
            var dir = Path.Combine(Paths.PhpRoot, p.Branch);
            var keepIni = Path.Combine(dir, "php.ini");
            string? savedIni = File.Exists(keepIni) ? File.ReadAllText(keepIni) : null;
            if (Directory.Exists(dir))
            {
                if (ServiceManager.IsRunning("apache") && Active() == p.Branch) await ServiceManager.StopAsync("apache");
                Directory.Delete(dir, true);
            }
            Directory.CreateDirectory(dir);
            var idx = i;
            Zip.Extract(zip, dir, f => ctx.Install((idx + f / 100.0) / files.Count * 85, Txt.T("extract", "PHP " + p.Version)));
            if (p.Arch == "x86") File.WriteAllText(Path.Combine(dir, "x86.d7m"), "");
            ServiceManager.NoteOwnWrite(keepIni);
            if (savedIni != null) File.WriteAllText(keepIni, RemoveRepeatedExtensions(savedIni));
            else WriteDefaultIni(dir, p.Version);
            Log.Ok($"PHP {p.Version} extracted to {dir}");
            i++;
        }
        ctx.Install(90, Txt.T("phpActivate"));
        var target = active ?? Active() ?? picks.Select(p => p.Branch).OrderByDescending(V).First();
        await SetActiveAsync(target);
        ctx.Install(100, null);
    }

    internal static void WriteDefaultIni(string dir, string version)
    {
        var src = Path.Combine(dir, "php.ini-development");
        if (!File.Exists(src)) return;
        var ini = File.ReadAllText(src);
        var v = V(version);
        var oldStyle = v < new Version(7, 2); // 7.0/7.1 use extension=php_x.dll
        ini = Regex.Replace(ini, @"^;\s*extension_dir\s*=\s*""ext""", "extension_dir = \"ext\"", RegexOptions.Multiline);
        foreach (var e in DefaultExt)
        {
            var name = e == "gd" && v < new Version(8, 0) ? "gd2" : e;
            if (e == "sodium" && v < new Version(7, 2)) continue;
            ini = SetIniExtension(ini, e, true, oldStyle ? $"php_{name}.dll" : name, addIfMissing: false);
        }
        var tz = TimeZoneInfo.TryConvertWindowsIdToIanaId(TimeZoneInfo.Local.Id, out var iana) ? iana : "UTC";
        ini = Regex.Replace(ini, @"^;\s*date\.timezone\s*=.*$", $"date.timezone = {tz}", RegexOptions.Multiline);
        ini = Regex.Replace(ini, @"^memory_limit\s*=.*$", "memory_limit = 512M", RegexOptions.Multiline);
        ini = Regex.Replace(ini, @"^upload_max_filesize\s*=.*$", "upload_max_filesize = 64M", RegexOptions.Multiline);
        ini = Regex.Replace(ini, @"^post_max_size\s*=.*$", "post_max_size = 64M", RegexOptions.Multiline);
        ServiceManager.NoteOwnWrite(Path.Combine(dir, "php.ini"));
        File.WriteAllText(Path.Combine(dir, "php.ini"), ini);
    }

    public static async Task SetActiveAsync(string branch)
    {
        var dir = Path.Combine(Paths.PhpRoot, branch);
        if (!File.Exists(Path.Combine(dir, "php.exe"))) throw new AppError("notInstalled", "PHP " + branch);
        await Junction.SetAsync(Paths.PhpCurrent, dir);
        EnvPath.EnsureMachine(Paths.PhpCurrent, front: true);
        Log.Ok($"PHP {branch} is now active ({Paths.PhpCurrent} → {dir})");
        await WireApacheAsync();
    }

    /// <summary>Points Apache's php module at the active PHP and restarts Apache when it's running.</summary>
    public static async Task WireApacheAsync()
    {
        var apache = ServiceManager.ApacheDir();
        var active = Active();
        if (apache == null || active == null) return;
        var conf = Path.Combine(apache, "conf", "httpd.conf");
        if (!File.Exists(conf)) return;
        var dir = Path.Combine(Paths.PhpRoot, active);
        var major = active.Split('.')[0];
        var dll = Path.Combine(dir, $"php{major}apache2_4.dll");
        if (!File.Exists(dll))
            Log.Warn($"PHP {active} is a non-thread-safe build, so Apache can't load it. Install the thread-safe build to use it with Apache.");
        File.WriteAllText(conf, ApplyPhp(File.ReadAllText(conf), Paths.PhpCurrent, major, File.Exists(dll)));
        if (ServiceManager.IsRunning("apache"))
        {
            try { await ServiceManager.RestartAsync("apache"); }
            catch (Exception ex) { Log.Error("Apache didn't restart with the new PHP", ex); }
        }
    }

    /// <summary>Removes any old PHP module lines from httpd.conf text and adds D7M's block for the given PHP folder.</summary>
    internal static string ApplyPhp(string text, string phpDir, string major, bool dllExists)
    {
        text = Regex.Replace(text, @"^[ \t]*#?[ \t]*(LoadModule\s+php\d*_module\s+.*|PHPIniDir\s+.*|AddHandler\s+application/x-httpd-php\s+\.php[ \t]*)\r?\n", "", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"^# D7M PHP\r?\n", "", RegexOptions.Multiline);
        if (!dllExists) return text;
        var module = major == "7" ? "php7_module" : "php_module";
        var fwd = phpDir.Replace('\\', '/');
        var block = $"# D7M PHP\r\nLoadModule {module} \"{fwd}/php{major}apache2_4.dll\"\r\nPHPIniDir \"{fwd}\"\r\nAddHandler application/x-httpd-php .php\r\n";
        text = text.TrimEnd() + "\r\n\r\n" + block;
        return Regex.Replace(text, @"(?m)^([ \t]*DirectoryIndex[ \t]+)(?!.*index\.php)(.*)$", "$1index.php $2");
    }

    // ---------- extensions of the active version ----------
    public static List<(string name, bool on)> Extensions()
    {
        var active = Active();
        var list = new List<(string, bool)>();
        if (active == null) return list;
        var ini = Path.Combine(Paths.PhpRoot, active, "php.ini");
        var ext = Path.Combine(Paths.PhpRoot, active, "ext");
        if (!File.Exists(ini)) return list;
        var text = File.ReadAllText(ini);
        foreach (var e in KnownExt)
        {
            if (!File.Exists(Path.Combine(ext, $"php_{e}.dll")) && !(e == "gd" && File.Exists(Path.Combine(ext, "php_gd2.dll")))) continue;
            var on = ExtLine(e).Matches(text).Any(m => !m.Groups["off"].Success);
            list.Add((e, on));
        }
        return list;
    }

    public static void SetExtension(string name, bool on)
    {
        var active = Active() ?? throw new AppError("phpNoActive");
        var ini = Path.Combine(Paths.PhpRoot, active, "php.ini");
        var text = File.ReadAllText(ini);
        var module = name == "gd" && V(active) < new Version(8, 0) ? "gd2" : name;
        text = SetIniExtension(text, name, on, V(active) < new Version(7, 2) ? $"php_{module}.dll" : module);
        ServiceManager.NoteOwnWrite(ini);
        File.WriteAllText(ini, text);
        ServiceManager.MarkPending("apache", $"ext|{name}|{(on ? "on" : "off")}");
        Log.Info($"PHP {active}: {name} {(on ? "enabled" : "disabled")}");
    }

    // One "extension=name" line, on or commented out. Spaces only ([ \t], not \s), so a match never runs into the next line.
    private static Regex ExtLine(string name) =>
        new($@"^[ \t]*(?<off>;[; \t]*)?extension[ \t]*=[ \t]*""?(php_)?{(name == "gd" ? "gd2?" : Regex.Escape(name))}(\.dll)?""?(?<note>[ \t]*(;[^\r\n]*)?)(?=\r?$)", RegexOptions.Multiline | RegexOptions.IgnoreCase);

    /// <summary>
    /// Turns an extension on or off in php.ini text and leaves at most one active line for it.
    /// php.ini also has "extension=mysqli" as an example in its comments, above the real line, so the last match is the one to use.
    /// </summary>
    internal static string SetIniExtension(string text, string name, bool on, string module, bool addIfMissing = true)
    {
        var rx = ExtLine(name);
        var lines = rx.Matches(text);
        var active = lines.Where(m => !m.Groups["off"].Success).ToList();
        if (lines.Count == 0)
            return on && addIfMissing ? text.TrimEnd() + "\r\n" + $"extension={module}\r\n" : text;
        var use = !on ? -1 : (active.LastOrDefault() ?? lines[^1]).Index;
        return rx.Replace(text, m =>
            m.Index == use ? $"extension={module}{m.Groups["note"].Value}"
            : m.Groups["off"].Success ? m.Value
            : ";" + m.Value);
    }

    /// <summary>Comments out repeated lines for the same extension: PHP warns "Module is already loaded" on every run.</summary>
    internal static string RemoveRepeatedExtensions(string text)
    {
        foreach (var e in KnownExt)
        {
            var active = ExtLine(e).Matches(text).Where(m => !m.Groups["off"].Success).ToList();
            foreach (var m in active.SkipLast(1).Reverse()) text = text.Insert(m.Index, ";");
        }
        return text;
    }

    /// <summary>D7M 1.0.2 and older turned mysqli on twice in every php.ini they wrote. Repairs the installed versions at startup.</summary>
    public static void RepairInis() => RepairInis(Paths.PhpRoot);

    internal static void RepairInis(string root)
    {
        if (!Directory.Exists(root)) return;
        foreach (var dir in Directory.GetDirectories(root))
        {
            var ini = Path.Combine(dir, "php.ini");
            // "current" is a link to one of the other folders.
            if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint) || !File.Exists(ini)) continue;
            try
            {
                var text = File.ReadAllText(ini);
                var next = RemoveRepeatedExtensions(text);
                if (next == text) continue;
                ServiceManager.NoteOwnWrite(ini);
                File.WriteAllText(ini, next);
                Log.Ok($"PHP {Path.GetFileName(dir)}: removed repeated extension lines from php.ini");
            }
            catch (Exception ex) { Log.Error($"Couldn't repair {ini}", ex); }
        }
    }
}
