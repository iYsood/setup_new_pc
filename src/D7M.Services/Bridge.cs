using System.Diagnostics;
using System.Security.Principal;
using System.Text.Json;
using D7M.Core;
using D7M.Host;
using Microsoft.Web.WebView2.Core;

namespace D7M;

/// <summary>JSON message bridge between the web UI and the backend.</summary>
public sealed class Bridge : IDisposable
{
    private readonly MainWindow _win;
    private readonly CoreWebView2 _web;
    private readonly Dictionary<string, Resolved> _latest = new();
    private HwInfo? _hw;
    private double _mbps;
    public static bool ResumeRequested;

    internal Bridge(MainWindow win, CoreWebView2 web)
    {
        _win = win; _web = web;
        web.WebMessageReceived += OnMessage;
        Log.Added += e => Emit("log", e);
        InstallEngine.Updated += j => Emit("job", JobDto(j));
        InstallEngine.QueueChanged += () =>
        {
            Emit("queue", InstallEngine.Snapshot().Select(JobDto));
            var live = InstallEngine.AnyLive();
            UiThread.Post(() => KeepAwake.Set(live));
        };
        InstallEngine.BatchDone += r => Emit("batch", r);
        InstallEngine.RebootScheduled += secs => Emit("reboot", new { seconds = secs });
        InstallEngine.Finished += j => Bg.Run(async () =>
        {
            if (j.Kind == "app" && j.Key.StartsWith("w:")) await Winget.RefreshAsync();
            if (j.Kind is "app" or "pkgs") Emit("app", await AppDtoAsync(Catalog.Find(j.Key)));
            if (j.Key is "apache" or "maria" or "php" or "pma") { ServiceManager.Watch(); EmitServices(); }
        }, "refresh after install");
        ServiceManager.ConfigChanged += (key, file) => { Emit("cfgChanged", new { key, file }); EmitServices(); };
        SelfUpdate.Changed += OnSelfUpdate;
    }

    private void OnSelfUpdate(UpdateInfo info) => Emit("selfState", info);

    public void Dispose() => SelfUpdate.Changed -= OnSelfUpdate;

    // ---------- plumbing ----------
    public void Emit(string evt, object? data)
    {
        var json = JsonSerializer.Serialize(new { evt, data }, Json.Opts);
        UiThread.Post(() => { try { _web.PostWebMessageAsJson(json); } catch { } });
    }

