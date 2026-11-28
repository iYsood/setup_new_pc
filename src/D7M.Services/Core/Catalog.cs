using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace D7M.Core;

public record Detected(bool Installed, string? Version = null, string? Path = null, string? Note = null);
public record Resolved(string Url, string FileName, string? Version, long? Size);

public class AppDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Icon { get; init; }
    public required string Kind { get; init; }     // EXE, MSI, ZIP, Bootstrapper, ODT
    public required string Source { get; init; }
    public double EstimateMb { get; init; }        // used when the server doesn't report a size
    public double InstallSeconds { get; init; } = 60;
    public bool Legacy { get; init; }
    public required Func<Detected> Detect { get; init; }
    public Func<CancellationToken, Task<Resolved>>? Resolve { get; init; }
    public required Func<InstallCtx, Task> Install { get; init; }
    public bool Custom { get; init; }
    /// <summary>Whether running the installer again upgrades the detected install in place.</summary>
    public Func<Detected, Resolved, bool>? CanUpdate { get; init; }
    public Func<string?>? Launch { get; init; }    // exe to open when installed
}

/// <summary>Everything an installer needs while it runs.</summary>
public class InstallCtx
{
    public required string AppId { get; init; }
    public required CancellationToken Ct { get; init; }
    public required JsonElement Options { get; init; }
    public required Action<string, double, string?, long, long, double> Report { get; init; } // phase, %, detail, got, total, speed
    public bool RebootNeeded { get; set; }

    public void Install(double p, string? detail) => Report("install", p, detail, 0, 0, 0);
    public void Pkg(double p, string? detail) => Report("pkg", p, detail, 0, 0, 0);

    public async Task<string> DownloadAsync(string url, string fileName, string? label = null)
    {
        var dir = Path.Combine(Paths.Downloads, AppId);
        var file = Path.Combine(dir, Regex.Replace(fileName, @"[^\w.\-+]", "_"));
        Log.Info($"Downloading {label ?? fileName} from {new Uri(url).Host}");
        await Downloader.DownloadAsync(url, file, (got, total, speed) =>
            Report("download", total > 0 ? got * 100.0 / total : 0, label ?? fileName, got, total, speed), Ct);
        return file;
    }

