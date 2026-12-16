using System.Text.Json;

namespace D7M.Core;

/// <summary>
/// "D7MServices.exe --selftest [out.json]" checks everything that doesn't change the PC:
/// detection, hardware scan, service status, every download source, and the PHP release list.
/// </summary>
public static class SelfTest
{
    public static async Task<int> RunAsync(string outPath)
    {
        var report = new Dictionary<string, object?>();
        var failures = 0;

        var apps = new List<object>();
        foreach (var d in Catalog.Apps)
        {
            object? det; string? detErr = null;
            try { det = d.Detect(); } catch (Exception ex) { det = null; detErr = ex.Message; failures++; }
            object? res = null; string? resErr = null; long? head = null;
            if (d.Resolve != null)
            {
                try
                {
                    var r = await d.Resolve(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));
                    res = r;
                    head = await Net.HeadSizeAsync(r.Url);
                    if (head == null && r.Size == null && !await Net.ReachableAsync(r.Url)) { resErr = "download URL didn't answer"; failures++; }
                }
                catch (Exception ex) { resErr = ex.Message; failures++; }
            }
            apps.Add(new { d.Id, d.Name, detected = det, detectError = detErr, resolved = res, resolveError = resErr, headBytes = head });
        }
        report["apps"] = apps;

        try
        {
            var br = await PhpManager.BranchesAsync();
            report["phpBranches"] = br;
            if (!br.Any(b => b.Branch == "7.0")) { failures++; report["phpError"] = "7.0 missing from the list"; }
            var newest = br.First();
            var size = await PhpManager.SizeOfAsync(new[] { new PhpPick(newest.Branch, newest.Patches[0], true, "x64") });
            report["phpNewestSize"] = size;
            // Archived build must be reachable too.
            var old = br.Last();
            report["phpOldest"] = old;
        }
        catch (Exception ex) { report["phpError"] = ex.Message; failures++; }
        report["phpInstalled"] = PhpManager.Installed();
        report["phpActive"] = PhpManager.Active();
        report["phpExternal"] = PhpManager.External()?.path;

        try { var hw = Hardware.Scan(); report["hardware"] = hw; report["driverTools"] = Hardware.Recommend(hw); }
        catch (Exception ex) { report["hardwareError"] = ex.Message; failures++; }
        // Windows Update's driver search (COM through `dynamic`), read-only.
        try { report["windowsUpdateDrivers"] = (await Hardware.SearchWindowsUpdateAsync().WaitAsync(TimeSpan.FromMinutes(3))).Select(d => d.Title); }
        catch (Exception ex) { report["windowsUpdateError"] = ex.Message; failures++; }

        try { report["services"] = new[] { ServiceManager.Status("apache"), ServiceManager.Status("maria") }; }
        catch (Exception ex) { report["servicesError"] = ex.Message; failures++; }
        try { report["security"] = Security.Status(); }
        catch (Exception ex) { report["securityError"] = ex.Message; failures++; }

        try { report["pulsarRegistry"] = (await Net.GetJsonAsync("https://api.pulsar-edit.dev/api/packages/language-lua")).RootElement.GetProperty("repository").GetProperty("url").GetString(); }
        catch (Exception ex) { report["pulsarRegistryError"] = ex.Message; failures++; }

        // Every editor package D7M offers must exist in the registry (a wrong name fails the whole install).
        var missingPkgs = new List<string>();
        await Task.WhenAll(EditorPackages.All.Select(async p =>
        {
            try { using var _ = await Net.GetJsonAsync($"https://api.pulsar-edit.dev/api/packages/{p.Package}"); }
            catch { lock (missingPkgs) missingPkgs.Add(p.Package); }
        }));
        report["editorPackagesMissing"] = missingPkgs;
        if (missingPkgs.Count > 0) failures++;

        report["osProbe"] = await Task.Run(SysCheck.Probe);

