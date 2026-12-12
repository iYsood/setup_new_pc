using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace D7M.Core;

public static class EnvPath
{
    private const string MachineKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";

    public static string MachineRaw() => (string?)Registry.LocalMachine.OpenSubKey(MachineKey)?.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) ?? "";
    public static string UserRaw() => (string?)Registry.CurrentUser.OpenSubKey("Environment")?.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) ?? "";

    public static string FreshPath() => Environment.ExpandEnvironmentVariables(MachineRaw()) + ";" + Environment.ExpandEnvironmentVariables(UserRaw());

    public static void ApplyFreshPath(ProcessStartInfo psi) => psi.Environment["PATH"] = FreshPath();

    public static IEnumerable<string> Dirs() => FreshPath().Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static string? FindExe(string exe)
    {
        foreach (var d in Dirs())
        {
            try
            {
                var p = Path.Combine(d, exe);
                if (File.Exists(p) && !p.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase)) return p;
            }
            catch { }
        }
        return null;
    }

    /// <summary>Puts <paramref name="dir"/> in the machine PATH (at the front when asked) and tells Windows.</summary>
    public static void EnsureMachine(string dir, bool front)
    {
        using var k = Registry.LocalMachine.OpenSubKey(MachineKey, true)!;
        var kind = k.GetValueKind("Path");
        var parts = MachineRaw().Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
        var norm = dir.TrimEnd('\\');
        var existing = parts.FindIndex(p => p.TrimEnd('\\').Equals(norm, StringComparison.OrdinalIgnoreCase));
        if (existing == 0 || (existing > 0 && !front)) return;
        if (existing > 0) parts.RemoveAt(existing);
        if (front) parts.Insert(0, norm); else parts.Add(norm);
        k.SetValue("Path", string.Join(';', parts), kind == RegistryValueKind.String ? RegistryValueKind.String : RegistryValueKind.ExpandString);
        Broadcast();
        Log.Ok($"Added {norm} to the system PATH");
    }

    public static void Broadcast()
    {
        SendMessageTimeout((IntPtr)0xffff, 0x001A, IntPtr.Zero, "Environment", 2, 3000, out _);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, int msg, IntPtr wParam, string lParam, int flags, int timeout, out IntPtr result);
}

public static class Downloader
{
    /// <summary>Downloads to <paramref name="file"/> through a .part file. progress(bytesSoFar, totalOrMinus1, bytesPerSecond).</summary>
    public static async Task DownloadAsync(string url, string file, Action<long, long, double> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var part = file + ".part";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        using var res = await Net.Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        res.EnsureSuccessStatusCode();
        var total = res.Content.Headers.ContentLength ?? -1;
        await using (var src = await res.Content.ReadAsStreamAsync(ct))
        await using (var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, true))
        {
            var buf = new byte[1 << 18];
            long got = 0, windowBytes = 0;
            var sw = Stopwatch.StartNew();
            var window = Stopwatch.StartNew();
            double speed = 0;
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                got += n; windowBytes += n;
                if (window.ElapsedMilliseconds >= 250)
                {
                    var inst = windowBytes / window.Elapsed.TotalSeconds;
                    speed = speed == 0 ? inst : speed * 0.7 + inst * 0.3;
                    windowBytes = 0; window.Restart();
                    progress(got, total, speed);
                }
            }
            progress(got, total < 0 ? got : total, speed);
        }
        if (File.Exists(file)) File.Delete(file);
        File.Move(part, file);
    }
}

public record UninstallEntry(string Name, string? Version, string? Location, string? Icon, string? UninstallString);