    private void Reply(string? id, object? data, string? error = null)
    {
        if (id == null) return;
        var json = JsonSerializer.Serialize(new { id, ok = error == null, data, error }, Json.Opts);
        UiThread.Post(() => { try { _web.PostWebMessageAsJson(json); } catch { } });
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string? id = null;
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement.Clone();
            id = root.TryGetProperty("id", out var i) ? i.GetString() : null;
            var cmd = root.GetProperty("cmd").GetString()!;
            var args = root.TryGetProperty("args", out var a) ? a : default;
            // Window commands must run on the UI thread right away.
            switch (cmd)
            {
                case "win.min": _win.Minimize(); Reply(id, null); return;
                case "win.max": _win.ToggleMaximize(); Reply(id, null); return;
                case "win.close": _win.Close(); Reply(id, null); return;
            }
            var reqId = id;
            _ = Task.Run(async () =>
            {
                try { Reply(reqId, await HandleAsync(cmd, args)); }
                catch (Exception ex) { Log.Error($"{cmd} failed", ex); Reply(reqId, null, ex.Message); }
            });
        }
        catch (Exception ex) { Reply(id, null, ex.Message); }
    }

    private static string Str(JsonElement a, string n) => a.GetProperty(n).GetString()!;
    /// <summary>The Tabler icon name sent with custom.add, if it looks like one.</summary>
    private static string? Icon(JsonElement a) => a.TryGetProperty("icon", out var i) && i.GetString() is { } s && System.Text.RegularExpressions.Regex.IsMatch(s, "^ti-[a-z0-9-]+$") ? s : null;
    private static bool Bool(JsonElement a, string n) => a.GetProperty(n).GetBoolean();

    private async Task<object?> HandleAsync(string cmd, JsonElement a)
    {
        switch (cmd)
        {
            case "boot": return await BootAsync();
            case "settings.get": return SettingsDto();
            case "settings.set":
                {
                    var s = JsonSerializer.Deserialize<SettingsData>(a.GetRawText(), Json.Opts)!;
                    var themeChanged = s.Theme != Settings.Current.Theme;
                    Settings.Current.Lang = s.Lang; Settings.Current.Theme = s.Theme; Settings.Current.TrayOnClose = s.TrayOnClose;
                    Settings.Current.VsWorkloads = s.VsWorkloads; Settings.Current.OfficeLangs = s.OfficeLangs; Settings.Current.ShowSplash = s.ShowSplash;
                    Settings.Current.Lite = SettingsData.LiteMode(s.Lite);
                    Settings.Current.AutoUpdate = UpdateCore.Mode(s.AutoUpdate);
                    if (!string.IsNullOrWhiteSpace(s.UpdateRepo)) Settings.Current.UpdateRepo = s.UpdateRepo.Trim();
                    Settings.Save();
                    if (themeChanged)
                        UiThread.Post(() => _win.SetTheme(s.Theme));
                    return SettingsDto();
                }
            case "settings.token":
                Settings.Current.GitHubToken = Secret.Protect(Str(a, "token").Trim());
                Settings.Save();
                return SettingsDto();
            case "apps": return await Task.WhenAll(Catalog.All().Select(AppDtoAsync));
            case "install":
                {
                    if (a.TryGetProperty("unattended", out var un) && un.ValueKind == JsonValueKind.True) InstallEngine.Unattended = true;
                    if (a.TryGetProperty("drivers", out var dv) && dv.ValueKind == JsonValueKind.True)
                    {
                        // Drivers first: chipset and network drivers help everything after them.
                        var vendor = _hw == null ? null : DriverAuto.For(_hw);
                        if (vendor != null) InstallEngine.Enqueue(new Job { Key = "drv-vendor", Kind = "vendor", Label = vendor.Label, Target = vendor.Target, Phase = "install" });
                        InstallEngine.Enqueue(new Job { Key = "drv-wu", Kind = "wuall", Label = "Windows Update drivers", Phase = "install" });
                    }
                    foreach (var el in a.GetProperty("ids").EnumerateArray())
                    {
                        var appId = el.GetString()!;
                        var def = Catalog.Find(appId);
                        var opts = a.TryGetProperty("options", out var o) && o.TryGetProperty(appId, out var oo) ? oo.Clone() : default;
                        var hasPkgs = appId is "atom";
                        InstallEngine.Enqueue(new Job { Key = appId, Kind = "app", Label = def.Name, Options = opts, HasPkgs = hasPkgs });
                    }
                    return null;
                }
            case "pkgs.install":
                {
                    var app = Str(a, "app");
                    InstallEngine.Enqueue(new Job { Key = app, Kind = "pkgs", Label = $"{Catalog.Find(app).Name} packages", Options = a.Clone(), HasPkgs = true, Phase = "pkg" });
                    return null;
                }
            case "pkgs.list":
                {
                    var app = Str(a, "app");
                    return new { core = EditorPackages.Core, all = EditorPackages.All, presets = EditorPackages.Presets, installed = EditorPackages.Installed(app) };
                }
            case "cancel": InstallEngine.Cancel(Str(a, "key")); return null;
            case "queue": return InstallEngine.Snapshot().Select(JobDto);
            case "app.open":
                {
                    var def = Catalog.Find(Str(a, "id"));
                    var target = def.Launch?.Invoke() ?? def.Detect().Path;
                    if (target == null) throw new Exception("Nothing to open");
                    var parts = target.Split('|');
                    if (File.Exists(parts[0])) Shell.Launch(parts[0], parts.Length > 1 ? parts[1] : "");
                    else Shell.OpenFolder(parts[0]);
                    return null;
                }

            // ---------- PHP ----------
            case "php.branches": return await PhpManager.BranchesAsync();
            case "php.state": return PhpState();
            case "php.size":
                {
                    var picks = a.GetProperty("picks").EnumerateArray().Select(p => new PhpPick(Str(p, "branch"), Str(p, "version"), Bool(p, "ts"), Str(p, "arch"))).ToList();
                    return await PhpManager.SizeOfAsync(picks);
                }
            case "php.setActive": await PhpManager.SetActiveAsync(Str(a, "branch")); EmitServices(); return PhpState();
            case "php.ext": PhpManager.SetExtension(Str(a, "name"), Bool(a, "on")); EmitServices(); return PhpState();

            // ---------- services ----------
            case "svc.status": return ServiceManager.AllStatus();
            case "svc.start": await ServiceManager.StartAsync(Str(a, "key")); EmitServices(); return null;
            case "svc.stop": await ServiceManager.StopAsync(Str(a, "key")); EmitServices(); return null;
            case "svc.restart": await ServiceManager.RestartAsync(Str(a, "key")); EmitServices(); return null;
            case "svc.auto": await ServiceManager.SetAutoStartAsync(Str(a, "key"), Bool(a, "on")); EmitServices(); return null;
            case "pma.enable": await ServiceManager.SetPmaEnabledAsync(Bool(a, "on")); EmitServices(); return null;
            case "sec.status": return await Task.Run(Security.Status);
            case "sec.set": await Security.SetAsync(Str(a, "id"), Bool(a, "on")); EmitServices(); return await Task.Run(Security.Status);
            case "maria.password": await Security.ChangeRootPasswordAsync(Str(a, "current"), Str(a, "next")); return null;
            case "svc.test": { var (ok, output) = await ServiceManager.TestApacheConfig(); return new { ok, output }; }
            case "file.read": return ServiceManager.ReadFile(Str(a, "path"));
            case "file.write": { var key = ServiceManager.WriteFile(Str(a, "path"), Str(a, "text")); EmitServices(); return new { key, running = ServiceManager.IsRunning(key) }; }
            case "heidi": { var h = Catalog.Heidi() ?? throw new Exception("HeidiSQL isn't installed"); Shell.Launch(h); return null; }

            // ---------- drivers ----------
            case "hw.scan":
                {
                    _hw = await Task.Run(Hardware.Scan);
                    var rec = Hardware.Recommend(_hw);
                    List<Hardware.WuDriver> wu = new();
                    string? wuError = null;
                    try { wu = await Hardware.SearchWindowsUpdateAsync(); }
                    catch (Exception ex) { wuError = ex.Message; Log.Warn("Windows Update driver search failed: " + ex.Message); }
                    Log.Info($"Hardware scan: {_hw.Cpu}, {string.Join(", ", _hw.Gpus)}, {_hw.Board}; {wu.Count} driver update(s) on Windows Update");
                    return new { hw = _hw, tools = rec, wu, wuError };
                }
            case "drv.install":
                {
                    var method = Str(a, "method");
                    var key = Str(a, "id");
                    if (method == "web") { Shell.OpenUrl(Str(a, "url")); return null; }
                    InstallEngine.Enqueue(new Job { Key = key, Kind = method, Label = Str(a, "label"), Target = Str(a, "target") });
                    return null;
                }

            // ---------- OS install check ----------
            case "os.probe": return await Task.Run(SysCheck.Probe);
            case "w7.info": return Win7Pack.Info(Str(a, "arch"));
            case "w7.pick": return await UiThread.InvokeAsync(() => _win.PickFolder("Choose where to save the Windows 7 updates (a USB drive works)", Win7Dir()));
            case "w7.build":
                {
                    var dir = a.TryGetProperty("dir", out var d) && d.GetString() is { Length: > 0 } s ? s : Win7Dir();
                    var arch = Str(a, "arch");
                    Log.Info($"Saving the Windows 7 {Win7Pack.NormArch(arch)} updates to {dir}");
                    var outDir = await Win7PackJob.RunAsync(dir, arch, Bool(a, "sp1"), p => Emit("w7Progress", p));
                    Log.Ok($"Windows 7 updates saved to {outDir}");
                    return outDir;
                }
            case "w7.cancel": Win7PackJob.Cancel(); return null;
            case "w7.open": if (Win7PackJob.LastDir is { } w7) Shell.OpenFolder(w7); return null;

            // ---------- hands-free ----------
            case "reboot.cancel": InstallEngine.ContinueWithoutReboot(); return null;
            case "reboot.now": Reboot.Now(); return null;

            // ---------- extra apps (winget) ----------
            case "winget.suggested": return AppCatalog.For(linux: false).Where(x => !Settings.Current.CustomApps.Any(c => c.Id.Equals(x.Id, StringComparison.OrdinalIgnoreCase))).Select(x => AppCatalog.Dto(x.Id, x.App));
            case "winget.search": return await Winget.SearchAsync(Str(a, "q"));
            case "custom.add":
                {
                    var c = new CustomApp(Str(a, "id"), Str(a, "name"), Icon: Icon(a));
                    if (!Settings.Current.CustomApps.Any(x => x.Id.Equals(c.Id, StringComparison.OrdinalIgnoreCase))) Settings.Current.CustomApps.Add(c);
                    Settings.Save();
                    Log.Info($"Added {c.Name} ({c.Id}) to the app list");
                    return await AppDtoAsync(Winget.ToAppDef(c));
                }
            case "custom.remove":
                Settings.Current.CustomApps.RemoveAll(x => "w:" + x.Id == Str(a, "id"));
                Settings.Save();
                return null;

            // ---------- local sites ----------
            case "sites.list": return new { sites = Sites.List(), apache = ServiceManager.ApacheDir() != null, mkcert = Sites.MkcertReady };
            case "sites.add": await Sites.AddAsync(Str(a, "name"), a.TryGetProperty("root", out var rt) ? rt.GetString() : null, Bool(a, "https")); EmitServices(); return Sites.List();
            case "sites.remove": await Sites.RemoveAsync(Str(a, "name")); EmitServices(); return Sites.List();
            case "sites.https": await Sites.SetHttpsAsync(Str(a, "name"), Bool(a, "on")); EmitServices(); return Sites.List();
            case "pick.folder":
                {
                    var start = a.TryGetProperty("start", out var st) ? st.GetString() : null;
                    return await UiThread.InvokeAsync(() => _win.PickFolder("Choose the site folder", start));
                }

            // ---------- Windows tweaks ----------
            case "tweaks.list": return Tweaks.List();
            case "tweaks.set": Tweaks.Set(Str(a, "id"), Bool(a, "on")); return Tweaks.List();
            case "explorer.restart": Tweaks.RestartExplorer(); return null;
            case "bloat.list": return await Tweaks.BloatAsync();
            case "bloat.remove": await Tweaks.RemoveBloatAsync(a.GetProperty("ids").EnumerateArray().Select(x => x.GetString()!).ToList()); return await Tweaks.BloatAsync();

            // ---------- D7M updates ----------
            case "self.state": return SelfUpdate.State;
            case "self.check": return await SelfUpdate.CheckAsync();
            case "self.install":
                {
                    var info = await SelfUpdate.DownloadAsync(p => Emit("selfProgress", Math.Round(p)));
                    if (!info.Ready) throw new Exception(info.Error ?? "No newer version to install.");
                    SelfUpdate.Apply(restart: true);
                    UiThread.Post(_win.ExitApp);
                    return null;
                }

            // ---------- misc ----------
            case "log": return Log.Entries.ToList();
            case "open.logs": Shell.OpenFolder(Paths.Logs); return null;
            case "open.folder":
                {
                    var p = Str(a, "path");
                    var allowed = new[] { Paths.ApacheRoot, Paths.PhpRoot, ServiceManager.MariaPaths().baseDir, Paths.Logs, Paths.Data, DevTools.PmaDir }.Where(x => x != null);
                    if (!allowed.Any(x => p.StartsWith(x!, StringComparison.OrdinalIgnoreCase))) throw new Exception("Not a D7M folder");
                    Shell.OpenFolder(p); return null;
                }
            case "open.url":
                {
                    var u = Str(a, "url");
                    if (!u.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new Exception("Blocked URL");
                    Shell.OpenUrl(u); return null;
                }
            case "exit": UiThread.Post(_win.ExitApp); return null;
        }
        throw new Exception("Unknown command " + cmd);
    }

    private static string Win7Dir() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    private object PhpState() => new
    {
        installed = PhpManager.Installed(),
        active = PhpManager.Active(),
        external = PhpManager.External() is { } x ? new { path = x.path, version = x.version } : null,
        ext = PhpManager.Extensions().Select(e => new { name = e.name, on = e.on }),
        apache = ServiceManager.ApacheDir() != null,
    };

    public void EmitServices() => Bg.Run(async () =>
    {
        await Task.Yield();
        Emit("svc", ServiceManager.AllStatus());
    }, "service status");

    private static object JobDto(Job j) => new
    {
        key = j.Key, kind = j.Kind, label = j.Label, state = j.State, phase = j.Phase, p = Math.Round(j.P, 1), detail = j.Detail,
        got = j.Got, total = j.Total, speed = j.Speed, error = j.Error, hasPkgs = j.HasPkgs,
    };

    private async Task<object> AppDtoAsync(AppDef d)
    {
        var det = await Task.Run(d.Detect);
        _latest.TryGetValue(d.Id, out var r);
        return new
        {
            id = d.Id, name = d.Name, icon = d.Icon, kind = d.Kind, src = d.Source, legacy = d.Legacy,
            installed = det.Installed, version = det.Version, path = det.Path, note = det.Note, custom = d.Custom,
            updatable = det.Installed && r != null && d.CanUpdate != null && SafeCanUpdate(d, det, r),
            latest = r?.Version, sizeMb = r?.Size is long s && s > 0 && d.Id is not ("vs" or "office") ? s / 1048576.0 : d.EstimateMb,
            canOpen = det.Installed && (d.Launch != null || det.Path != null),
        };
    }

    private static bool SafeCanUpdate(AppDef d, Detected det, Resolved r) { try { return d.CanUpdate!(det, r); } catch { return false; } }

    private static object SettingsDto()
    {
        var s = Settings.Current;
        return new { s.Lang, s.Theme, s.TrayOnClose, s.VsWorkloads, s.OfficeLangs, s.ShowSplash, s.Lite, autoUpdate = UpdateCore.Mode(s.AutoUpdate), s.UpdateRepo, hasToken = !string.IsNullOrEmpty(s.GitHubToken), version = SelfUpdate.Current, platform = "windows" };
    }

    // ---------- startup checks ----------
    private void Stage(int i, string line, double p) => Emit("boot", new { i, line, p });

    private async Task<object> BootAsync()
    {
        var total = 8.0;
        double P(int stage, double within = 1) => Math.Round((stage + within) / total * 100, 1);

        Stage(0, $"D7M Services {typeof(Bridge).Assembly.GetName().Version?.ToString(3)}", P(0, .3));
        Stage(0, $".NET {Environment.Version} · bundled", P(0, .6));
        try { Stage(0, "WebView2 " + CoreWebView2Environment.GetAvailableBrowserVersionString(), P(0)); } catch { }

        var admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        Stage(1, admin ? "Administrator · yes" : "Administrator · no (installs will fail)", P(1));

        _hw = await Task.Run(Hardware.Scan);
        var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        Stage(2, $"{_hw.Os} · build {_hw.OsBuild}", P(2, .5));
        Stage(2, $"{(Environment.Is64BitOperatingSystem ? "x64" : "x86")} · {drive.Name.TrimEnd('\\')} {drive.AvailableFreeSpace / 1073741824} GB free", P(2));

        Stage(3, "CPU · " + _hw.Cpu, P(3, .2));
        foreach (var g in _hw.Gpus) Stage(3, "GPU · " + g, P(3, .4));
        Stage(3, "Board · " + _hw.Board, P(3, .6));
        Stage(3, "RAM · " + _hw.Ram, P(3, .8));
        Stage(3, _hw.MissingDrivers.Count == 0 ? "Every device has a driver" : $"{_hw.MissingDrivers.Count} device(s) without a driver", P(3));

        var online = false;
        try
        {
            var sw = Stopwatch.StartNew();
            using var req = new HttpRequestMessage(HttpMethod.Head, "https://api.github.com");
            using var res = await Net.Http.SendAsync(req).WaitAsync(TimeSpan.FromSeconds(8));
            online = true;
            Stage(4, $"github.com · {sw.ElapsedMilliseconds} ms", P(4, .4));
            sw.Restart();
            var bytes = await Net.Http.GetByteArrayAsync("https://cdn.akamai.steamstatic.com/client/installer/SteamSetup.exe").WaitAsync(TimeSpan.FromSeconds(15));
            _mbps = bytes.Length * 8 / 1e6 / Math.Max(0.05, sw.Elapsed.TotalSeconds);
            Stage(4, $"Speed · about {Math.Round(_mbps)} Mbps", P(4));
        }
        catch { Stage(4, online ? "Speed test skipped" : "Offline · installs need internet", P(4)); }

        var apps = new List<object>();
        Stage(5, "winget · reading installed packages", P(5, .05));
        await Winget.RefreshAsync();
        var all = Catalog.All().ToList();
        for (int i = 0; i < all.Count; i++)
        {
            var d = all[i];
            Detected det;
            try { det = await Task.Run(d.Detect); } catch { det = new Detected(false); }
            Stage(5, $"{(det.Installed ? "found  " : "missing")} · {d.Name}{(det.Version != null ? " " + det.Version : "")}", P(5, (i + 1.0) / all.Count));
        }

        foreach (var k in new[] { "apache", "maria" })
        {
            var s = ServiceManager.Status(k);
            Stage(6, $"{(k == "apache" ? "Apache" : "MariaDB")} · {(s.Installed ? (s.Running ? "running" : "stopped") + " · :" + string.Join(",", s.Ports) : "not installed")}", P(6, k == "apache" ? .5 : 1));
        }
        ServiceManager.Watch();

        if (online)
        {
            var done = 0;
            var resolvable = Catalog.Apps.Where(x => x.Resolve != null).ToList();
            await Task.WhenAll(resolvable.Select(async d =>
            {
                try
                {
                    var r = await d.Resolve!(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(15));
                    lock (_latest) _latest[d.Id] = r;
                    Stage(7, $"{d.Name} · {r.Version}", P(7, Interlocked.Increment(ref done) / (double)(resolvable.Count + 1)));
                }
                catch (Exception ex) { Log.Warn($"Couldn't check the latest {d.Name}: {ex.Message}"); Interlocked.Increment(ref done); }
            }));
            try
            {
                var br = await PhpManager.BranchesAsync().WaitAsync(TimeSpan.FromSeconds(15));
                Stage(7, $"windows.php.net · {br.Count} branches · {br.Last().Branch} → {br.First().Branch}", P(7));
            }
            catch (Exception ex) { Log.Warn("PHP release list unavailable: " + ex.Message); }
        }
        Stage(7, "Ready", 100);
        Log.Info($"Startup checks done: {_hw.Os}, {_hw.Cpu}, {_hw.Gpus.FirstOrDefault()}, {_hw.Board}");
        foreach (var d in all) apps.Add(await AppDtoAsync(d));
        var resumed = 0;
        if (ResumeRequested && Resume.Exists)
        {
            ResumeRequested = false;
            var jobs = Resume.Load();
            InstallEngine.Unattended = true;
            foreach (var j in jobs) InstallEngine.Enqueue(j);
            resumed = jobs.Count;
            Log.Info($"Continuing after restart: {resumed} item(s) left");
        }
        return new
        {
            apps, hw = _hw, tools = Hardware.Recommend(_hw), drvTool = DriverAuto.For(_hw)?.Label, mbps = _mbps, online, admin,
            settings = SettingsDto(), resumed,
            svc = ServiceManager.AllStatus(),
            version = typeof(Bridge).Assembly.GetName().Version?.ToString(3), platform = "windows",
        };
    }
}
