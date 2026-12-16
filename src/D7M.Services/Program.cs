using System.Text.Json;
using D7M.Core;
using D7M.Host;

namespace D7M;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Error("Unhandled exception", ex.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Error("Unobserved task exception", ex.Exception); ex.SetObserved(); };
        string? Arg(string name) => Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase)) is var i and >= 0
            ? (i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[i + 1] : "") : null;

        // Headless checks: no window.
        if (Arg("--selftest") is { } self)
            return SelfTest.RunAsync(self.Length > 0 ? self : Path.Combine(Paths.Data, "selftest.json")).GetAwaiter().GetResult();
        if (Arg("--probe") is { } probe)
        {
            var path = probe.Length > 0 ? probe : Path.Combine(Paths.Data, "probe.json");
            File.WriteAllText(path, JsonSerializer.Serialize(SysCheck.Probe(), new JsonSerializerOptions(Json.Opts) { WriteIndented = true }));
            return 0;
        }

        // Started by an update of the portable exe: let the old copy close first.
        UpdateCore.WaitForPreviousCopy(Arg("--after-update"));
        if (!SingleInstance.TryAcquire())
        {
            SingleInstance.SignalExisting();
            return 0;
        }

        if (Arg("--page") is { Length: > 0 } page) MainWindow.StartPage = page;
        Bridge.ResumeRequested = Arg("--resume") != null;
        Settings.Load();
        Txt.Language = () => Settings.Current.Lang;
        UiThread.Init();
        new MainWindow().Show();
        SelfUpdate.StartBackground();
        var code = UiThread.Run();
        SelfUpdate.ApplyPendingOnExit();
        return code;
    }
}
