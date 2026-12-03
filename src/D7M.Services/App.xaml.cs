using System.Windows;
using System.Windows.Threading;
using D7M.Core;

namespace D7M;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Error("Unhandled UI exception", ex.Exception);
            ex.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Error("Unhandled exception", ex.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Error("Unobserved task exception", ex.Exception); ex.SetObserved(); };

        var selftest = e.Args.FirstOrDefault(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase));
        if (selftest != null)
        {
            var outPath = e.Args.SkipWhile(a => a != selftest).Skip(1).FirstOrDefault()
                          ?? Path.Combine(Paths.Data, "selftest.json");
            var code = await SelfTest.RunAsync(outPath);
            Shutdown(code);
            return;
        }

        var probeIdx = Array.FindIndex(e.Args, a => a.Equals("--probe", StringComparison.OrdinalIgnoreCase));
        if (probeIdx >= 0)
        {
            var outPath = e.Args.Skip(probeIdx + 1).FirstOrDefault() ?? Path.Combine(Paths.Data, "probe.json");
            File.WriteAllText(outPath, System.Text.Json.JsonSerializer.Serialize(await Task.Run(SysCheck.Probe), new System.Text.Json.JsonSerializerOptions(Json.Opts) { WriteIndented = true }));
            Shutdown(0);
            return;
        }

        if (!SingleInstance.TryAcquire())
        {
            SingleInstance.SignalExisting();
            Shutdown(0);
            return;
        }

        var pageIdx = Array.FindIndex(e.Args, a => a.Equals("--page", StringComparison.OrdinalIgnoreCase));
        if (pageIdx >= 0 && pageIdx + 1 < e.Args.Length) D7M.MainWindow.StartPage = e.Args[pageIdx + 1];
        Bridge.ResumeRequested = e.Args.Any(a => a.Equals("--resume", StringComparison.OrdinalIgnoreCase));
        Settings.Load();
        var win = new D7M.MainWindow();
        MainWindow = win;
        win.Show();
    }
}
