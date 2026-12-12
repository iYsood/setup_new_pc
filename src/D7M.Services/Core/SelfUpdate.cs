using System.Diagnostics;
using System.Runtime.InteropServices;

namespace D7M.Core;

/// <summary>What the UI shows about D7M's own updates. Ready: the new version is downloaded and checked, and installs
/// on Restart now or when D7M closes. Kind: "setup" for an installed copy, "portable" for a portable exe.</summary>
public record UpdateInfo(string Current, string? Latest, bool Available, string? Notes, string? Error, bool Ready = false, string Kind = "setup", string Mode = "auto");

/// <summary>Keeps D7M up to date from its GitHub releases. An installed copy runs the new setup silently; a portable
/// copy swaps its own exe. Either way the file must match the SHA-256 GitHub lists for it.</summary>
public static class SelfUpdate
{
    public static string Current => typeof(SelfUpdate).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    private static string Exe => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "D7MServices.exe");
    /// <summary>The setup puts its uninstaller next to the exe; a portable copy has none.</summary>
    public static bool Installed => File.Exists(Path.Combine(Path.GetDirectoryName(Exe)!, "unins000.exe"));
    private static UpdateTarget Target => UpdateCore.TargetFor(linux: false, Installed, RuntimeInformation.ProcessArchitecture);

    private static Release? _latest;
    private static string? _readyFile;
    private static bool _applied;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>Raised when a check or download changes what the UI should show.</summary>
    public static event Action<UpdateInfo>? Changed;

    private static string? Token => Secret.Unprotect(Settings.Current.GitHubToken) is { Length: > 0 } t ? t : null;

    private static UpdateInfo Info(string? error = null)
    {
        var asset = _latest == null ? null : UpdateCore.Pick(_latest, Target);
        var newer = _latest != null && UpdateCore.IsNewer(_latest.Version, Current);
        return new UpdateInfo(Current, _latest?.Version, newer && asset != null, _latest?.Notes, error,
            _readyFile != null && newer, Installed ? "setup" : "portable", UpdateCore.Mode(Settings.Current.AutoUpdate));
    }

    /// <summary>What is known now, without asking GitHub.</summary>
    public static UpdateInfo State => Info();

    public static async Task<UpdateInfo> CheckAsync()
    {
        try
        {
            var r = await UpdateCore.LatestAsync(Net.Http, Settings.Current.UpdateRepo, Token);
            Settings.Current.LastUpdateCheck = DateTime.UtcNow;
            Settings.Save();
            if (r == null) return Info("private");
            if (_latest?.Version != r.Version) _readyFile = null;
            _latest = r;
            return Info();
        }
        catch (Exception ex) { return Info(ex.Message); }
    }

    /// <summary>Downloads the new version and checks its SHA-256. Safe to call again: a checked file isn't fetched twice.</summary>
    public static async Task<UpdateInfo> DownloadAsync(Action<double>? progress = null)
    {
        await Gate.WaitAsync();
        try
        {
            var info = _latest == null ? await CheckAsync() : Info();
            if (!info.Available) return info;
            var asset = UpdateCore.Pick(_latest!, Target)!;
            _readyFile = await UpdateCore.DownloadAsync(Net.Http, asset, Token, Path.Combine(Paths.Downloads, "self"), progress);
            Log.Info($"D7M Services {_latest!.Version} is downloaded and checked");
            return Info();
        }
        finally { Gate.Release(); }
    }

    /// <summary>Installs the downloaded version. With restart, D7M opens again afterwards; the caller then closes this copy.</summary>
    public static void Apply(bool restart)
    {
        if (_applied || _readyFile == null) return;
        _applied = true;
        Log.Info($"Installing D7M Services {_latest?.Version}");
        if (Installed)
            // The setup closes this copy if it's still open; without /NORELAUNCH it starts D7M again when it's done.
            Process.Start(new ProcessStartInfo(_readyFile, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS" + (restart ? "" : " /NORELAUNCH")) { UseShellExecute = true });
        else
        {
            UpdateCore.ReplaceExecutable(Exe, _readyFile);
            if (restart) Process.Start(new ProcessStartInfo(Exe, $"--after-update {Environment.ProcessId}") { UseShellExecute = true });
        }
    }

    /// <summary>Called as D7M closes: in automatic mode a downloaded update installs now, without reopening D7M.</summary>
    public static void ApplyPendingOnExit()
    {
        if (UpdateCore.Mode(Settings.Current.AutoUpdate) != "auto" || _readyFile == null) return;
        try { Apply(restart: false); }
        catch (Exception ex) { Log.Warn("Couldn't install the D7M update on exit: " + ex.Message); }
    }

    /// <summary>Checks in the background: shortly after start, then every few hours. In automatic mode it also downloads.</summary>
    public static void StartBackground()
    {
        UpdateCore.CleanUpOld(Exe);
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(20));
            while (true)
            {
                try
                {
                    var mode = UpdateCore.Mode(Settings.Current.AutoUpdate);
                    if (mode != "off")
                    {
                        // The window's startup check may have just found a version (and reset the clock):
                        // automatic mode still downloads it now rather than at the next due check.
                        var due = UpdateCore.Due(Settings.Current.LastUpdateCheck, DateTime.UtcNow);
                        var info = due ? await CheckAsync() : State;
                        var fetch = info.Available && !info.Ready && mode == "auto";
                        if (fetch) info = await DownloadAsync();
                        if (info.Available && (due || fetch)) Changed?.Invoke(info);
                    }
                }
                catch (Exception ex) { Log.Warn("Update check failed: " + ex.Message); }
                await Task.Delay(TimeSpan.FromMinutes(30));
            }
        });
    }
}