    public string? Opt(string name) => Options.ValueKind == JsonValueKind.Object && Options.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

public static class Runtimes
{
    public static bool VcRedistX64()
    {
        var v = Reg.Str(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X64", "Installed", RegistryView.Registry64)
             ?? Reg.Str(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64", "Installed", RegistryView.Registry32);
        return v == "1";
    }
    public static string? VcRedistVersion() =>
        Reg.Str(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X64", "Version", RegistryView.Registry64)?.TrimStart('v');

    /// <summary>Makes sure the latest Visual C++ 2015–2026 x64 runtime is present (Apache and PHP need it).</summary>
    public static async Task EnsureVcRedistAsync(InstallCtx ctx)
    {
        var have = VcRedistVersion();
        if (have != null && Version.TryParse(have, out var hv) && hv >= new Version(14, 44)) return;
        var file = await ctx.DownloadAsync("https://aka.ms/vc14/vc_redist.x64.exe", "vc_redist.x64.exe", "Visual C++ runtime");
        ctx.Install(2, "Visual C++ runtime");
        var code = await Proc.RunEstimatedAsync(file, "/install /quiet /norestart", 40, (p, _) => ctx.Install(p * 0.1, "Visual C++ runtime"));
        if (code is not (0 or 1638 or 3010)) Log.Warn($"Visual C++ runtime setup returned {code}");
        else Log.Ok("Visual C++ runtime is up to date");
    }
}

public static class GitHub
{
    public static async Task<(string tag, string url, long size, string name)> LatestAssetAsync(string repo, Func<string, bool> pick, CancellationToken ct, string? tag = null)
    {
        using var doc = await Net.GetJsonAsync($"https://api.github.com/repos/{repo}/releases/{(tag == null ? "latest" : "tags/" + tag)}", ct);
        var t = doc.RootElement.GetProperty("tag_name").GetString()!;
        foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            var n = a.GetProperty("name").GetString()!;
            if (pick(n)) return (t, a.GetProperty("browser_download_url").GetString()!, a.GetProperty("size").GetInt64(), n);
        }
        throw new Exception($"No matching download in {repo} {t}");
    }
}

public static class Catalog
{
    private static string Local(string rel) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), rel);
    private static string Pf(string rel) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), rel);
    private static string Pf86(string rel) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), rel);
    /// <summary>True when <paramref name="latest"/> is a higher version than <paramref name="have"/>.</summary>
    public static bool Newer(string? latest, string? have) => latest != null && have != null && V(latest) > V(have) && V(have) > new Version(0, 0);
    private static Version V(string? s) => Version.TryParse(Regex.Match(s ?? "", @"\d+(\.\d+){1,3}").Value, out var v) ? v : new Version(0, 0);

    private static string? SquirrelVersion(string root)
    {
        if (!Directory.Exists(root)) return null;
        return Directory.GetDirectories(root, "app-*").Select(d => Path.GetFileName(d)[4..]).OrderByDescending(V).FirstOrDefault();
    }

    private static async Task RunExe(InstallCtx ctx, string file, string args, double seconds, string name, params int[] okCodes)
    {
        ctx.Install(1, null);
        var code = await Proc.RunEstimatedAsync(file, args, seconds, (p, d) => ctx.Install(p, d), ct: ctx.Ct);
        if (code is 3010 or 1641) { ctx.RebootNeeded = true; return; }
        if (code != 0 && !okCodes.Contains(code)) throw new Exception($"{name} setup exited with code {code}");
    }

    public static readonly List<AppDef> Apps = new()
    {
        // ---------------------------------------------------------------- runtimes
        new AppDef
        {
            Id = "rt", Name = "All-in-One Runtimes", Icon = "ti-packages", Kind = "ZIP", Source = "github.com/BloopSmasher", EstimateMb = 760, InstallSeconds = 420,
            Detect = () =>
            {
                var vc = Runtimes.VcRedistX64();
                var dx = File.Exists(Path.Combine(Environment.SystemDirectory, "d3dx9_43.dll"));
                var net35 = Reg.Str(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5", "Install") == "1";
                return new Detected(vc && dx, vc ? "VC++ " + Runtimes.VcRedistVersion() : null, null,
                    $"vc={(vc ? 1 : 0)};dx={(dx ? 1 : 0)};net35={(net35 ? 1 : 0)}");
            },
            Resolve = async ct =>
            {
                var a = await GitHub.LatestAssetAsync("BloopSmasher/All-in-One-Runtime-Installer", n => n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase), ct);
                return new Resolved(a.url, a.name, a.tag.TrimStart('v'), a.size);
            },
            Install = async ctx =>
            {
                var r = await Find("rt").Resolve!(ctx.Ct);
                var zip = await ctx.DownloadAsync(r.Url, r.FileName, "All-in-One Runtimes");
                var dir = Path.Combine(Path.GetTempPath(), "D7M-runtimes");
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Zip.Extract(zip, dir, p => ctx.Install(p * 0.25, "Extracting"));
                // The package's main script asks questions and reboots the PC, so run its four parts directly.
                var steps = new[]
                {
                    ("Install All Visual C++ Redistributable Runtimes.bat", "Visual C++ 2005–2022", 150.0),
                    ("DirectX Runtime Offline Installer.bat", "DirectX June 2010", 60.0),
                    (".Net Installer.bat", ".NET SDK and Framework 3.5 / 4.8", 240.0),
                    ("Other-Runtime-Installer.bat", "OpenAL and XNA", 30.0),
                };
                for (int i = 0; i < steps.Length; i++)
                {
                    var (bat, label, secs) = steps[i];
                    var path = Directory.GetFiles(dir, bat, SearchOption.AllDirectories).FirstOrDefault();
                    if (path == null) { Log.Warn($"Runtimes package has no {bat}, skipping {label}"); continue; }
                    Log.Info($"Installing {label}");
                    var idx = i;
                    await Proc.RunEstimatedAsync("cmd.exe", $"/c \"\"{path}\"\"", secs,
                        (p, _) => ctx.Install(25 + (idx + p / 100) * 75 / steps.Length, label), Path.GetDirectoryName(path), ct: ctx.Ct);
                }
                try { Directory.Delete(dir, true); } catch { }
                if (!Runtimes.VcRedistX64()) throw new Exception("Visual C++ runtimes didn't install");
            },
        },

        // ---------------------------------------------------------------- python
        new AppDef
        {
            Id = "py", Name = "Python + pip", Icon = "ti-brand-python", Kind = "EXE", Source = "python.org", EstimateMb = 28, InstallSeconds = 70,
            CanUpdate = (d, r) => Newer(r.Version, d.Version),
            Detect = () =>
            {
                string? best = null, bestPath = null;
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    foreach (var key in Reg.SubKeys(hive, @"SOFTWARE\Python\PythonCore"))
                    {
                        var ip = Reg.Str(hive, $@"SOFTWARE\Python\PythonCore\{key}\InstallPath", "ExecutablePath")
                                 ?? (Reg.Str(hive, $@"SOFTWARE\Python\PythonCore\{key}\InstallPath", "") is string d ? Path.Combine(d, "python.exe") : null);
                        if (ip == null || !File.Exists(ip)) continue;
                        var ver = Reg.Str(hive, $@"SOFTWARE\Python\PythonCore\{key}", "Version") ?? Reg.FileVersion(ip) ?? key;
                        if (best == null || V(ver) > V(best)) { best = ver; bestPath = ip; }
                    }
                if (best == null && EnvPath.FindExe("python.exe") is string p) { best = Reg.FileVersion(p); bestPath = p; }
                return new Detected(bestPath != null, best, bestPath);
            },
            Resolve = async ct =>
            {
                using var doc = await Net.GetJsonAsync("https://www.python.org/api/v2/downloads/release/?is_published=true&pre_release=false", ct);
                var releases = doc.RootElement.EnumerateArray()
                    .Select(r => (name: r.GetProperty("name").GetString()!, uri: r.GetProperty("resource_uri").GetString()!))
                    .Where(r => r.name.StartsWith("Python 3."))
                    .OrderByDescending(r => V(r.name)).Take(4).ToList();
                foreach (var rel in releases)
                {
                    var id = Regex.Match(rel.uri, @"/release/(\d+)/").Groups[1].Value;
                    using var files = await Net.GetJsonAsync($"https://www.python.org/api/v2/downloads/release_file/?release={id}", ct);
                    foreach (var f in files.RootElement.EnumerateArray())
                    {
                        var url = f.GetProperty("url").GetString()!;
                        if (url.EndsWith("-amd64.exe"))
                            return new Resolved(url, Path.GetFileName(url), rel.name.Replace("Python ", ""), f.TryGetProperty("filesize", out var s) && s.TryGetInt64(out var sz) ? sz : null);
                    }
                }
                throw new Exception("python.org has no 64-bit Windows installer listed");
            },
            Install = async ctx =>
            {
                var r = await Find("py").Resolve!(ctx.Ct);
                var f = await ctx.DownloadAsync(r.Url, r.FileName, "Python " + r.Version);
                await RunExe(ctx, f, "/quiet InstallAllUsers=1 PrependPath=1 Include_pip=1 Include_launcher=1 Include_test=0", 70, "Python");
            },
            Launch = () => EnvPath.FindExe("python.exe") is string p ? Path.Combine(Path.GetDirectoryName(p)!, "Lib", "idlelib", "idle.pyw") is var i && File.Exists(i) ? i : null : null,
        },

        // ---------------------------------------------------------------- node
        new AppDef
        {
            Id = "node", Name = "Node.js + npm", Icon = "ti-brand-nodejs", Kind = "MSI", Source = "nodejs.org", EstimateMb = 32, InstallSeconds = 60,
            CanUpdate = (d, r) => Newer(r.Version, d.Version) && !(d.Path ?? "").Contains("nvm", StringComparison.OrdinalIgnoreCase),
            Detect = () =>
            {
                var p = EnvPath.FindExe("node.exe") ?? (Reg.Str(RegistryHive.LocalMachine, @"SOFTWARE\Node.js", "InstallPath") is string d ? Path.Combine(d, "node.exe") : null);
                return p != null && File.Exists(p) ? new Detected(true, Reg.FileVersion(p), p) : new Detected(false);
            },
            Resolve = async ct =>
            {
                using var doc = await Net.GetJsonAsync("https://nodejs.org/dist/index.json", ct);
                foreach (var r in doc.RootElement.EnumerateArray())
                {
                    if (r.GetProperty("lts").ValueKind == JsonValueKind.False) continue;
                    var v = r.GetProperty("version").GetString()!;
                    var url = $"https://nodejs.org/dist/{v}/node-{v}-x64.msi";
                    return new Resolved(url, Path.GetFileName(url), v.TrimStart('v') + " LTS", await Net.HeadSizeAsync(url, ct));
                }
                throw new Exception("No Node.js LTS release found");
            },
            Install = async ctx =>
            {
                var r = await Find("node").Resolve!(ctx.Ct);
                var f = await ctx.DownloadAsync(r.Url, r.FileName, "Node.js " + r.Version);
                var rc = await Msi.InstallAsync(f, "ADDLOCAL=ALL", (p, a) => ctx.Install(p, a));
                if (!Msi.Ok(rc)) throw new Exception("Node.js: " + Msi.Describe(rc));
                if (rc is 3010 or 1641) ctx.RebootNeeded = true;
            },
        },

        // ---------------------------------------------------------------- git
        new AppDef
        {
            Id = "git", Name = "Git", Icon = "ti-brand-git", Kind = "EXE", Source = "git-scm.com", EstimateMb = 66, InstallSeconds = 80,
            CanUpdate = (d, r) => Newer(r.Version, d.Version),
            Detect = () =>
            {
                var p = Reg.Str(RegistryHive.LocalMachine, @"SOFTWARE\GitForWindows", "InstallPath") is string d ? Path.Combine(d, "cmd", "git.exe") : EnvPath.FindExe("git.exe");
                if (p == null || !File.Exists(p)) return new Detected(false);
                return new Detected(true, Reg.Str(RegistryHive.LocalMachine, @"SOFTWARE\GitForWindows", "CurrentVersion") ?? Reg.FileVersion(p), p);
            },
            Resolve = async ct =>
            {
                var a = await GitHub.LatestAssetAsync("git-for-windows/git", n => Regex.IsMatch(n, @"^Git-[\d.]+-64-bit\.exe$"), ct);
                return new Resolved(a.url, a.name, Regex.Match(a.name, @"[\d.]+\d").Value, a.size);
            },
            Install = async ctx =>
            {
                var r = await Find("git").Resolve!(ctx.Ct);
                var f = await ctx.DownloadAsync(r.Url, r.FileName, "Git " + r.Version);
                await RunExe(ctx, f, "/VERYSILENT /NORESTART /NOCANCEL /SP- /SUPPRESSMSGBOXES /CLOSEAPPLICATIONS", 80, "Git");
            },
        },

        // ---------------------------------------------------------------- mariadb
        new AppDef
        {
            Id = "maria", Name = "MariaDB + HeidiSQL", Icon = "ti-database", Kind = "MSI", Source = "mariadb.org", EstimateMb = 80, InstallSeconds = 120,
            CanUpdate = (d, r) => Newer(r.Version, d.Version) && V(r.Version).Major == V(d.Version).Major && V(r.Version).Minor == V(d.Version).Minor,
            Detect = () =>
            {
                var e = Reg.Uninstalls().Where(u => Regex.IsMatch(u.Name, @"^MariaDB \d+", RegexOptions.IgnoreCase)).OrderByDescending(u => V(u.Version)).FirstOrDefault();
                if (e == null) return new Detected(false);
                return new Detected(true, e.Version, e.Location, Heidi() != null ? "heidi" : null);
            },
            Resolve = async ct =>
            {
                using var majors = await Net.GetJsonAsync("https://downloads.mariadb.org/rest-api/mariadb/", ct);
                var lts = majors.RootElement.GetProperty("major_releases").EnumerateArray()
                    .Where(m => m.GetProperty("release_status").GetString() == "Stable" && (m.GetProperty("release_support_type").GetString() ?? "").Contains("Long Term"))
                    .Select(m => m.GetProperty("release_id").GetString()!).OrderByDescending(V).First();
                using var latest = await Net.GetJsonAsync($"https://downloads.mariadb.org/rest-api/mariadb/{lts}/latest/", ct);
                foreach (var rel in latest.RootElement.GetProperty("releases").EnumerateObject())
                    foreach (var f in rel.Value.GetProperty("files").EnumerateArray())
                    {
                        var name = f.GetProperty("file_name").GetString()!;
                        if (!name.EndsWith("-winx64.msi")) continue;
                        var url = f.GetProperty("file_download_url").GetString()!.Replace("http://", "https://");
                        return new Resolved(url, name, rel.Name + " LTS", await Net.HeadSizeAsync(url, ct));
                    }
                throw new Exception("No MariaDB Windows installer found");
            },
            Install = async ctx =>
            {
                // Same-series upgrades keep the existing service, data and password.
                var upgrade = Find("maria").Detect().Installed;
                var pw = ctx.Opt("password");
                if (!upgrade && string.IsNullOrEmpty(pw)) throw new Exception("A root password is needed to install MariaDB");
                var port = ServiceManager.PortBusy(3306) ? 3307 : 3306;
                if (!upgrade && port != 3306) Log.Warn("Port 3306 is in use, so MariaDB will listen on 3307");
                var r = await Find("maria").Resolve!(ctx.Ct);
                var f = await ctx.DownloadAsync(r.Url, r.FileName, "MariaDB " + r.Version);
                var props = upgrade ? "ADDLOCAL=ALL" : $"SERVICENAME=MariaDB PORT={port} PASSWORD=\"{pw!.Replace("\"", "\"\"")}\" UTF8=1 ADDLOCAL=ALL";
                var rc = await Msi.InstallAsync(f, props, (p, a) => ctx.Install(p, a));
                if (!Msi.Ok(rc)) throw new Exception("MariaDB: " + Msi.Describe(rc));
                if (rc is 3010 or 1641) ctx.RebootNeeded = true;
                if (Heidi() == null)
                {
                    // Older MSIs don't ship HeidiSQL; get it from heidisql.com.
                    var html = await Net.GetStringAsync("https://www.heidisql.com/download.php", ctx.Ct);
                    var m = Regex.Match(html, @"/installers/HeidiSQL_[\d.]+_Setup\.exe");
                    if (m.Success)
                    {
                        var h = await ctx.DownloadAsync("https://www.heidisql.com" + m.Value, Path.GetFileName(m.Value), "HeidiSQL");
                        await Proc.RunEstimatedAsync(h, "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES", 30, (p, _) => ctx.Install(95 + p / 20, "HeidiSQL"));
                    }
                }
            },
            Launch = () => Heidi(),
        },

        // ---------------------------------------------------------------- apache
        new AppDef
        {
            Id = "apache", Name = "Apache Lounge", Icon = "ti-feather", Kind = "ZIP", Source = "apachelounge.com", EstimateMb = 12, InstallSeconds = 20,
            CanUpdate = (d, r) => Newer(r.Version, d.Version),
            Detect = () =>
            {
                var d = ServiceManager.ApacheDir();
                if (d == null) return new Detected(false);
                var exe = Path.Combine(d, "bin", "httpd.exe");
                return new Detected(File.Exists(exe), Reg.FileVersion(exe), d);
            },
            Resolve = async ct =>
            {
                var html = await Net.GetStringAsync("https://www.apachelounge.com/download/", ct);
                var best = Regex.Matches(html, @"/download/VS(\d+)/binaries/httpd-([\d.]+)-(\d+)-[Ww]in64-VS\d+\.zip")
                    .OrderByDescending(m => int.Parse(m.Groups[1].Value)).ThenByDescending(m => V(m.Groups[2].Value)).ThenByDescending(m => m.Groups[3].Value)
                    .FirstOrDefault() ?? throw new Exception("Apache Lounge download page changed, no Win64 zip found");
                var url = "https://www.apachelounge.com" + best.Value;
                return new Resolved(url, Path.GetFileName(url), best.Groups[2].Value, await Net.HeadSizeAsync(url, ct));
            },
            Install = async ctx =>
            {
                var r = await Find("apache").Resolve!(ctx.Ct);
                var zip = await ctx.DownloadAsync(r.Url, r.FileName, "Apache " + r.Version);
                await Runtimes.EnsureVcRedistAsync(ctx);
                var tmp = Path.Combine(Path.GetTempPath(), "D7M-apache");
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                Zip.Extract(zip, tmp, p => ctx.Install(10 + p * 0.5, "Extracting"));
                var src = Directory.GetDirectories(tmp, "Apache24", SearchOption.AllDirectories).FirstOrDefault() ?? throw new Exception("Zip has no Apache24 folder");
                var upgrade = File.Exists(Path.Combine(Paths.ApacheRoot, "bin", "httpd.exe"));
                if (upgrade)
                {
                    // Update in place: swap the program folders, keep conf, htdocs, logs and cgi-bin.
                    var wasRunning = ServiceManager.IsRunning("apache");
                    if (wasRunning) await ServiceManager.StopAsync("apache");
                    var keep = new[] { "conf", "htdocs", "logs", "cgi-bin" };
                    var bak = Paths.ApacheRoot + ".bin-bak";
                    if (Directory.Exists(bak)) Directory.Delete(bak, true);
                    Directory.CreateDirectory(bak);
                    foreach (var d in Directory.GetDirectories(src))
                    {
                        var name = Path.GetFileName(d);
                        if (keep.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                        var target = Path.Combine(Paths.ApacheRoot, name);
                        if (Directory.Exists(target)) Directory.Move(target, Path.Combine(bak, name));
                        Directory.Move(d, target);
                    }
                    try { Directory.Delete(tmp, true); } catch { }
                    var (okTest, testOut) = await ServiceManager.TestApacheConfig();
                    if (!okTest)
                    {
                        // Roll back to the previous binaries.
                        foreach (var d in Directory.GetDirectories(bak))
                        {
                            var target = Path.Combine(Paths.ApacheRoot, Path.GetFileName(d));
                            if (Directory.Exists(target)) Directory.Delete(target, true);
                            Directory.Move(d, target);
                        }
                        if (wasRunning) await ServiceManager.StartAsync("apache");
                        throw new Exception("The new Apache didn't accept your config, so the old version was restored: " + testOut);
                    }
                    try { Directory.Delete(bak, true); } catch { }
                    Log.Ok($"Apache updated to {r.Version}; your config, htdocs and logs were kept");
                    if (wasRunning) { ctx.Install(92, "Starting Apache"); await ServiceManager.StartAsync("apache"); }
                    ctx.Install(100, null);
                    return;
                }
                if (Directory.Exists(Paths.ApacheRoot))
                {
                    var bak = Paths.ApacheRoot + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    Directory.Move(Paths.ApacheRoot, bak);
                    Log.Warn($"An incomplete {Paths.ApacheRoot} was moved to {bak}");
                }
                Directory.Move(src, Paths.ApacheRoot);
                try { Directory.Delete(tmp, true); } catch { }
                ctx.Install(70, "Configuring");
                var port = ServiceManager.PortBusy(80) ? 8080 : 80;
                if (port != 80) Log.Warn($"Port 80 is used by {ServiceManager.PortOwner(80)}, so Apache will listen on 8080");
                ConfigureApache(port);
                ctx.Install(80, "Registering the Apache2.4 service");
                var bin = Path.Combine(Paths.ApacheRoot, "bin");
                var (code, output) = await Shell.RunAsync(Path.Combine(bin, "httpd.exe"), "-k install -n \"Apache2.4\"", bin);
                if (code != 0 && !output.Contains("already", StringComparison.OrdinalIgnoreCase)) throw new Exception("Apache service install failed: " + output.Trim());
                await ServiceManager.SetAutoStartAsync("apache", true);
                await PhpManager.WireApacheAsync();
                ctx.Install(92, "Starting Apache");
                await ServiceManager.StartAsync("apache");
                ctx.Install(100, null);
            },
            Launch = () => null,
        },

        // ---------------------------------------------------------------- php (versions chosen in the UI)
        new AppDef
        {
            Id = "php", Name = "PHP", Icon = "ti-brand-php", Kind = "ZIP", Source = "windows.php.net", EstimateMb = 32, InstallSeconds = 15,
            Detect = () =>
            {
                var inst = PhpManager.Installed();
                return new Detected(inst.Count > 0, inst.Count > 0 ? string.Join(" · ", inst.Select(i => i.Version)) : null, Paths.PhpRoot);
            },
            Install = async ctx =>
            {
                var picks = new List<PhpPick>();
                if (ctx.Options.ValueKind == JsonValueKind.Object && ctx.Options.TryGetProperty("picks", out var arr))
                    foreach (var p in arr.EnumerateArray())
                        picks.Add(new PhpPick(p.GetProperty("branch").GetString()!, p.GetProperty("version").GetString()!,
                            p.GetProperty("ts").GetBoolean(), p.GetProperty("arch").GetString()!));
                if (picks.Count == 0)
                {
                    // "Install all" without choosing: newest two supported branches.
                    var br = (await PhpManager.BranchesAsync(ctx.Ct)).Where(b => b.Status != "eol").Take(2);
                    picks.AddRange(br.Select(b => new PhpPick(b.Branch, b.Patches[0], true, "x64")));
                }
                await PhpManager.InstallAsync(picks, ctx.Opt("active"), ctx);
            },
        },

        // ---------------------------------------------------------------- composer
        new AppDef
        {
            Id = "composer", Name = "Composer", Icon = "ti-music", Kind = "PHAR", Source = "getcomposer.org", EstimateMb = 3, InstallSeconds = 5,
            CanUpdate = (d, r) => Newer(r.Version, d.Version),
            Detect = DevTools.DetectComposer,
            Resolve = DevTools.ResolveComposerAsync,
            Install = DevTools.InstallComposerAsync,
        },

        // ---------------------------------------------------------------- phpmyadmin
        new AppDef
        {
            Id = "pma", Name = "phpMyAdmin", Icon = "ti-table", Kind = "ZIP", Source = "phpmyadmin.net", EstimateMb = 15, InstallSeconds = 15,
            CanUpdate = (d, r) => Newer(r.Version, d.Version),
            Detect = DevTools.DetectPma,
            Resolve = DevTools.ResolvePmaAsync,
            Install = DevTools.InstallPmaAsync,
        },

        // ---------------------------------------------------------------- discord
        new AppDef
        {
            Id = "discord", Name = "Discord", Icon = "ti-brand-discord", Kind = "EXE", Source = "discord.com", EstimateMb = 110, InstallSeconds = 60,
            Detect = () =>
            {
                var root = Local("Discord");
                var v = SquirrelVersion(root);
                return new Detected(v != null, v, root);
            },
            Resolve = async ct =>
            {
                const string api = "https://discord.com/api/downloads/distributions/app/installers/latest?channel=stable&platform=win&arch=x64";
                using var req = new HttpRequestMessage(HttpMethod.Head, api);
                using var res = await Net.Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                var final = res.RequestMessage?.RequestUri?.ToString() ?? api;
                return new Resolved(final, "DiscordSetup.exe", Regex.Match(final, @"/(\d+\.\d+\.\d+)/").Groups[1].Value, res.Content.Headers.ContentLength);
            },
            Install = async ctx =>
            {
                var r = await Find("discord").Resolve!(ctx.Ct);
                var f = await ctx.DownloadAsync(r.Url, r.FileName, "Discord");
                await RunExe(ctx, f, "-s", 60, "Discord");
            },
            Launch = () => File.Exists(Local(@"Discord\Update.exe")) ? Local(@"Discord\Update.exe") + "|--processStart Discord.exe" : null,
        },

        // ---------------------------------------------------------------- atom
        new AppDef
        {
            Id = "atom", Name = "Atom", Icon = "ti-atom", Kind = "EXE", Source = "github.com/atom", EstimateMb = 195, InstallSeconds = 60, Legacy = true,
            Detect = () =>
            {
                var root = Local("atom");
                var v = SquirrelVersion(root);
                return new Detected(v != null, v, root);
            },
            Resolve = async ct =>
            {
                var a = await GitHub.LatestAssetAsync("atom/atom", n => n == "AtomSetup-x64.exe", ct, "v1.60.0");
                return new Resolved(a.url, a.name, "1.60.0", a.size);
            },
            Install = async ctx =>
            {
                var r = await Find("atom").Resolve!(ctx.Ct);
                var f = await ctx.DownloadAsync(r.Url, r.FileName, "Atom 1.60.0");
                await RunExe(ctx, f, "--silent", 60, "Atom");
                await EditorPackages.InstallAsync("atom", ctx);
            },
            Launch = () => File.Exists(Local(@"atom\atom.exe")) ? Local(@"atom\atom.exe") : null,
        },

        // ---------------------------------------------------------------- pulsar
        new AppDef
        {
            Id = "pulsar", Name = "Pulsar", Icon = "ti-atom-2", Kind = "EXE", Source = "github.com/pulsar-edit", EstimateMb = 210, InstallSeconds = 70,
            CanUpdate = (d, r) => Newer(r.Version, d.Version),
            Detect = () =>
            {
                var exe = EditorPackages.PulsarExe();
                return exe != null ? new Detected(true, Reg.FileVersion(exe), Path.GetDirectoryName(exe)) : new Detected(false);
            },
            Resolve = async ct =>
            {
                var a = await GitHub.LatestAssetAsync("pulsar-edit/pulsar", n => Regex.IsMatch(n, @"Setup.*\.exe$", RegexOptions.IgnoreCase) && !n.Contains("blockmap"), ct);
                return new Resolved(a.url, a.name, a.tag.TrimStart('v'), a.size);
            },
            Install = async ctx =>
            {
                var r = await Find("pulsar").Resolve!(ctx.Ct);
                var f = await ctx.DownloadAsync(r.Url, r.FileName, "Pulsar " + r.Version);
                await RunExe(ctx, f, "/S", 70, "Pulsar");
                await EditorPackages.InstallAsync("pulsar", ctx);
            },
            Launch = () => EditorPackages.PulsarExe(),
        },

        // ---------------------------------------------------------------- visual studio
        new AppDef
        {
            Id = "vs", Name = "Visual Studio Community", Icon = "ti-brand-visual-studio", Kind = "Bootstrapper", Source = "visualstudio.microsoft.com", EstimateMb = 7800, InstallSeconds = 1500,
            Detect = () =>
            {
                var vswhere = Pf86(@"Microsoft Visual Studio\Installer\vswhere.exe");
                if (!File.Exists(vswhere)) return new Detected(false);
                try
                {
                    var psi = new ProcessStartInfo(vswhere, "-all -products * -format json -utf8") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                    using var p = Process.Start(psi)!;
                    var json = p.StandardOutput.ReadToEnd(); p.WaitForExit(8000);
                    using var doc = JsonDocument.Parse(json);
                    var first = doc.RootElement.EnumerateArray().FirstOrDefault(e => e.GetProperty("productId").GetString()!.Contains("VisualStudio.Product"));
                    if (first.ValueKind == JsonValueKind.Undefined) return new Detected(false);
                    var ver = first.TryGetProperty("catalog", out var c) && c.TryGetProperty("productDisplayVersion", out var dv) ? dv.GetString() : first.GetProperty("installationVersion").GetString();
                    return new Detected(true, first.GetProperty("displayName").GetString() + " " + ver, first.GetProperty("productPath").GetString());
                }
                catch { return new Detected(false); }
            },
            Resolve = async ct => new Resolved("https://aka.ms/vs/stable/vs_community.exe", "vs_community.exe", "Latest", await Net.HeadSizeAsync("https://aka.ms/vs/stable/vs_community.exe", ct)),
            Install = async ctx =>
            {
                var f = await ctx.DownloadAsync("https://aka.ms/vs/stable/vs_community.exe", "vs_community.exe", "Visual Studio installer");
                var map = new Dictionary<string, string>
                {
                    ["net"] = "Microsoft.VisualStudio.Workload.ManagedDesktop", ["cpp"] = "Microsoft.VisualStudio.Workload.NativeDesktop",
                    ["web"] = "Microsoft.VisualStudio.Workload.NetWeb", ["game"] = "Microsoft.VisualStudio.Workload.NativeGame",
                    ["unity"] = "Microsoft.VisualStudio.Workload.ManagedGame", ["data"] = "Microsoft.VisualStudio.Workload.Python",
                };
                var adds = string.Join(' ', Settings.Current.VsWorkloads.Where(map.ContainsKey).Select(w => "--add " + map[w]));
                Log.Info("Visual Studio workloads: " + string.Join(", ", Settings.Current.VsWorkloads));
                // --passive shows Microsoft's own progress window; D7M estimates alongside it.
                await RunExe(ctx, f, $"{adds} --includeRecommended --passive --wait --norestart", 1500, "Visual Studio", 3010);
            },
        },

        // ---------------------------------------------------------------- steam
        new AppDef
        {
            Id = "steam", Name = "Steam", Icon = "ti-brand-steam", Kind = "EXE", Source = "steampowered.com", EstimateMb = 3, InstallSeconds = 25,
            Detect = () =>
            {
                var exe = Reg.Str(RegistryHive.CurrentUser, @"Software\Valve\Steam", "SteamExe")?.Replace('/', '\\');
                if (exe == null && Reg.Str(RegistryHive.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath", RegistryView.Registry32) is string d) exe = Path.Combine(d, "steam.exe");
                // steam.exe's file version is a placeholder (01.00.00.02), so don't show it.
                return exe != null && File.Exists(exe) ? new Detected(true, null, exe) : new Detected(false);
            },
            Resolve = async ct => new Resolved("https://cdn.akamai.steamstatic.com/client/installer/SteamSetup.exe", "SteamSetup.exe", "Latest",
                await Net.HeadSizeAsync("https://cdn.akamai.steamstatic.com/client/installer/SteamSetup.exe", ct)),
            Install = async ctx =>
            {
                var f = await ctx.DownloadAsync("https://cdn.akamai.steamstatic.com/client/installer/SteamSetup.exe", "SteamSetup.exe", "Steam");
                await RunExe(ctx, f, "/S", 25, "Steam");
            },
        },

        // ---------------------------------------------------------------- office
        new AppDef
        {
            Id = "office", Name = "Microsoft 365 Apps", Icon = "ti-brand-office", Kind = "ODT", Source = "microsoft.com", EstimateMb = 3400, InstallSeconds = 1100,
            Detect = () =>
            {
                var ids = Reg.Str(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Office\ClickToRun\Configuration", "ProductReleaseIds");
                if (string.IsNullOrEmpty(ids)) return new Detected(false);
                return new Detected(true, Reg.Str(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Office\ClickToRun\Configuration", "VersionToReport"), null, ids);
            },
            Resolve = async ct => new Resolved("https://officecdn.microsoft.com/pr/wsus/setup.exe", "setup.exe", "Current channel",
                await Net.HeadSizeAsync("https://officecdn.microsoft.com/pr/wsus/setup.exe", ct)),
            Install = async ctx =>
            {
                var f = await ctx.DownloadAsync("https://officecdn.microsoft.com/pr/wsus/setup.exe", "setup.exe", "Office Deployment Tool");
                var langs = string.Join("", Settings.Current.OfficeLangs.Select(l => $"<Language ID=\"{l}\" />"));
                var xml = $"""
                <Configuration>
                  <Add OfficeClientEdition="64" Channel="Current">
                    <Product ID="O365ProPlusRetail">{langs}<ExcludeApp ID="Groove" /><ExcludeApp ID="Lync" /></Product>
                  </Add>
                  <Updates Enabled="TRUE" />
                  <Display Level="None" AcceptEULA="TRUE" />
                  <Property Name="AUTOACTIVATE" Value="0" />
                </Configuration>
                """;
                var cfg = Path.Combine(Path.GetDirectoryName(f)!, "d7m-office.xml");
                File.WriteAllText(cfg, xml);
                await RunExe(ctx, f, $"/configure \"{cfg}\"", 1100, "Office");
            },
        },
    };

    public static IEnumerable<AppDef> All() => Apps.Concat(Settings.Current.CustomApps.Select(Winget.ToAppDef));
    public static AppDef Find(string id) => All().First(a => a.Id == id);

    public static string? Heidi()
    {
        var candidates = new[]
        {
            Pf86(@"Common Files\MariaDBShared\HeidiSQL\heidisql.exe"),
            Pf(@"Common Files\MariaDBShared\HeidiSQL\heidisql.exe"),
            Pf(@"HeidiSQL\heidisql.exe"),
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    internal static void ConfigureApache(int port, string root = Paths.ApacheRoot)
    {
        var conf = Path.Combine(root, "conf", "httpd.conf");
        var t = File.ReadAllText(conf);
        t = Regex.Replace(t, @"(?m)^Listen[ \t]+80[ \t]*(?=\r?$)", $"Listen {port}");
        t = Regex.Replace(t, @"(?m)^#?[ \t]*ServerName[ \t]+\S+:\d+[ \t]*(?=\r?$)", $"ServerName localhost:{port}");
        t = Regex.Replace(t, @"(?m)^#\s*(LoadModule\s+rewrite_module\s+.*)$", "$1");
        t = Regex.Replace(t, @"(?m)^#\s*(Include\s+conf/extra/httpd-vhosts\.conf)\s*$", "$1");
        // AllowOverride All for htdocs so .htaccess works (Laravel, WordPress…).
        t = Regex.Replace(t, @"(<Directory\s+""\$\{SRVROOT\}/htdocs"">[\s\S]*?)AllowOverride\s+None", "$1AllowOverride All");
        File.WriteAllText(conf, t);
        var vhosts = Path.Combine(root, "conf", "extra", "httpd-vhosts.conf");
        File.WriteAllText(vhosts, $$"""
        # Virtual hosts · managed by D7M Services
        # Add a site: copy the block below, change ServerName and DocumentRoot,
        # then add "127.0.0.1 myapp.test" to C:\Windows\System32\drivers\etc\hosts.

        <VirtualHost *:{{port}}>
            ServerName localhost
            DocumentRoot "${SRVROOT}/htdocs"
        </VirtualHost>
        """.Replace("\n", "\r\n"));
        Log.Ok($"Apache configured: ServerName localhost:{port}, mod_rewrite on, .htaccess allowed");
    }
}
