using System.Security.Cryptography;
using System.Text;

namespace D7M.Core;

/// <summary>The final updates Microsoft released to every Windows 7 PC (support ended on 14 January 2020), saved to a
/// folder with a script that installs them on the Windows 7 PC itself. D7M can't run on Windows 7 (.NET 10 and WebView2
/// need Windows 10), so the pack is made here and carried over on a USB drive.</summary>
public static class Win7Pack
{
    /// <summary>One file from the Microsoft Update Catalog. Sha1 is the hash Microsoft puts in the file name.
    /// Updates of the same Stage go in together, then the PC restarts.</summary>
    public sealed record Item(string Kb, string Arch, int Stage, string What, string Url, string Sha1, long Size)
    {
        public bool IsSp1 => Kb == "KB976932";
        public string FileName => Path.GetFileName(new Uri(Url).AbsolutePath) is var n && n.LastIndexOf('_') is var i && i > 0
            ? n[..i] + Path.GetExtension(n) : Path.GetFileName(new Uri(Url).AbsolutePath);
    }

    private const string Cat = "https://catalog.s.download.windowsupdate.com/";

    public static readonly IReadOnlyList<Item> All =
    [
        new("KB976932", "x64", 1, "Service Pack 1", Cat + "msdownload/update/software/svpk/2011/02/windows6.1-kb976932-x64_74865ef2562006e51d7f9333b4a8d45b7a749dab.exe", "74865ef2562006e51d7f9333b4a8d45b7a749dab", 947070088),
        new("KB3020369", "x64", 2, "Servicing stack update, April 2015", Cat + "d/msdownload/update/software/updt/2015/04/windows6.1-kb3020369-x64_5393066469758e619f21731fc31ff2d109595445.msu", "5393066469758e619f21731fc31ff2d109595445", 9575735),
        new("KB3125574", "x64", 2, "Convenience rollup, SP1 to April 2016", Cat + "d/msdownload/update/software/updt/2016/05/windows6.1-kb3125574-v4-x64_2dafb1d203c8964239af3048b5dd4b1264cd93b9.msu", "2dafb1d203c8964239af3048b5dd4b1264cd93b9", 500046015),
        new("KB4490628", "x64", 3, "Servicing stack update, March 2019", Cat + "c/msdownload/update/software/secu/2019/03/windows6.1-kb4490628-x64_d3de52d6987f7c8bdc2c015dca69eac96047c76e.msu", "d3de52d6987f7c8bdc2c015dca69eac96047c76e", 9543846),
        new("KB4474419", "x64", 3, "SHA-2 code signing support", Cat + "c/msdownload/update/software/secu/2019/09/windows6.1-kb4474419-v3-x64_b5614c6cea5cb4e198717789633dca16308ef79c.msu", "b5614c6cea5cb4e198717789633dca16308ef79c", 55853327),
        new("KB4536952", "x64", 4, "Servicing stack update, January 2020", Cat + "c/msdownload/update/software/secu/2020/01/windows6.1-kb4536952-x64_87f81056110003107fa0e0ec35a3b600ef300a14.msu", "87f81056110003107fa0e0ec35a3b600ef300a14", 9583079),
        new("KB4534310", "x64", 4, "Last monthly rollup, January 2020", Cat + "c/msdownload/update/software/secu/2020/01/windows6.1-kb4534310-x64_4dc78a6eeb14e2eac1ede7381f4a93658c8e2cdc.msu", "4dc78a6eeb14e2eac1ede7381f4a93658c8e2cdc", 329224110),

        new("KB976932", "x86", 1, "Service Pack 1", Cat + "msdownload/update/software/svpk/2011/02/windows6.1-kb976932-x86_c3516bc5c9e69fee6d9ac4f981f5b95977a8a2fa.exe", "c3516bc5c9e69fee6d9ac4f981f5b95977a8a2fa", 563934504),
        new("KB3020369", "x86", 2, "Servicing stack update, April 2015", Cat + "d/msdownload/update/software/updt/2015/04/windows6.1-kb3020369-x86_82e168117c23f7c479a97ee96c82af788d07452e.msu", "82e168117c23f7c479a97ee96c82af788d07452e", 4229968),
        new("KB3125574", "x86", 2, "Convenience rollup, SP1 to April 2016", Cat + "d/msdownload/update/software/updt/2016/05/windows6.1-kb3125574-v4-x86_ba1ff5537312561795cc04db0b02fbb0a74b2cbd.msu", "ba1ff5537312561795cc04db0b02fbb0a74b2cbd", 331377414),
        new("KB4490628", "x86", 3, "Servicing stack update, March 2019", Cat + "c/msdownload/update/software/secu/2019/03/windows6.1-kb4490628-x86_3cdb3df55b9cd7ef7fcb24fc4e237ea287ad0992.msu", "3cdb3df55b9cd7ef7fcb24fc4e237ea287ad0992", 4217422),
        new("KB4474419", "x86", 3, "SHA-2 code signing support", Cat + "c/msdownload/update/software/secu/2019/09/windows6.1-kb4474419-v3-x86_0f687d50402790f340087c576886501b3223bec6.msu", "0f687d50402790f340087c576886501b3223bec6", 35919018),
        new("KB4536952", "x86", 4, "Servicing stack update, January 2020", Cat + "d/msdownload/update/software/secu/2020/01/windows6.1-kb4536952-x86_f3b49481187651f64f13a0369c86ad7caa83b190.msu", "f3b49481187651f64f13a0369c86ad7caa83b190", 4224043),
        new("KB4534310", "x86", 4, "Last monthly rollup, January 2020", Cat + "c/msdownload/update/software/secu/2020/01/windows6.1-kb4534310-x86_887a5caab59437e8f23aa5a4608950455bb37537.msu", "887a5caab59437e8f23aa5a4608950455bb37537", 215140627),
    ];

