namespace D7M.Core;

/// <summary>
/// Hands-free drivers: runs the PC maker's own update tool from its command line, then installs every
/// driver Windows Update offers. Only driver packages: BIOS and firmware stay with the user.
/// </summary>
public static class DriverAuto
{
    /// <summary>A maker whose tool can update drivers with no window. Target is what the "vendor" job carries.</summary>
    public record Vendor(string Target, string Label, string WingetId, string[] Exes);

    private static readonly string Pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static readonly string Pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

    private static readonly Vendor Dell = new("dell", "Dell Command | Update", "Dell.CommandUpdate",
        [Path.Combine(Pf, @"Dell\CommandUpdate\dcu-cli.exe"), Path.Combine(Pf86, @"Dell\CommandUpdate\dcu-cli.exe")]);
    private static readonly Vendor Lenovo = new("lenovo", "Lenovo System Update", "Lenovo.SystemUpdate",
        [Path.Combine(Pf86, @"Lenovo\System Update\tvsu.exe"), Path.Combine(Pf, @"Lenovo\System Update\tvsu.exe")]);
    // HP Support Assistant has no command line, so hands-free uses HP Image Assistant (business models).
    private static readonly Vendor Hp = new("hp", "HP Image Assistant", "HP.ImageAssistant",
        [@"C:\SWSetup\HPImageAssistant\HPImageAssistant.exe"]);

    /// <summary>The tool for this PC, or null when the maker has none that runs silently (custom builds, Acer, ...).</summary>
    public static Vendor? For(HwInfo hw)
    {
        var bv = hw.BoardVendor;
        if (bv.StartsWith("Dell", StringComparison.OrdinalIgnoreCase)) return Dell;
        if (bv.StartsWith("Lenovo", StringComparison.OrdinalIgnoreCase)) return Lenovo;
        if (bv.Equals("HP", StringComparison.OrdinalIgnoreCase) || bv.StartsWith("HP ", StringComparison.OrdinalIgnoreCase) || bv.Contains("Hewlett", StringComparison.OrdinalIgnoreCase)) return Hp;
        return null;
    }

    private static Vendor ByTarget(string target) => target switch
    {
        "dell" => Dell, "lenovo" => Lenovo, "hp" => Hp,
        _ => throw new Exception($"Unknown maker tool: {target}"),
    };

    private static string? FindExe(Vendor v) => v.Exes.FirstOrDefault(File.Exists);

    /// <summary>Installs the maker's tool when missing, then lets it install the drivers it finds.</summary>
    public static async Task RunVendorAsync(string target, InstallCtx ctx)
    {
        var v = ByTarget(target);
        var exe = FindExe(v);
        if (exe == null)
        {
            Log.Info($"Installing {v.Label} first");
            await Winget.InstallAsync(v.WingetId, new InstallCtx
            {
                AppId = ctx.AppId, Ct = ctx.Ct, Options = ctx.Options,
                Report = (phase, p, d, g, t, s) => ctx.Install(p * 0.2, v.Label),
            });
            exe = FindExe(v) ?? throw new Exception($"{v.Label} was installed but its program was not found");
        }
        ctx.Install(20, v.Label);
        var log = Path.Combine(Paths.Logs, $"drivers-{target}-{DateTime.Now:yyyyMMdd-HHmmss}");
        switch (target)
        {
            case "dell": await DellAsync(exe, log, ctx); break;
            case "lenovo": await LenovoAsync(exe, ctx); break;
            case "hp": await HpAsync(exe, log, ctx); break;
        }
        ctx.Install(100, null);
    }

    private static async Task DellAsync(string exe, string log, InstallCtx ctx)
    {
        var code = await Proc.RunEstimatedAsync(exe,
            $"/applyUpdates -silent -updateType=driver -reboot=disable -outputLog=\"{log}.log\"",
            600, (p, _) => ctx.Install(20 + p * 0.8, "Dell Command | Update"), ct: ctx.Ct);
        // 0 done, 1 done and needs a restart, 5 a restart is pending first, 500 nothing to install.
        switch (code)
        {
            case 0 or 500: break;
            case 1 or 5: ctx.RebootNeeded = true; break;
            case 3 or 4 or 7: throw new Exception($"Dell Command | Update does not support this PC (code {code})");
            default: throw new Exception($"Dell Command | Update exited with code {code}");
        }
    }

    private static async Task LenovoAsync(string exe, InstallCtx ctx)
    {
        // Package type 2 is drivers. tvsu.exe hands the work to Tvsukernel.exe and returns, so wait for that too.
        await Proc.RunEstimatedAsync(exe,
            "/CM -search R -action INSTALL -packagetypes 2 -includerebootpackages 1,3,4 -noicon -nolicense -noreboot",
            30, (p, _) => ctx.Install(20 + p * 0.1, "Lenovo System Update"), ct: ctx.Ct);
        var started = DateTime.Now;
        while (System.Diagnostics.Process.GetProcessesByName("Tvsukernel").Length > 0)
        {
            if (DateTime.Now - started > TimeSpan.FromMinutes(90)) throw new Exception("Lenovo System Update did not finish within 90 minutes");
            var mins = (DateTime.Now - started).TotalMinutes;
            ctx.Install(30 + 65 * (1 - Math.Exp(-mins / 10)), "Lenovo System Update");
            await Task.Delay(5000, ctx.Ct);
        }
    }

    private static async Task HpAsync(string exe, string log, InstallCtx ctx)
    {
        var code = await Proc.RunEstimatedAsync(exe,
            $"/Operation:Analyze /Action:Install /Selection:All /Category:Drivers /Silent /AutoCleanup /ReportFolder:\"{log}\" /SoftpaqDownloadFolder:\"{Path.Combine(Paths.Downloads, "hpia")}\"",
            900, (p, _) => ctx.Install(20 + p * 0.8, "HP Image Assistant"), ct: ctx.Ct);
        // 0 done, 256 nothing to install, 3010 done and needs a restart, 4096 model not supported.
        switch (code)
        {
            case 0 or 256 or 257: break;
            case 3010: ctx.RebootNeeded = true; break;
            case 4096: throw new Exception("HP Image Assistant does not support this model. Use HP Support Assistant from the Drivers page");
            default: throw new Exception($"HP Image Assistant exited with code {code}");
        }
    }
}