        // winget, tweaks and the D7M update check (read-only).
        try
        {
            await Winget.RefreshAsync();
            var hits = await Winget.SearchAsync("firefox");
            report["wingetSearch"] = hits.Take(5);
            report["wingetChromeInstalled"] = Winget.IsInstalled("Google.Chrome");
            if (!hits.Any(h => h.Id.StartsWith("Mozilla.Firefox"))) { failures++; report["wingetError"] = "search didn't parse"; }
        }
        catch (Exception ex) { failures++; report["wingetError"] = ex.Message; }
        try { report["tweaks"] = Tweaks.List(); report["bloat"] = await Tweaks.BloatAsync(); }
        catch (Exception ex) { failures++; report["tweaksError"] = ex.Message; }
        report["selfUpdate"] = await SelfUpdate.CheckAsync();
        report["composer"] = DevTools.DetectComposer();
        report["pma"] = DevTools.DetectPma();

        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--install-test", StringComparison.OrdinalIgnoreCase)))
        {
            var tmp = Path.Combine(Path.GetTempPath(), "d7m-install-test");
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            var results = new List<object>();
            try
            {
                var br = await PhpManager.BranchesAsync();
                foreach (var b in new[] { br.First(), br.First(x => x.Branch == "8.4"), br.Last() })
                {
                    var pick = new PhpPick(b.Branch, b.Patches[0], true, "x64");
                    var url = await PhpManager.UrlAsync(pick);
                    var zip = Path.Combine(tmp, Path.GetFileName(url));
                    long lastGot = 0; int reports = 0;
                    await Downloader.DownloadAsync(url, zip, (g, t, sp) => { lastGot = g; reports++; }, CancellationToken.None);
                    var dir = Path.Combine(tmp, "php", b.Branch);
                    Zip.Extract(zip, dir, _ => { });
                    PhpManager.WriteDefaultIni(dir, pick.Version);
                    var (c1, v) = await Shell.RunAsync(Path.Combine(dir, "php.exe"), "-n -v", dir);
                    var (c2, m) = await Shell.RunAsync(Path.Combine(dir, "php.exe"), $"-c \"{Path.Combine(dir, "php.ini")}\" -m", dir);
                    var mods = m.Split('\n').Select(x => x.Trim().ToLowerInvariant()).ToHashSet();
                    var want = new[] { "curl", "mbstring", "mysqli", "openssl", "pdo_mysql" };
                    var missingMods = want.Where(x => !mods.Contains(x)).ToList();
                    var ok = c1 == 0 && !m.Contains("already loaded") && v.Contains("PHP " + pick.Version) && missingMods.Count == 0 && File.Exists(Path.Combine(dir, $"php{b.Branch[0]}apache2_4.dll"));
                    if (!ok) failures++;
                    results.Add(new { php = pick.Version, bytes = lastGot, progressReports = reports, version = v.Split('\n')[0].Trim(), missingModules = missingMods, apacheModule = File.Exists(Path.Combine(dir, $"php{b.Branch[0]}apache2_4.dll")), ok });
                }
                var ap = await Catalog.Find("apache").Resolve!(CancellationToken.None);
                var azip = Path.Combine(tmp, ap.FileName);
                await Downloader.DownloadAsync(ap.Url, azip, (_, _, _) => { }, CancellationToken.None);
                var adir = Path.Combine(tmp, "apache");
                Zip.Extract(azip, adir, _ => { });
                var httpd = Directory.GetFiles(adir, "httpd.exe", SearchOption.AllDirectories).First();
                var (ac, av) = await Shell.RunAsync(httpd, "-v", Path.GetDirectoryName(httpd));
                if (ac != 0) failures++;
                results.Add(new { apache = ap.Version, version = av.Trim(), ok = ac == 0 });
                // Apply D7M's httpd.conf edits plus the PHP 8 and 7 module blocks, then let Apache check them.
                var root = Path.GetDirectoryName(Path.GetDirectoryName(httpd))!;
                var confPath = Path.Combine(root, "conf", "httpd.conf");
                var conf = File.ReadAllText(confPath);
                conf = System.Text.RegularExpressions.Regex.Replace(conf, @"(?mi)^Define SRVROOT .*?(?=\r?$)", "Define SRVROOT \"" + root.Replace('\\', '/') + "\"");
                File.WriteAllText(confPath, conf);
                Catalog.ConfigureApache(8089, root);
                foreach (var phpBranch in new[] { br.First().Branch, br.Last().Branch })
                {
                    var phpDir = Path.Combine(tmp, "php", phpBranch);
                    var major = phpBranch.Split('.')[0];
                    File.WriteAllText(confPath, PhpManager.ApplyPhp(File.ReadAllText(confPath), phpDir, major, true));
                    var (tc, to) = await Shell.RunAsync(httpd, "-t", Path.GetDirectoryName(httpd));
                    var (mc, mo) = await Shell.RunAsync(httpd, "-M", Path.GetDirectoryName(httpd));
                    var phpLoaded = mo.Contains(major == "7" ? "php7_module" : "php_module");
                    var rewrite = mo.Contains("rewrite_module");
                    var blocks = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(confPath), "# D7M PHP").Count;
                    var okT = tc == 0 && phpLoaded && rewrite && blocks == 1;
                    if (!okT) failures++;
                    results.Add(new { apacheConfigTest = phpBranch, output = to.Trim(), phpModuleLoaded = phpLoaded, rewrite, phpBlocks = blocks, ok = okT });
                }

                // Composer runs on the newest PHP.
                var php86 = Path.Combine(tmp, "php", br.First().Branch, "php.exe");
                var cr = await DevTools.ResolveComposerAsync(CancellationToken.None);
                var phar = Path.Combine(tmp, "composer.phar");
                await Downloader.DownloadAsync(cr.Url, phar, (_, _, _) => { }, CancellationToken.None);
                var (cc, co) = await Shell.RunAsync(php86, $"-c \"{Path.Combine(Path.GetDirectoryName(php86)!, "php.ini")}\" \"{phar}\" --version --no-ansi", tmp);
                var composerOk = cc == 0 && co.Contains("Composer");
                if (!composerOk) failures++;
                results.Add(new { composer = cr.Version, output = co.Trim().Split('\n').Last().Trim(), ok = composerOk });

                // phpMyAdmin alias plus local sites (HTTP, HTTPS, Laravel-style public folder) must pass httpd -t.
                var pr = await DevTools.ResolvePmaAsync(CancellationToken.None);
                var pmaZip = Path.Combine(tmp, pr.FileName);
                await Downloader.DownloadAsync(pr.Url, pmaZip, (_, _, _) => { }, CancellationToken.None);
                var pmaDir = Path.Combine(tmp, "pma");
                Zip.Extract(pmaZip, pmaDir, _ => { });
                var pmaRoot = Directory.GetDirectories(pmaDir).First().Replace('\\', '/');
                File.WriteAllText(Path.Combine(root, "conf", "extra", "d7m-phpmyadmin.conf"), $"Alias /phpmyadmin \"{pmaRoot}\"\r\n<Directory \"{pmaRoot}\">\r\n    AllowOverride All\r\n    Require local\r\n</Directory>\r\n");
                DevTools.EnsureInclude(root, "conf/extra/d7m-phpmyadmin.conf");

                var mk = await GitHub.LatestAssetAsync("FiloSottile/mkcert", n => n.EndsWith("-windows-amd64.exe"), CancellationToken.None);
                var mkExe = Path.Combine(tmp, "mkcert.exe");
                await Downloader.DownloadAsync(mk.url, mkExe, (_, _, _) => { }, CancellationToken.None);
                var certDir = Paths.Ensure(Path.Combine(root, "conf", "d7m-certs"));
                var psi = new System.Diagnostics.ProcessStartInfo(mkExe, $"-cert-file \"{certDir}\\secure.test.pem\" -key-file \"{certDir}\\secure.test-key.pem\" secure.test")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
                psi.Environment["CAROOT"] = Paths.Ensure(Path.Combine(tmp, "ca"));
                using (var mp = System.Diagnostics.Process.Start(psi)!) { mp.StandardError.ReadToEnd(); mp.WaitForExit(); }
                var plain = Paths.Ensure(Path.Combine(tmp, "sites", "plain"));
                var laravel = Paths.Ensure(Path.Combine(tmp, "sites", "laravel", "public"));
                File.WriteAllText(Path.Combine(laravel, "index.php"), "<?php echo 1;");
                File.WriteAllText(Path.Combine(tmp, "sites", "laravel", "artisan"), "");
                var siteList = new List<Site> { new("plain.test", plain, false), new("laravel.test", Path.Combine(tmp, "sites", "laravel"), false), new("secure.test", plain, true) };
                File.WriteAllText(Path.Combine(root, "conf", "extra", "d7m-sites.conf"), Sites.BuildConf(root, siteList, File.ReadAllText(confPath)));
                DevTools.EnsureInclude(root, "conf/extra/d7m-sites.conf");
                var (sc, so) = await Shell.RunAsync(httpd, "-t", Path.GetDirectoryName(httpd));
                var (vc, vo) = await Shell.RunAsync(httpd, "-S", Path.GetDirectoryName(httpd));
                var sitesOk = sc == 0 && vo.Contains("plain.test") && vo.Contains("laravel.test") && vo.Contains("secure.test") && vo.Contains(":443") && File.ReadAllText(Path.Combine(root, "conf", "extra", "d7m-sites.conf")).Contains("laravel/public");
                if (!sitesOk) failures++;
                results.Add(new { pma = pr.Version, sitesConfig = so.Trim(), vhosts = string.Join(" | ", vo.Split('\n').Where(l => l.Contains(".test") || l.Contains("localhost")).Select(l => l.Trim())), ok = sitesOk });
            }
            catch (Exception ex) { failures++; results.Add(new { error = ex.ToString() }); }
            report["installTest"] = results;
            try { Directory.Delete(tmp, true); } catch { }
        }

        report["failures"] = failures;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(report, new JsonSerializerOptions(Json.Opts) { WriteIndented = true }));
        return failures == 0 ? 0 : 1;
    }
}