    public const string ScriptName = "Install-Updates.cmd";
    public const string TaskName = "D7M Windows 7 updates";

    public static string NormArch(string? arch) => arch is "x86" ? "x86" : "x64";

    public static IReadOnlyList<Item> For(string arch, bool sp1) =>
        All.Where(x => x.Arch == NormArch(arch) && (sp1 || !x.IsSp1)).ToList();

    /// <summary>What the UI shows before downloading: each update and the pack size for both choices of SP1.</summary>
    public static object Info(string arch) => new
    {
        arch = NormArch(arch),
        items = For(arch, true).Select(x => new { kb = x.Kb, what = x.What, size = x.Size, sp1 = x.IsSp1 }),
        size = For(arch, true).Sum(x => x.Size),
        sizeNoSp1 = For(arch, false).Sum(x => x.Size),
    };

    /// <summary>The folder name the pack goes into, inside the folder the user picked.</summary>
    public static string FolderName(string arch) => $"D7M-Win7-Updates-{NormArch(arch)}";

    public sealed record Progress(string Kb, int Index, int Count, long Done, long Total);

    /// <summary>Downloads the pack into <paramref name="dir"/>, checks every file's SHA-1, and writes the install script.
    /// Files already there with the right hash are kept, so running it again only fetches what's missing.</summary>
    public static async Task BuildAsync(HttpClient http, string dir, string arch, bool sp1, Action<Progress> progress, CancellationToken ct = default)
    {
        var items = For(arch, sp1);
        Directory.CreateDirectory(dir);
        long total = items.Sum(x => x.Size), done = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var it = items[i];
            var path = Path.Combine(dir, it.FileName);
            progress(new(it.Kb, i, items.Count, done, total));
            if (!(File.Exists(path) && new FileInfo(path).Length == it.Size && await Sha1Async(path, ct) == it.Sha1))
            {
                var part = path + ".part";
                using (var res = await http.GetAsync(it.Url, HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    res.EnsureSuccessStatusCode();
                    await using var src = await res.Content.ReadAsStreamAsync(ct);
                    await using var dst = File.Create(part);
                    using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
                    var buf = new byte[1 << 16];
                    long got = 0, lastTick = 0;
                    int n;
                    while ((n = await src.ReadAsync(buf, ct)) > 0)
                    {
                        await dst.WriteAsync(buf.AsMemory(0, n), ct);
                        sha.AppendData(buf, 0, n);
                        got += n;
                        if (got - lastTick >= 1 << 20) { lastTick = got; progress(new(it.Kb, i, items.Count, done + got, total)); }
                    }
                    if (Convert.ToHexStringLower(sha.GetHashAndReset()) != it.Sha1)
                    {
                        dst.Close();
                        File.Delete(part);
                        throw new InvalidDataException($"{it.Kb} didn't match Microsoft's checksum. Try again.");
                    }
                }
                File.Move(part, path, overwrite: true);
            }
            done += it.Size;
        }
        // The other choice of SP1 may have left its file here; keep it, the script only installs what it lists.
        await File.WriteAllTextAsync(Path.Combine(dir, ScriptName), Script(arch, items), Encoding.ASCII, ct);
        await File.WriteAllTextAsync(Path.Combine(dir, "README.txt"), Readme(items), new UTF8Encoding(true), ct);
        progress(new("", items.Count, items.Count, total, total));
    }

