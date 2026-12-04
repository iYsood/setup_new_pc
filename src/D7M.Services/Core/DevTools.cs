using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace D7M.Core;

/// <summary>Composer and phpMyAdmin, which sit on top of PHP and Apache.</summary>
public static class DevTools
{
    public const string ComposerDir = @"C:\composer";
    public const string PmaDir = @"C:\phpmyadmin";

    private static Version V(string? s) => Version.TryParse(Regex.Match(s ?? "", @"\d+(\.\d+){1,3}").Value, out var v) ? v : new Version(0, 0);

    /// <summary>php.exe that Composer should use: D7M's active PHP first, then any PHP on PATH.</summary>
    public static string? Php()
    {
        var ours = Path.Combine(Paths.PhpCurrent, "php.exe");
        return File.Exists(ours) ? ours : EnvPath.FindExe("php.exe");
    }

    // ---------- Composer ----------
    public static Detected DetectComposer()
    {
        var phar = Path.Combine(ComposerDir, "composer.phar");
        if (File.Exists(phar))
        {
            var vf = Path.Combine(ComposerDir, "version.d7m");
            return new Detected(true, File.Exists(vf) ? File.ReadAllText(vf).Trim() : null, ComposerDir);
        }
        var other = EnvPath.FindExe("composer.bat") ?? EnvPath.FindExe("composer.exe");
        return other != null ? new Detected(true, null, Path.GetDirectoryName(other)) : new Detected(false);
    }

    public static async Task<Resolved> ResolveComposerAsync(CancellationToken ct)
    {
        using var doc = await Net.GetJsonAsync("https://getcomposer.org/versions", ct);
        var php = Php();
        var phpVer = php != null ? V(Reg.FileVersion(php)) : new Version(8, 0);
        // Composer 2.3+ needs PHP 7.2.5; older PHP gets the 2.2 LTS line.
        var channel = phpVer < new Version(7, 2, 5) ? "2.2" : "stable";
        var e = doc.RootElement.GetProperty(channel)[0];
        var path = e.GetProperty("path").GetString()!;
        return new Resolved("https://getcomposer.org" + path, "composer.phar", e.GetProperty("version").GetString(), null);
    }

    public static async Task InstallComposerAsync(InstallCtx ctx)
    {
        var php = Php() ?? throw new Exception("Install PHP first; Composer runs on it.");
        var r = await ResolveComposerAsync(ctx.Ct);
        var f = await ctx.DownloadAsync(r.Url, "composer.phar", "Composer " + r.Version);
        ctx.Install(40, "C:\\composer");
        Directory.CreateDirectory(ComposerDir);
        File.Copy(f, Path.Combine(ComposerDir, "composer.phar"), true);
        File.WriteAllText(Path.Combine(ComposerDir, "composer.bat"), "@php \"%~dp0composer.phar\" %*\r\n");
        EnvPath.EnsureMachine(ComposerDir, front: false);
        ctx.Install(70, "composer --version");
        var (code, output) = await Shell.RunAsync(php, $"\"{Path.Combine(ComposerDir, "composer.phar")}\" --version --no-ansi", ComposerDir, ctx.Ct, 60_000);
        if (code != 0) throw new Exception("Composer didn't run: " + output.Trim().Split('\n').Last());
        var ver = Regex.Match(output, @"Composer (?:version )?(\d+\.\d+\.\d+)").Groups[1].Value;
        File.WriteAllText(Path.Combine(ComposerDir, "version.d7m"), string.IsNullOrEmpty(ver) ? r.Version ?? "" : ver);
        Log.Ok($"Composer {ver} ready (uses {php})");
        ctx.Install(100, null);
    }

    // ---------- phpMyAdmin ----------
    public static Detected DetectPma()
    {
        if (!File.Exists(Path.Combine(PmaDir, "index.php"))) return new Detected(false);
        var rel = Directory.GetFiles(PmaDir, "RELEASE-DATE-*").FirstOrDefault();
        return new Detected(true, rel != null ? Path.GetFileName(rel)["RELEASE-DATE-".Length..] : null, PmaDir);
    }

