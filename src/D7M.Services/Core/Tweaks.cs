using System.Text.Json;
using Microsoft.Win32;

namespace D7M.Core;

public record TweakView(string Id, string Group, bool On, bool NeedsExplorer, bool NeedsSignOut);
public record BloatView(string Id, string Name, bool Installed);

/// <summary>Reversible Windows settings plus optional removal of preinstalled apps.</summary>
public static class Tweaks
{
    private record Tweak(string Id, string Group, Func<bool> Get, Action<bool> Set, bool Explorer = false, bool SignOut = false);

    private const string Adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string ClassicMenu = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
    private const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";

    private static int? GetDword(RegistryKey root, string path, string name)
    {
        using var k = root.OpenSubKey(path);
        return k?.GetValue(name) is int v ? v : null;
    }
    private static void SetDword(RegistryKey root, string path, string name, int v)
    {
        using var k = root.CreateSubKey(path, true);
        k.SetValue(name, v, RegistryValueKind.DWord);
    }
    private static string? GetStr(RegistryKey root, string path, string name)
    {
        using var k = root.OpenSubKey(path);
        return k?.GetValue(name) as string;
    }
    private static void SetStr(RegistryKey root, string path, string name, string v)
    {
        using var k = root.CreateSubKey(path, true);
        k.SetValue(name, v, RegistryValueKind.String);
    }

    private static readonly RegistryKey U = Registry.CurrentUser, M = Registry.LocalMachine;

