using System.Text.Json;
using Microsoft.Win32;

namespace D7M.Core;

public record TweakView(string Id, string Group, bool On, bool NeedsExplorer, bool NeedsSignOut, bool NeedsRestart);
public record BloatView(string Id, string Name, bool Installed);

/// <summary>Reversible Windows settings plus optional removal of preinstalled apps.</summary>
public static class Tweaks
{
    private record Tweak(string Id, string Group, Func<bool> Get, Action<bool> Set, bool Explorer = false, bool SignOut = false, bool Restart = false);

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

    private static void DelValue(RegistryKey root, string path, string name)
    {
        using var k = root.OpenSubKey(path, true);
        k?.DeleteValue(name, false);
    }
    // A switch that writes one DWORD: onValue when on, and when off either offValue or (null) removes it so Windows' default applies.
    private static Tweak Dw(string id, string group, RegistryKey root, string path, string name, int onValue, int? offValue,
        bool explorer = false, bool signOut = false, bool restart = false) =>
        new(id, group, () => GetDword(root, path, name) == onValue,
            on => { if (on) SetDword(root, path, name, onValue); else if (offValue is int v) SetDword(root, path, name, v); else DelValue(root, path, name); },
            explorer, signOut, restart);

    private static readonly RegistryKey U = Registry.CurrentUser, M = Registry.LocalMachine;
    private const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    // Tips, "fun facts", suggested apps and ads in Start, Settings and on the lock screen.
    private static readonly string[] Suggestions = { "SubscribedContent-338387Enabled", "SubscribedContent-338388Enabled", "SubscribedContent-338389Enabled",
        "SubscribedContent-353694Enabled", "SubscribedContent-353696Enabled", "SystemPaneSuggestionsEnabled", "SoftLandingEnabled", "RotatingLockScreenOverlayEnabled" };