    public static async Task<Resolved> ResolvePmaAsync(CancellationToken ct)
    {
        using var doc = await Net.GetJsonAsync("https://www.phpmyadmin.net/home_page/version.json", ct);
        var v = doc.RootElement.GetProperty("version").GetString()!;
        var url = $"https://files.phpmyadmin.net/phpMyAdmin/{v}/phpMyAdmin-{v}-all-languages.zip";
        return new Resolved(url, Path.GetFileName(url), v, await Net.HeadSizeAsync(url, ct));
    }

    public static async Task InstallPmaAsync(InstallCtx ctx)
    {
        var apache = ServiceManager.ApacheDir() ?? throw new Exception("Install Apache first; phpMyAdmin runs on it.");
        var r = await ResolvePmaAsync(ctx.Ct);
        var zip = await ctx.DownloadAsync(r.Url, r.FileName, "phpMyAdmin " + r.Version);
        var tmp = Path.Combine(Path.GetTempPath(), "D7M-pma");
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        Zip.Extract(zip, tmp, p => ctx.Install(p * 0.6, "Extracting"));
        var src = Directory.GetDirectories(tmp).First();
        var cfg = Path.Combine(PmaDir, "config.inc.php");
        string? keepCfg = File.Exists(cfg) ? File.ReadAllText(cfg) : null;
        if (Directory.Exists(PmaDir)) Directory.Delete(PmaDir, true);
        Directory.Move(src, PmaDir);
        try { Directory.Delete(tmp, true); } catch { }
        Directory.CreateDirectory(Path.Combine(PmaDir, "tmp"));
        File.WriteAllText(cfg, keepCfg ?? $$"""
            <?php
            // phpMyAdmin · written by D7M Services
            $cfg['blowfish_secret'] = '{{Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant()}}';
            $i = 1;
            $cfg['Servers'][$i]['auth_type'] = 'cookie';
            $cfg['Servers'][$i]['host'] = '127.0.0.1';
            $cfg['Servers'][$i]['port'] = '{{ServiceManager.MariaPort()}}';
            $cfg['Servers'][$i]['compress'] = false;
            $cfg['Servers'][$i]['AllowNoPassword'] = false;
            $cfg['TempDir'] = __DIR__ . '/tmp';
            $cfg['SendErrorReports'] = 'never';
            """.Replace("\n", "\r\n"));

        ctx.Install(75, "Apache alias /phpmyadmin");
        var fwd = PmaDir.Replace('\\', '/');
        var include = Path.Combine(apache, "conf", "extra", "d7m-phpmyadmin.conf");
        File.WriteAllText(include, $"# phpMyAdmin · managed by D7M Services\r\nAlias /phpmyadmin \"{fwd}\"\r\n<Directory \"{fwd}\">\r\n    Options FollowSymLinks\r\n    AllowOverride All\r\n    Require local\r\n</Directory>\r\n");
        EnsureInclude(apache, "conf/extra/d7m-phpmyadmin.conf");
        await ReloadApacheAsync();
        var phpVer = Php() is string php ? V(Reg.FileVersion(php)) : null;
        if (phpVer != null && phpVer >= new Version(8, 4))
            Log.Warn($"phpMyAdmin {r.Version} officially supports PHP up to 8.3. With PHP {phpVer.Major}.{phpVer.Minor} it works but may show deprecation notices.");
        Log.Ok($"phpMyAdmin {r.Version} ready at http://localhost/phpmyadmin");
        ctx.Install(100, null);
    }

    /// <summary>Adds an Include line to httpd.conf once.</summary>
    public static void EnsureInclude(string apacheDir, string rel)
    {
        var conf = Path.Combine(apacheDir, "conf", "httpd.conf");
        var text = File.ReadAllText(conf);
        if (Regex.IsMatch(text, $@"(?m)^\s*Include(Optional)?\s+""?{Regex.Escape(rel)}""?\s*$")) return;
        ServiceManager.NoteOwnWrite(conf);
        File.WriteAllText(conf, text.TrimEnd() + $"\r\n\r\n# D7M\r\nInclude {rel}\r\n");
    }

    /// <summary>Tests the config and restarts Apache when it's running. Throws with httpd -t output on errors.</summary>
    public static async Task ReloadApacheAsync()
    {
        var (ok, output) = await ServiceManager.TestApacheConfig();
        if (!ok) throw new Exception("Apache config test failed: " + output);
        if (ServiceManager.IsRunning("apache")) await ServiceManager.RestartAsync("apache");
    }
}