    private static readonly List<Tweak> All = new()
    {
        new("extensions", "explorer", () => GetDword(U, Adv, "HideFileExt") == 0, on => SetDword(U, Adv, "HideFileExt", on ? 0 : 1), Explorer: true),
        new("hidden", "explorer", () => GetDword(U, Adv, "Hidden") == 1, on => SetDword(U, Adv, "Hidden", on ? 1 : 2), Explorer: true),
        new("classicMenu", "explorer", () => Registry.CurrentUser.OpenSubKey(ClassicMenu + @"\InprocServer32") != null,
            on => { if (on) { using var k = U.CreateSubKey(ClassicMenu + @"\InprocServer32", true); k.SetValue("", ""); } else U.DeleteSubKeyTree(ClassicMenu, false); }, Explorer: true),
        new("taskbarLeft", "explorer", () => GetDword(U, Adv, "TaskbarAl") == 0, on => SetDword(U, Adv, "TaskbarAl", on ? 0 : 1)),
        new("noWebSearch", "explorer", () => GetDword(U, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions") == 1,
            on => SetDword(U, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", on ? 1 : 0), Explorer: true),
        new("darkMode", "look", () => GetDword(U, Personalize, "AppsUseLightTheme") == 0,
            on => { SetDword(U, Personalize, "AppsUseLightTheme", on ? 0 : 1); SetDword(U, Personalize, "SystemUsesLightTheme", on ? 0 : 1); }),
        new("gameMode", "gaming", () => GetDword(U, @"Software\Microsoft\GameBar", "AutoGameModeEnabled") != 0, on => SetDword(U, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", on ? 1 : 0)),
        new("mouseAccel", "gaming", () => GetStr(U, @"Control Panel\Mouse", "MouseSpeed") == "0",
            on => { SetStr(U, @"Control Panel\Mouse", "MouseSpeed", on ? "0" : "1"); SetStr(U, @"Control Panel\Mouse", "MouseThreshold1", on ? "0" : "6"); SetStr(U, @"Control Panel\Mouse", "MouseThreshold2", on ? "0" : "10"); }, SignOut: true),
        new("highPerf", "gaming", () => ActivePlan() == HighPerf, on => SetPlan(on ? HighPerf : Balanced)),
        new("longPaths", "dev", () => GetDword(M, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled") == 1,
            on => SetDword(M, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", on ? 1 : 0)),
        new("devMode", "dev", () => GetDword(M, @"SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock", "AllowDevelopmentWithoutDevLicense") == 1,
            on => SetDword(M, @"SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock", "AllowDevelopmentWithoutDevLicense", on ? 1 : 0)),
    };

    private static string? ActivePlan()
    {
        var (_, o) = Shell.RunSync("powercfg.exe", "/getactivescheme");
        var m = System.Text.RegularExpressions.Regex.Match(o, @"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}");
        return m.Success ? m.Value : null;
    }
    private static void SetPlan(string guid)
    {
        var (code, _) = Shell.RunSync("powercfg.exe", $"/setactive {guid}");
        if (code != 0 && guid == HighPerf)
        {
            // Some PCs hide the High performance plan; restore it from the template first.
            Shell.RunSync("powercfg.exe", $"-duplicatescheme {HighPerf} {HighPerf}");
            Shell.RunSync("powercfg.exe", $"/setactive {guid}");
        }
    }

    public static List<TweakView> List() => All.Select(t =>
    {
        bool on; try { on = t.Get(); } catch { on = false; }
        return new TweakView(t.Id, t.Group, on, t.Explorer, t.SignOut);
    }).ToList();

    public static void Set(string id, bool on)
    {
        var t = All.First(x => x.Id == id);
        t.Set(on);
        Log.Info($"Windows tweak {id}: {(on ? "on" : "off")}");
    }

    public static void RestartExplorer()
    {
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("explorer")) { try { p.Kill(); } catch { } }
        Thread.Sleep(800);
        if (System.Diagnostics.Process.GetProcessesByName("explorer").Length == 0)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { UseShellExecute = true });
        Log.Info("File Explorer restarted");
    }

    // ---------- preinstalled apps ----------
    private static readonly (string id, string name)[] Bloat =
    {
        ("Microsoft.BingNews", "News"), ("Microsoft.BingWeather", "Weather"), ("Microsoft.GetHelp", "Get Help"), ("Microsoft.Getstarted", "Tips"),
        ("Microsoft.MicrosoftSolitaireCollection", "Solitaire Collection"), ("Microsoft.People", "People"), ("Microsoft.WindowsFeedbackHub", "Feedback Hub"),
        ("Microsoft.WindowsMaps", "Maps"), ("Microsoft.PowerAutomateDesktop", "Power Automate"), ("Clipchamp.Clipchamp", "Clipchamp"),
        ("Microsoft.Todos", "Microsoft To Do"), ("Microsoft.MicrosoftOfficeHub", "Microsoft 365 (Office) hub"), ("Microsoft.549981C3F5F10", "Cortana"),
        ("Microsoft.BingSearch", "Bing Search"), ("MicrosoftCorporationII.MicrosoftFamily", "Family"), ("Microsoft.YourPhone", "Phone Link"),
    };

    public static async Task<List<BloatView>> BloatAsync()
    {
        var (_, o) = await Shell.RunAsync("powershell.exe", "-NoProfile -NonInteractive -Command \"Get-AppxPackage | Select-Object -ExpandProperty Name | ConvertTo-Json -Compress\"", timeoutMs: 60_000);
        var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try { foreach (var e in JsonDocument.Parse(o.Trim()).RootElement.EnumerateArray()) installed.Add(e.GetString()!); } catch { }
        return Bloat.Select(b => new BloatView(b.id, b.name, installed.Contains(b.id))).Where(b => b.Installed).ToList();
    }

    public static async Task RemoveBloatAsync(IEnumerable<string> ids)
    {
        foreach (var id in ids.Where(i => Bloat.Any(b => b.id == i)))
        {
            var (code, o) = await Shell.RunAsync("powershell.exe", $"-NoProfile -NonInteractive -Command \"Get-AppxPackage -Name '{id}' | Remove-AppxPackage -ErrorAction Stop\"", timeoutMs: 120_000);
            if (code == 0) Log.Ok($"Removed {id}");
            else Log.Warn($"Couldn't remove {id}: {o.Trim().Split('\n').FirstOrDefault()}");
        }
    }
}