    private static async Task<string> Sha1Async(string path, CancellationToken ct)
    {
        await using var f = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA1.HashDataAsync(f, ct));
    }

    /// <summary>The batch file that runs on Windows 7. It asks for administrator rights, copies the pack to the system
    /// drive (so the USB drive can come out), and installs one stage at a time. After a stage that installed something
    /// it restarts and carries on at the next sign-in through a scheduled task, which it deletes when it's done.
    /// Every run checks what's already installed, so running it again is always safe.</summary>
    public static string Script(string arch, IReadOnlyList<Item> items)
    {
        arch = NormArch(arch);
        var sb = new StringBuilder();
        void L(string s = "") => sb.Append(s).Append("\r\n");
        L("@echo off");
        L("setlocal EnableExtensions EnableDelayedExpansion");
        L("title D7M - Windows 7 updates");
        L("rem Made by D7M Services. Installs the final Windows 7 updates in this folder, in order,");
        L("rem restarting between stages. Running it again is safe: it skips what's already installed.");
        L();
        L("fltmc >nul 2>&1 && goto admin");
        L("if \"%~1\"==\"/elevated\" (echo Right-click this file and choose Run as administrator. & pause & exit /b 1)");
        L("echo Asking for administrator rights...");
        L("powershell -NoProfile -Command \"Start-Process -FilePath \\\"%~f0\\\" -ArgumentList '/elevated' -Verb RunAs\"");
        L("exit /b");
        L(":admin");
        L();
        L("ver | find \" 6.1.\" >nul || (echo This pack is for Windows 7 only. & pause & exit /b 1)");
        L("set \"OSARCH=x86\"");
        L("if /i \"%PROCESSOR_ARCHITECTURE%\"==\"AMD64\" set \"OSARCH=x64\"");
        L("if defined PROCESSOR_ARCHITEW6432 set \"OSARCH=x64\"");
        L($"if not \"%OSARCH%\"==\"{arch}\" (echo This pack is for {arch} Windows 7, and this PC runs %OSARCH%. & pause & exit /b 1)");
        L();
        L("set \"HOME=%SystemDrive%\\D7M-Win7-Updates\"");
        L("if /i not \"%~dp0\"==\"%HOME%\\\" (");
        L("  echo Copying the updates to %HOME% so the USB drive can be removed...");
        L("  robocopy \"%~dp0.\" \"%HOME%\" /E /NJH /NJS /NFL /NDL /NP >nul");
        L("  if errorlevel 8 (echo Copying failed. Check there's enough free space on %SystemDrive%. & pause & exit /b 1)");
        L($"  call \"%HOME%\\{ScriptName}\"");
        L("  exit /b");
        L(")");
        L("cd /d \"%HOME%\"");
        L("set \"LOG=%HOME%\\install-log.txt\"");
        L("echo.>>\"%LOG%\"");
        L("echo [%date% %time%] Started>>\"%LOG%\"");
        L("sc config wuauserv start= demand >nul 2>&1");
        L("net start wuauserv >nul 2>&1");
        L();
        L("echo Checking which updates are already installed...");
        L("(wmic qfe get hotfixid & dism /online /get-packages) >\"%TEMP%\\d7m-installed.txt\" 2>nul");
        L("set \"DID=\"");
        L("set \"FAILED=\"");
        L();
        var stages = items.GroupBy(x => x.Stage).OrderBy(g => g.Key).ToList();
        foreach (var g in stages)
        {
            L($"rem ---------- stage {g.Key}");
            foreach (var it in g)
                L(it.IsSp1 ? $"call :sp1 \"{it.FileName}\"" : $"call :msu {it.Kb} \"{it.FileName}\" \"{it.What}\"");
            L("if defined DID goto restart");
            L();
        }
        L("schtasks /delete /tn \"" + TaskName + "\" /f >nul 2>&1");
        L("echo [%date% %time%] Finished>>\"%LOG%\"");
        L("echo.");
        L("if defined FAILED (");
        L("  echo Done, but some updates didn't install. See %LOG%");
        L(") else (");
        L("  echo All done. Windows 7 has its final updates.");
        L(")");
        L("pause");
        L("exit /b");
        L();
        L(":restart");
        L($"schtasks /create /tn \"{TaskName}\" /tr \"%HOME%\\{ScriptName}\" /sc onlogon /rl highest /f <nul >nul 2>&1");
        L("echo [%date% %time%] Restarting to continue>>\"%LOG%\"");
        L("echo.");
        L("echo The PC restarts in 60 seconds and carries on after you sign in.");
        L($"echo If it doesn't, run %HOME%\\{ScriptName} again.");
        L("shutdown /r /t 60 /c \"D7M: restarting to continue the Windows 7 updates\"");
        L("timeout /t 55 >nul");
        L("exit /b");
        L();
        L(":sp1");
        L("ver | find \"7601\" >nul && (echo   Service Pack 1 is already installed & exit /b 0)");
        L("echo Installing Service Pack 1. This takes a while...");
        L("\"%~1\" /unattend /nodialog /norestart");
        L("call :result KB976932 !errorlevel!");
        L("exit /b 0");
        L();
        L(":msu");
        L("find /i \"%~1\" \"%TEMP%\\d7m-installed.txt\" >nul && (echo   %~1 is already installed & exit /b 0)");
        L("echo Installing %~1 - %~3...");
        L("wusa.exe \"%HOME%\\%~2\" /quiet /norestart");
        L("call :result %~1 !errorlevel!");
        L("exit /b 0");
        L();
        L(":result");
        L("if \"%~2\"==\"0\" (set \"DID=1\" & echo   Installed& echo %~1 installed>>\"%LOG%\" & exit /b 0)");
        L("if \"%~2\"==\"3010\" (set \"DID=1\" & echo   Installed, restart needed& echo %~1 installed>>\"%LOG%\" & exit /b 0)");
        L("if \"%~2\"==\"2359302\" (echo   Already installed& echo %~1 already installed>>\"%LOG%\" & exit /b 0)");
        L("if \"%~2\"==\"-2145124329\" (echo   Not needed on this PC& echo %~1 not applicable>>\"%LOG%\" & exit /b 0)");
        L("set \"FAILED=1\"");
        L("echo   Failed with code %~2");
        L("echo %~1 failed with code %~2>>\"%LOG%\"");
        L("exit /b 0");
        return sb.ToString();
    }

    private static string Readme(IReadOnlyList<Item> items)
    {
        var sb = new StringBuilder();
        sb.AppendLine("The final Windows 7 updates, saved by D7M Services");
        sb.AppendLine();
        sb.AppendLine("1. Copy this folder to the Windows 7 PC, or plug in the USB drive it's on.");
        sb.AppendLine($"2. Double-click {ScriptName} and allow it to make changes.");
        sb.AppendLine("3. Leave the PC alone. It restarts a few times and carries on after each sign-in.");
        sb.AppendLine();
        sb.AppendLine("Installed in this order (the PC restarts between groups):");
        foreach (var g in items.GroupBy(x => x.Stage))
        {
            foreach (var it in g) sb.AppendLine($"  {it.Kb}  {it.What}");
            sb.AppendLine();
        }
        sb.AppendLine("Every file comes from the Microsoft Update Catalog and was checked against Microsoft's SHA-1.");
        sb.AppendLine("Windows 7 support ended on 14 January 2020: these are the last updates it gets.");
        sb.AppendLine("Keep the PC off the internet, or use it only for programs that need Windows 7.");
        return sb.ToString();
    }
}

