using System.Diagnostics;
using System.Text.Json;
using D7M.Core;
using Photino.NET;

namespace D7M.Linux;

/// <summary>Same JSON protocol as the Windows bridge: {id, cmd, args} in, {id, ok, data, error} or {evt, data} out.</summary>
public sealed class LxBridge
{
    private readonly PhotinoWindow _win;
    private double _mbps;

    public LxBridge(PhotinoWindow win)
    {
        _win = win;
        Log.Added += e => Emit("log", e);
        LxInstaller.Updated += j => Emit("job", JobDto(j));
        LxInstaller.QueueChanged += () => Emit("queue", LxInstaller.Snapshot().Select(JobDto));
        LxInstaller.BatchDone += r => Emit("batch", r);
        LxSelfUpdate.Changed += info => Emit("selfState", info);
        LxInstaller.Finished += j => _ = Task.Run(async () =>
        {
            try
            {
                Emit("app", await AppDto(LxApps.Find(j.Key)));
                if (j.Key is "apache" or "maria" or "php") Emit("svc", await SvcAsync());
            }
            catch (Exception ex) { Log.Warn("Refresh after install failed: " + ex.Message); }
        });
    }

    private void Send(object o)
    {
        var json = JsonSerializer.Serialize(o, Json.Opts);
        try { _win.Invoke(() => _win.SendWebMessage(json)); } catch { }
    }
    public void Emit(string evt, object? data) => Send(new { evt, data });