public static class Reg
{
    public static List<UninstallEntry> Uninstalls()
    {
        var list = new List<UninstallEntry>();
        void Scan(RegistryKey hive, RegistryView view)
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive == Registry.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, view)
                    .OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (root == null) return;
                foreach (var name in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(name);
                    var dn = k?.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(dn)) continue;
                    list.Add(new UninstallEntry(dn, k!.GetValue("DisplayVersion") as string, k.GetValue("InstallLocation") as string,
                        k.GetValue("DisplayIcon") as string, k.GetValue("UninstallString") as string));
                }
            }
            catch { }
        }
        Scan(Registry.LocalMachine, RegistryView.Registry64);
        Scan(Registry.LocalMachine, RegistryView.Registry32);
        Scan(Registry.CurrentUser, RegistryView.Registry64);
        return list;
    }

    public static string? Str(RegistryHive hive, string path, string name, RegistryView view = RegistryView.Registry64)
    {
        try
        {
            using var k = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(path);
            return k?.GetValue(name)?.ToString();
        }
        catch { return null; }
    }

    public static string[] SubKeys(RegistryHive hive, string path, RegistryView view = RegistryView.Registry64)
    {
        try
        {
            using var k = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(path);
            return k?.GetSubKeyNames() ?? Array.Empty<string>();
        }
        catch { return Array.Empty<string>(); }
    }

    public static string? FileVersion(string? path)
    {
        try
        {
            if (path == null || !File.Exists(path)) return null;
            var v = FileVersionInfo.GetVersionInfo(path);
            var s = (v.ProductVersion ?? v.FileVersion)?.Trim();
            if (string.IsNullOrEmpty(s)) return null;
            var cut = s.IndexOfAny(new[] { ' ', '+', '-' });
            return cut > 0 ? s[..cut] : s;
        }
        catch { return null; }
    }
}

/// <summary>Runs an installer process and reports a time-based progress estimate until it exits.</summary>
public static class Proc
{
    public static async Task<int> RunEstimatedAsync(string exe, string args, double expectedSeconds, Action<double, string?> report,
        string? cwd = null, bool hidden = true, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            CreateNoWindow = hidden,
            WorkingDirectory = cwd ?? Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
        };
        EnvPath.ApplyFreshPath(psi);
        using var p = Process.Start(psi)!;
        var sw = Stopwatch.StartNew();
        var tau = Math.Max(5, expectedSeconds / 2.2);
        while (!p.HasExited)
        {
            var t = sw.Elapsed.TotalSeconds;
            report(Math.Min(97, 100 * (1 - Math.Exp(-t / tau))), null);
            try { await p.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromMilliseconds(400), ct); } catch (TimeoutException) { }
        }
        report(100, null);
        return p.ExitCode;
    }
}

/// <summary>Installs an MSI in-process so Windows Installer's real progress can be shown.</summary>
public static class Msi
{
    private const int INSTALLUILEVEL_NONE = 2;
    private const uint INSTALLMESSAGE_PROGRESS = 0x0A000000, INSTALLMESSAGE_ACTIONSTART = 0x08000000;
    private const uint INSTALLLOGMODE_PROGRESS = 1 << 10, INSTALLLOGMODE_ACTIONSTART = 1 << 8;