/// <summary>The one pack download that can run at a time, shared by the Windows and Linux bridges.</summary>
public static class Win7PackJob
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private static CancellationTokenSource? _cts;
    /// <summary>The folder of the last pack that finished, which "open" may show.</summary>
    public static string? LastDir { get; private set; }
    public static bool Busy => _cts != null;

    /// <summary>Saves the pack in a folder named for it inside <paramref name="parent"/> and returns that folder.
    /// Progress goes to <paramref name="emit"/> as {kb, i, n, done, total}.</summary>
    public static async Task<string> RunAsync(string parent, string arch, bool sp1, Action<object> emit)
    {
        if (_cts != null) throw new InvalidOperationException("The Windows 7 updates are already downloading.");
        var dir = Path.Combine(parent, Win7Pack.FolderName(arch));
        var need = Win7Pack.For(arch, sp1).Where(x => !(File.Exists(Path.Combine(dir, x.FileName)) && new FileInfo(Path.Combine(dir, x.FileName)).Length == x.Size)).Sum(x => x.Size);
        var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(parent))!).AvailableFreeSpace;
        if (free < need + (64L << 20))
            throw new IOException($"Not enough free space: the updates need {need / 1e9:0.0} GB and the drive has {free / 1e9:0.0} GB free.");
        _cts = new CancellationTokenSource();
        try
        {
            await Win7Pack.BuildAsync(Http, dir, arch, sp1, p => emit(new { kb = p.Kb, i = p.Index, n = p.Count, done = p.Done, total = p.Total }), _cts.Token);
            LastDir = dir;
            return dir;
        }
        finally { _cts.Dispose(); _cts = null; }
    }

    public static void Cancel() => _cts?.Cancel();
}