    private static readonly List<Tweak> All = new()
    {
        // File Explorer
        new("extensions", "explorer", () => GetDword(U, Adv, "HideFileExt") == 0, on => SetDword(U, Adv, "HideFileExt", on ? 0 : 1), Explorer: true),
        new("hidden", "explorer", () => GetDword(U, Adv, "Hidden") == 1, on => SetDword(U, Adv, "Hidden", on ? 1 : 2), Explorer: true),
        new("classicMenu", "explorer", () => Registry.CurrentUser.OpenSubKey(ClassicMenu + @"\InprocServer32") != null,
            on => { if (on) { using var k = U.CreateSubKey(ClassicMenu + @"\InprocServer32", true); k.SetValue("", ""); } else U.DeleteSubKeyTree(ClassicMenu, false); }, Explorer: true),
        Dw("openThisPc", "explorer", U, Adv, "LaunchTo", 1, null),
        new("noRecent", "explorer", () => GetDword(U, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent") == 0,
            on => { foreach (var n in new[] { "ShowRecent", "ShowFrequent" }) if (on) SetDword(U, @"Software\Microsoft\Windows\CurrentVersion\Explorer", n, 0); else DelValue(U, @"Software\Microsoft\Windows\CurrentVersion\Explorer", n); }, Explorer: true),
        Dw("fullPath", "explorer", U, @"Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState", "FullPath", 1, 0, explorer: true),
        Dw("compact", "explorer", U, Adv, "UseCompactMode", 1, 0, explorer: true),
        new("noGrouping", "explorer", () => FolderGrouping.IsOn(U), on => FolderGrouping.Set(U, M, on), Explorer: true),

        // Taskbar and Start
        new("taskbarLeft", "taskbar", () => GetDword(U, Adv, "TaskbarAl") == 0, on => SetDword(U, Adv, "TaskbarAl", on ? 0 : 1)),
        Dw("hideSearch", "taskbar", U, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", 0, 1),
        Dw("hideTaskView", "taskbar", U, Adv, "ShowTaskViewButton", 0, 1),
        Dw("noWidgets", "taskbar", M, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0, null, explorer: true),
        Dw("endTask", "taskbar", U, Adv + @"\TaskbarDeveloperSettings", "TaskbarEndTask", 1, 0),
        Dw("clockSeconds", "taskbar", U, Adv, "ShowSecondsInSystemClock", 1, 0, explorer: true),
        new("noStartRecs", "taskbar", () => GetDword(U, Adv, "Start_TrackDocs") == 0,
            on => { SetDword(U, Adv, "Start_TrackDocs", on ? 0 : 1); SetDword(U, Adv, "Start_IrisRecommendations", on ? 0 : 1); }),
        Dw("noWebSearch", "taskbar", U, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, 0, explorer: true),

        // Look
        new("darkMode", "look", () => GetDword(U, Personalize, "AppsUseLightTheme") == 0,
            on => { SetDword(U, Personalize, "AppsUseLightTheme", on ? 0 : 1); SetDword(U, Personalize, "SystemUsesLightTheme", on ? 0 : 1); }),
        Dw("noTransparency", "look", U, Personalize, "EnableTransparency", 0, 1),
        Dw("accentTitle", "look", U, @"Software\Microsoft\Windows\DWM", "ColorPrevalence", 1, 0),

        // Privacy
        new("noAds", "privacy", () => Suggestions.All(n => GetDword(U, Cdm, n) == 0),
            on => { foreach (var n in Suggestions) SetDword(U, Cdm, n, on ? 0 : 1); }),
        Dw("noAdId", "privacy", U, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0, 1),
        Dw("minTelemetry", "privacy", M, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0, null),
        new("noCopilot", "privacy", () => GetDword(U, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot") == 1,
            on => { if (on) SetDword(U, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1); else DelValue(U, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    SetDword(U, Adv, "ShowCopilotButton", on ? 0 : 1); }, Explorer: true),
        Dw("noRecall", "privacy", M, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, null),

        // System
        Dw("clipHistory", "system", U, @"Software\Microsoft\Clipboard", "EnableClipboardHistory", 1, 0),
        Dw("storageSense", "system", U, @"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy", "01", 1, 0),
        Dw("noFastStartup", "system", M, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0, 1),
        new("noHibernate", "system", () => GetDword(M, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled") == 0,
            on => Shell.RunSync("powercfg.exe", on ? "/hibernate off" : "/hibernate on")),
        Dw("noAutoReboot", "system", M, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", 1, null),
        new("numLock", "system", () => GetStr(Registry.Users, @".DEFAULT\Control Panel\Keyboard", "InitialKeyboardIndicators") == "2",
            on => { SetStr(Registry.Users, @".DEFAULT\Control Panel\Keyboard", "InitialKeyboardIndicators", on ? "2" : "0"); SetStr(U, @"Control Panel\Keyboard", "InitialKeyboardIndicators", on ? "2" : "0"); }),

        // Gaming
        new("gameMode", "gaming", () => GetDword(U, @"Software\Microsoft\GameBar", "AutoGameModeEnabled") != 0, on => SetDword(U, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", on ? 1 : 0)),
        new("noGameDvr", "gaming", () => GetDword(U, @"System\GameConfigStore", "GameDVR_Enabled") == 0,
            on => { SetDword(U, @"System\GameConfigStore", "GameDVR_Enabled", on ? 0 : 1); SetDword(U, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", on ? 0 : 1); }),
        Dw("hags", "gaming", M, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, 1, restart: true),
        new("mouseAccel", "gaming", () => GetStr(U, @"Control Panel\Mouse", "MouseSpeed") == "0",
            on => { SetStr(U, @"Control Panel\Mouse", "MouseSpeed", on ? "0" : "1"); SetStr(U, @"Control Panel\Mouse", "MouseThreshold1", on ? "0" : "6"); SetStr(U, @"Control Panel\Mouse", "MouseThreshold2", on ? "0" : "10"); }, SignOut: true),
        new("noStickyKeys", "gaming", () => GetStr(U, @"Control Panel\Accessibility\StickyKeys", "Flags") == "506",
            on => SetStr(U, @"Control Panel\Accessibility\StickyKeys", "Flags", on ? "506" : "510"), SignOut: true),
        new("highPerf", "gaming", () => ActivePlan() == HighPerf, on => SetPlan(on ? HighPerf : Balanced)),

        // Development
        new("longPaths", "dev", () => GetDword(M, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled") == 1,
            on => SetDword(M, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", on ? 1 : 0)),
        new("devMode", "dev", () => GetDword(M, @"SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock", "AllowDevelopmentWithoutDevLicense") == 1,
            on => SetDword(M, @"SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock", "AllowDevelopmentWithoutDevLicense", on ? 1 : 0)),
        new("psScripts", "dev", () => GetStr(U, @"Software\Microsoft\PowerShell\1\ShellIds\Microsoft.PowerShell", "ExecutionPolicy") == "RemoteSigned",
            on => { if (on) SetStr(U, @"Software\Microsoft\PowerShell\1\ShellIds\Microsoft.PowerShell", "ExecutionPolicy", "RemoteSigned"); else DelValue(U, @"Software\Microsoft\PowerShell\1\ShellIds\Microsoft.PowerShell", "ExecutionPolicy"); }),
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
        return new TweakView(t.Id, t.Group, on, t.Explorer, t.SignOut, t.Restart);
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
        // Windows open until now may have saved their grouping again after the switch was turned on.
        try { if (FolderGrouping.IsOn(U)) FolderGrouping.ClearSaved(U); } catch (Exception ex) { Log.Warn($"Folder grouping: {ex.Message}"); }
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