    private delegate int UiHandler(IntPtr ctx, uint type, IntPtr record);

    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern int MsiSetInternalUI(int level, IntPtr hwnd);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern int MsiSetExternalUIRecord(UiHandler? handler, uint filter, IntPtr ctx, out UiHandler? prev);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiInstallProduct(string package, string commandLine);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern int MsiRecordGetInteger(IntPtr record, uint field);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiRecordGetString(IntPtr record, uint field, System.Text.StringBuilder? buf, ref uint len);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern uint MsiEnableLog(uint mode, string? logFile, uint attrs);

    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<uint> InstallAsync(string msiPath, string properties, Action<double, string?> report)
    {
        await Gate.WaitAsync();
        try
        {
            return await Task.Factory.StartNew(() =>
            {
                long total = 0, pos = 0; bool forward = true, script = false; int phase = 0;
                double best = 0;
                string? action = null;
                UiHandler handler = (_, type, rec) =>
                {
                    try
                    {
                        var kind = type & 0xFF000000;
                        if (kind == INSTALLMESSAGE_ACTIONSTART && rec != IntPtr.Zero)
                        {
                            uint len = 256; var sb = new System.Text.StringBuilder((int)len);
                            if (MsiRecordGetString(rec, 2, sb, ref len) == 0 && sb.Length > 0) action = sb.ToString();
                        }
                        else if (kind == INSTALLMESSAGE_PROGRESS && rec != IntPtr.Zero)
                        {
                            var f1 = MsiRecordGetInteger(rec, 1);
                            if (f1 == 0)
                            {
                                total = MsiRecordGetInteger(rec, 2);
                                forward = MsiRecordGetInteger(rec, 3) == 0;
                                script = MsiRecordGetInteger(rec, 4) == 1;
                                pos = forward ? 0 : total;
                                phase++;
                            }
                            else if (f1 == 2 && total > 0)
                            {
                                pos += forward ? MsiRecordGetInteger(rec, 2) : -MsiRecordGetInteger(rec, 2);
                            }
                            if (total > 0)
                            {
                                var frac = Math.Clamp((double)pos / total, 0, 1);
                                var overall = script ? 12 + 86 * frac : Math.Min(12, 4 * phase + 8 * frac);
                                if (overall > best) { best = overall; report(best, action); }
                            }
                        }
                    }
                    catch { }
                    return 0;
                };
                MsiSetInternalUI(INSTALLUILEVEL_NONE, IntPtr.Zero);
                MsiEnableLog(0x0000FFFF, Path.Combine(Paths.Logs, Path.GetFileNameWithoutExtension(msiPath) + ".msi.log"), 0);
                MsiSetExternalUIRecord(handler, INSTALLLOGMODE_PROGRESS | INSTALLLOGMODE_ACTIONSTART, IntPtr.Zero, out _);
                var rc = MsiInstallProduct(msiPath, properties + " REBOOT=ReallySuppress");
                MsiSetExternalUIRecord(null, 0, IntPtr.Zero, out _);
                GC.KeepAlive(handler);
                report(100, null);
                return rc;
            }, TaskCreationOptions.LongRunning);
        }
        finally { Gate.Release(); }
    }

    public static string Describe(uint rc) => rc switch
    {
        0 => "OK",
        3010 => "OK (restart needed later)",
        1641 => "OK (Windows is restarting to finish)",
        1602 => "cancelled",
        1603 => "fatal error during installation",
        1618 => "another installation is already running",
        1638 => "another version is already installed",
        _ => $"Windows Installer error {rc}"
    };
    public static bool Ok(uint rc) => rc is 0 or 3010 or 1641;
}

public static class Zip
{
    public static void Extract(string zip, string dest, Action<double> report)
    {
        using var z = System.IO.Compression.ZipFile.OpenRead(zip);
        var n = z.Entries.Count; var i = 0;
        var root = Path.GetFullPath(dest) + Path.DirectorySeparatorChar;
        foreach (var e in z.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(dest, e.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue; // zip-slip guard
            if (e.FullName.EndsWith('/') || e.FullName.EndsWith('\\')) Directory.CreateDirectory(target);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                e.ExtractToFile(target, true);
            }
            if (++i % 25 == 0 || i == n) report(i * 100.0 / n);
        }
    }
}

public static class Junction
{
    public static string? Target(string link)
    {
        try
        {
            var di = new DirectoryInfo(link);
            if (!di.Exists) return null;
            return di.LinkTarget;
        }
        catch { return null; }
    }

    public static async Task SetAsync(string link, string target)
    {
        if (Directory.Exists(link))
        {
            var di = new DirectoryInfo(link);
            if (di.LinkTarget != null) di.Delete();
            else throw new IOException($"{link} is a real folder, not a link. Move it away first.");
        }
        var (code, output) = await Shell.RunAsync("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"");
        if (code != 0) throw new IOException("mklink failed: " + output.Trim());
    }
}