    public void OnMessage(string raw)
    {
        string? id = null;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement.Clone();
            id = root.TryGetProperty("id", out var i) ? i.GetString() : null;
            var cmd = root.GetProperty("cmd").GetString()!;
            var args = root.TryGetProperty("args", out var a) ? a : default;
            switch (cmd)
            {
                case "win.min": _win.SetMinimized(true); Send(new { id, ok = true }); return;
                case "win.max": _win.SetMaximized(!_win.Maximized); Send(new { id, ok = true }); return;
                case "win.close": case "exit": Send(new { id, ok = true }); _win.Close(); return;
            }
            var reqId = id;
            _ = Task.Run(async () =>
            {
                try { Send(new { id = reqId, ok = true, data = await HandleAsync(cmd, args) }); }
                catch (Exception ex) { Log.Error($"{cmd} failed", ex); Send(new { id = reqId, ok = false, error = ex.Message }); }
            });
        }
        catch (Exception ex) { Send(new { id, ok = false, error = ex.Message }); }
    }

    private static string Str(JsonElement a, string n) => a.GetProperty(n).GetString()!;
    private static bool Bool(JsonElement a, string n) => a.GetProperty(n).GetBoolean();

    private async Task<object?> HandleAsync(string cmd, JsonElement a)
    {
        switch (cmd)
        {
            case "boot": return await BootAsync();
            case "settings.get": return SettingsDto();
            case "settings.set":
                Settings.Current.Lang = a.TryGetProperty("lang", out var l) ? l.GetString() ?? "en" : Settings.Current.Lang;
                Settings.Current.Theme = a.TryGetProperty("theme", out var t) ? t.GetString() ?? "light" : Settings.Current.Theme;
                if (a.TryGetProperty("lite", out var lite)) Settings.Current.Lite = lite.GetString() is "on" or "off" ? lite.GetString()! : "auto";
                if (a.TryGetProperty("autoUpdate", out var au)) Settings.Current.AutoUpdate = UpdateCore.Mode(au.GetString());
                Settings.Save();
                return SettingsDto();
            case "apps": return await Task.WhenAll(LxApps.All().Select(AppDto));
            case "install":
                foreach (var el in a.GetProperty("ids").EnumerateArray()) LxInstaller.Enqueue(el.GetString()!);
                return null;
            case "cancel": LxInstaller.Cancel(Str(a, "key")); return null;
            case "queue": return LxInstaller.Snapshot().Select(JobDto);
            case "app.open":
                {
                    var app = LxApps.Find(Str(a, "id"));
                    if (app.Flatpak != null) Process.Start(new ProcessStartInfo("flatpak") { ArgumentList = { "run", app.Flatpak }, UseShellExecute = false });
                    else if ((await app.DetectAsync()).Path is { } p) Sh.Open(Path.GetDirectoryName(p)!);
                    return null;
                }

            // PHP versions are a Windows feature; Linux uses the distro's PHP.
            case "php.state": return new { installed = Array.Empty<object>(), active = (string?)null, ext = Array.Empty<object>(), apache = LxServices.Installed("apache") };
            case "php.branches": return Array.Empty<object>();

            case "svc.status": return await SvcAsync();
            case "svc.start": await LxServices.StartAsync(Str(a, "key")); EmitSvc(); return null;
            case "svc.stop": await LxServices.StopAsync(Str(a, "key")); EmitSvc(); return null;
            case "svc.restart": await LxServices.RestartAsync(Str(a, "key")); EmitSvc(); return null;
            case "svc.auto": await LxServices.AutoAsync(Str(a, "key"), Bool(a, "on")); EmitSvc(); return null;
            case "svc.test": { var (ok, output) = await LxServices.TestApacheAsync(); return new { ok, output }; }
            case "file.read": return await LxServices.ReadAsync(Str(a, "path"));
            case "file.write":
                {
                    var key = await LxServices.WriteAsync(Str(a, "path"), Str(a, "text"));
                    EmitSvc();
                    return new { key, running = await LxServices.IsRunningAsync(key) };
                }

            case "os.probe": return await LxProbe.ProbeAsync();
            case "w7.info": return Win7Pack.Info(Str(a, "arch"));
            case "w7.build":
                {
                    var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                    Log.Info($"Saving the Windows 7 {Win7Pack.NormArch(Str(a, "arch"))} updates to {dir}");
                    var outDir = await Win7PackJob.RunAsync(dir, Str(a, "arch"), Bool(a, "sp1"), p => Emit("w7Progress", p));
                    Log.Ok($"Windows 7 updates saved to {outDir}");
                    return outDir;
                }
            case "w7.cancel": Win7PackJob.Cancel(); return null;
            case "w7.open": if (Win7PackJob.LastDir is { } w7) Sh.Open(w7); return null;

            case "winget.suggested": return AppCatalog.For(linux: true).Where(x => !Settings.Current.CustomApps.Any(c => c.Id == x.Id)).Select(x => AppCatalog.Dto(x.Id, x.App));
            case "winget.search": return await LxApps.SearchFlathubAsync(Str(a, "q"));
            case "custom.add":
                {
                    var c = new CustomApp(Str(a, "id"), Str(a, "name"), a.TryGetProperty("icon", out var ic) && ic.GetString() is { } icon && System.Text.RegularExpressions.Regex.IsMatch(icon, "^ti-[a-z0-9-]+$") ? icon : null);
                    if (!Sh.SafeName.IsMatch(c.Id)) throw new Exception("Invalid Flathub id");
                    if (!Settings.Current.CustomApps.Any(x => x.Id == c.Id)) Settings.Current.CustomApps.Add(c);
                    Settings.Save();
                    return await AppDto(LxApps.ToApp(c));
                }
            case "custom.remove":
                Settings.Current.CustomApps.RemoveAll(x => "f:" + x.Id == Str(a, "id"));
                Settings.Save();
                return null;

            case "self.state": return LxSelfUpdate.State;
            case "self.check": return await LxSelfUpdate.CheckAsync();
            case "self.install":
                try
                {
                    await LxSelfUpdate.DownloadAsync(p => Emit("selfProgress", Math.Round(p)));
                    LxSelfUpdate.Apply(restart: true);
                    _win.Invoke(() => _win.Close());
                }
                catch (Exception ex)
                {
                    // A binary the user can't write to (e.g. installed by root): fall back to the download page.
                    Log.Warn("Couldn't update in place: " + ex.Message);
                    Sh.Open($"https://github.com/{Settings.Current.UpdateRepo}/releases/latest");
                }
                return null;

            case "log": return Log.Entries.ToList();
            case "open.logs": Sh.Open(Paths.Logs); return null;
            case "open.folder":
                {
                    var p = Str(a, "path");
                    var allowed = new[] { LxServices.ConfDir("apache"), LxServices.ConfDir("maria"), LxServices.DocRoot(), Paths.Data };
                    if (!allowed.Any(x => p.StartsWith(x, StringComparison.Ordinal))) throw new Exception("Not a D7M folder");
                    Sh.Open(p); return null;
                }
            case "open.url":
                {
                    var u = Str(a, "url");
                    if (!u.StartsWith("http://localhost") && !u.StartsWith("https://")) throw new Exception("Blocked URL");
                    Sh.Open(u); return null;
                }
        }
        throw new Exception("Not available on Linux: " + cmd);
    }

    private static async Task<object[]> SvcAsync() => new[] { await LxServices.StatusAsync("apache"), await LxServices.StatusAsync("maria") };
    private void EmitSvc() => _ = Task.Run(async () => { try { Emit("svc", await SvcAsync()); } catch { } });

    private static object JobDto(Job j) => new
    {
        key = j.Key, kind = j.Kind, label = j.Label, state = j.State, phase = j.Phase, p = Math.Round(j.P, 1), detail = j.Detail,
        got = j.Got, total = j.Total, speed = j.Speed, error = j.Error, hasPkgs = j.HasPkgs,
    };

    private static async Task<object> AppDto(LxApp d)
    {
        Detected det;
        try { det = await d.DetectAsync(); } catch { det = new Detected(false); }
        return new
        {
            id = d.Id, name = d.Name, icon = d.Icon, kind = d.Kind, src = d.Source, legacy = false,
            installed = det.Installed, version = det.Version, path = det.Path, custom = d.Custom,
            updatable = false, sizeMb = d.EstimateMb, canOpen = det.Installed && d.Flatpak != null,
        };
    }

    private static object SettingsDto()
    {
        var s = Settings.Current;
        return new { s.Lang, s.Theme, trayOnClose = false, s.ShowSplash, s.Lite, autoUpdate = UpdateCore.Mode(s.AutoUpdate), s.UpdateRepo, hasToken = false, version = Program.Version, platform = "linux" };
    }

    private void Stage(int i, string line, double p) => Emit("boot", new { i, line, p });

    private async Task<object> BootAsync()
    {
        double P(int stage, double within = 1) => Math.Round((stage + within) / 8.0 * 100, 1);
        Stage(0, $"D7M Services {Program.Version} for Linux", P(0, .5));
        Stage(0, $".NET {Environment.Version} · bundled", P(0));
        var admin = Sh.IsRoot || Sh.Which("pkexec") != null;
        Stage(1, Sh.IsRoot ? "root · yes" : admin ? "pkexec · asks for your password when needed" : "pkexec not found (installs will fail)", P(1));
        var probe = await LxProbe.ProbeAsync();
        Stage(2, $"{Distro.Pretty} · {Distro.Pm ?? "no package manager"}", P(2, .5));
        Stage(2, $"{probe.Arch} · / {probe.SystemFreeGb} GB free", P(2));
        Stage(3, "CPU · " + probe.Cpu, P(3, .3));
        foreach (var g in probe.Gpus) Stage(3, "GPU · " + g.Name, P(3, .6));
        Stage(3, $"RAM · {probe.RamGb} GB", P(3));

        var online = false;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var sw = Stopwatch.StartNew();
            using (var r = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, "https://api.github.com"))) { }
            online = true;
            Stage(4, $"github.com · {sw.ElapsedMilliseconds} ms", P(4, .4));
            sw.Restart();
            var bytes = await http.GetByteArrayAsync("https://dl.flathub.org/repo/flathub.flatpakrepo");
            _mbps = 0;
            Stage(4, $"dl.flathub.org · {sw.ElapsedMilliseconds} ms", P(4));
        }
        catch { Stage(4, online ? "Speed test skipped" : "Offline · installs need internet", P(4)); }

        await LxApps.RefreshFlatpaksAsync();
        var all = LxApps.All().ToList();
        var apps = new List<object>();
        for (int i = 0; i < all.Count; i++)
        {
            var dto = await AppDto(all[i]);
            apps.Add(dto);
            var det = await all[i].DetectAsync();
            Stage(5, $"{(det.Installed ? "found  " : "missing")} · {all[i].Name}{(det.Version != null ? " " + det.Version : "")}", P(5, (i + 1.0) / all.Count));
        }
        var svc = await SvcAsync();
        Stage(6, $"Apache · {(LxServices.Installed("apache") ? "installed" : "not installed")}", P(6, .5));
        Stage(6, $"MariaDB · {(LxServices.Installed("maria") ? "installed" : "not installed")}", P(6));
        Stage(7, "Ready", 100);

        var gpus = probe.Gpus.Select(g => g.Name).ToList();
        return new
        {
            apps, online, admin, mbps = _mbps, svc, settings = SettingsDto(), resumed = 0, version = Program.Version, platform = "linux",
            hw = new { cpu = probe.Cpu, cpuVendor = probe.CpuVendor, gpus, board = probe.Board, boardVendor = "", ram = $"{probe.RamGb} GB", os = Distro.Pretty, osBuild = Environment.OSVersion.Version.ToString(), missingDrivers = Array.Empty<string>() },
            tools = Array.Empty<object>(),
        };
    }
}
