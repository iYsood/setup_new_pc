using System.Drawing;
using System.Reflection;
using System.Text.Json;
using D7M.Core;
using Photino.NET;

namespace D7M.Linux;

public static class Program
{
    public static PhotinoWindow? Window;
    private static readonly Assembly Asm = typeof(Program).Assembly;
    public static string Version => Asm.GetName().Version?.ToString(3) ?? "1.0.0";

    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Unhandled exception", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("Unobserved task exception", e.Exception); e.SetObserved(); };

        // Headless checks: --probe [file] writes the OS-check facts, --selftest [file] adds distro, apps and services.
        var probe = Array.IndexOf(args, "--probe");
        var self = Array.IndexOf(args, "--selftest");
        if (probe >= 0 || self >= 0)
        {
            var i = probe >= 0 ? probe : self;
            var file = args.Skip(i + 1).FirstOrDefault();
            var report = probe >= 0 ? (object)LxProbe.ProbeAsync().GetAwaiter().GetResult() : SelfTestAsync().GetAwaiter().GetResult();
            var json = JsonSerializer.Serialize(report, new JsonSerializerOptions(Json.Opts) { WriteIndented = true });
            if (file != null) File.WriteAllText(file, json); else Console.WriteLine(json);
            return 0;
        }

        // Started by an update: let the old copy close first.
        UpdateCore.WaitForPreviousCopy(Array.IndexOf(args, "--after-update") is var ui and >= 0 ? args.ElementAtOrDefault(ui + 1) : null);
        Settings.Load();
        Txt.Language = () => Settings.Current.Lang;
        var icon = Path.Combine(Paths.Data, "d7m.png");
        try { using var s = Asm.GetManifestResourceStream("d7m.png")!; using var f = File.Create(icon); s.CopyTo(f); } catch { }

        var page = Array.IndexOf(args, "--page") is var pi and >= 0 && pi + 1 < args.Length ? "#" + args[pi + 1] : "";
        Window = new PhotinoWindow()
            .SetTitle("D7M Services")
            .SetUseOsDefaultSize(false)
            .SetSize(new Size(1280, 820))
            .SetMinSize(1080, 680)
            .SetResizable(true)
            .Center()
            .SetIconFile(icon)
            .SetContextMenuEnabled(false)
#if DEBUG
            .SetDevToolsEnabled(true)
#else
            .SetDevToolsEnabled(false)
#endif
            .RegisterCustomSchemeHandler("app", Serve);
        var bridge = new LxBridge(Window);
        Window.RegisterWebMessageReceivedHandler((_, msg) => bridge.OnMessage(msg));
        Window.RegisterWindowClosingHandler((_, _) =>
        {
            if (LxInstaller.AnyLive()) Log.Warn("Closed while installs were running");
            return false;
        });
        Window.Load("app://localhost/index.html?v=" + Uri.EscapeDataString(Version) + page);
        Log.Info($"D7M Services {Version} for Linux on {Distro.Pretty} ({Distro.Pm ?? "no package manager"})");
        LxSelfUpdate.StartBackground();
        Window.WaitForClose();
        LxSelfUpdate.ApplyPendingOnExit();
        return 0;
    }

    private static Stream Serve(object sender, string scheme, string url, out string contentType)
    {
        var path = Uri.UnescapeDataString(new Uri(url).AbsolutePath.TrimStart('/'));
        if (path.Length == 0) path = "index.html";
        contentType = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".html" => "text/html", ".css" => "text/css", ".js" => "text/javascript", ".svg" => "image/svg+xml",
            ".woff2" => "font/woff2", ".png" => "image/png", ".json" => "application/json", _ => "application/octet-stream",
        };
        var name = Asm.GetManifestResourceNames().FirstOrDefault(n => n.StartsWith("ui/") && n[3..].Replace('\\', '/').Equals(path, StringComparison.OrdinalIgnoreCase));
        return name != null ? Asm.GetManifestResourceStream(name)! : new MemoryStream();
    }

    private static async Task<object> SelfTestAsync()
    {
        await LxApps.RefreshFlatpaksAsync();
        var apps = new List<object>();
        foreach (var a in LxApps.All()) { var d = await a.DetectAsync(); apps.Add(new { a.Id, a.Name, a.Kind, d.Installed, d.Version }); }
        return new
        {
            version = Version, distro = Distro.Pretty, id = Distro.Id, like = Distro.Like, pm = Distro.Pm, root = Sh.IsRoot, pkexec = Sh.Which("pkexec") != null,
            flatpak = Sh.Which("flatpak") != null, webkit = File.Exists("/usr/lib/x86_64-linux-gnu/libwebkit2gtk-4.1.so.0") || File.Exists("/usr/lib64/libwebkit2gtk-4.1.so.0") || File.Exists("/usr/lib/libwebkit2gtk-4.1.so.0"),
            apps, services = new[] { await LxServices.StatusAsync("apache"), await LxServices.StatusAsync("maria") },
            probe = await LxProbe.ProbeAsync(),
        };
    }
}
