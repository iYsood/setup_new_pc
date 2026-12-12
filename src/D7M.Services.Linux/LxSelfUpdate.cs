using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using D7M.Core;

namespace D7M.Linux;

/// <summary>Keeps the Linux build up to date: downloads the release tar.gz for this CPU, checks it against GitHub's
/// SHA-256, and swaps the d7m-services binary in place (Linux lets a running file be renamed).</summary>
public static class LxSelfUpdate
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private static string Exe => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "d7m-services");
    private static UpdateTarget Target => UpdateCore.TargetFor(linux: true, installed: false, RuntimeInformation.ProcessArchitecture);

    private static Release? _latest;
    private static string? _readyBinary;
    private static bool _applied;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static event Action<object>? Changed;

    private static object Info(string? error = null)
    {
        var newer = _latest != null && UpdateCore.IsNewer(_latest.Version, Program.Version);
        var available = newer && UpdateCore.Pick(_latest!, Target) != null;
        return new { current = Program.Version, latest = _latest?.Version, available, notes = _latest?.Notes, error, ready = _readyBinary != null && newer, kind = "portable", mode = UpdateCore.Mode(Settings.Current.AutoUpdate) };
    }

    public static object State => Info();

    public static async Task<object> CheckAsync()
    {
        try
        {
            var r = await UpdateCore.LatestAsync(Http, Settings.Current.UpdateRepo, null);
            Settings.Current.LastUpdateCheck = DateTime.UtcNow;
            Settings.Save();
            if (r == null) return Info("private");
            if (_latest?.Version != r.Version) _readyBinary = null;
            _latest = r;
            return Info();
        }
        catch (Exception ex) { return Info(ex.Message); }
    }

    private static bool Available => _latest != null && UpdateCore.IsNewer(_latest.Version, Program.Version) && UpdateCore.Pick(_latest, Target) != null;

    /// <summary>Downloads and checks the new version and unpacks its binary next to the running one.</summary>
    public static async Task<object> DownloadAsync(Action<double>? progress = null)
    {
        await Gate.WaitAsync();
        try
        {
            if (_latest == null) await CheckAsync();
            if (!Available) return Info();
            if (_readyBinary != null && File.Exists(_readyBinary)) return Info();
            var tar = await UpdateCore.DownloadAsync(Http, UpdateCore.Pick(_latest!, Target)!, null, Path.Combine(Paths.Data, "self"), progress);
            // Unpack beside the running binary, so the swap is a rename on the same disk.
            var dest = Exe + ".new";
            await using (var gz = new GZipStream(File.OpenRead(tar), CompressionMode.Decompress))
            {
                var reader = new TarReader(gz);
                while (await reader.GetNextEntryAsync() is { } e)
                    if (e.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile && Path.GetFileName(e.Name) == "d7m-services")
                    {
                        await e.ExtractToFileAsync(dest, overwrite: true);
                        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(dest, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                            UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                        _readyBinary = dest;
                        break;
                    }
            }
            if (_readyBinary == null) throw new InvalidDataException("The download has no d7m-services binary.");
            Log.Info($"D7M Services {_latest!.Version} is downloaded and checked");
            return Info();
        }
        finally { Gate.Release(); }
    }

    public static void Apply(bool restart)
    {
        if (_applied || _readyBinary == null) return;
        _applied = true;
        Log.Info($"Installing D7M Services {_latest?.Version}");
        UpdateCore.ReplaceExecutable(Exe, _readyBinary);
        try { File.Delete(_readyBinary); } catch { }
        if (restart) Process.Start(new ProcessStartInfo(Exe, $"--after-update {Environment.ProcessId}") { UseShellExecute = false });
    }

    public static void ApplyPendingOnExit()
    {
        if (UpdateCore.Mode(Settings.Current.AutoUpdate) != "auto" || _readyBinary == null) return;
        try { Apply(restart: false); }
        catch (Exception ex) { Log.Warn("Couldn't install the D7M update on exit: " + ex.Message); }
    }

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
                        if (due) await CheckAsync();
                        var fetch = Available && _readyBinary == null && mode == "auto";
                        if (fetch) await DownloadAsync();
                        if (Available && (due || fetch)) Changed?.Invoke(Info());
                    }
                }
                catch (Exception ex) { Log.Warn("Update check failed: " + ex.Message); }
                await Task.Delay(TimeSpan.FromMinutes(30));
            }
        });
    }
}
