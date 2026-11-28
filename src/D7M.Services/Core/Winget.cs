using System.Text.Json;
using System.Text.RegularExpressions;

namespace D7M.Core;

public record WingetHit(string Name, string Id, string? Version, string Source);
public record CustomApp(string Id, string Name, string Source = "winget");

/// <summary>Windows Package Manager: extra apps the user adds, and some driver tools.</summary>
public static class Winget
{
    public static readonly List<CustomApp> Suggested = new()
    {
        new("Google.Chrome", "Google Chrome"), new("Microsoft.VisualStudioCode", "Visual Studio Code"), new("7zip.7zip", "7-Zip"),
        new("RARLab.WinRAR", "WinRAR"), new("VideoLAN.VLC", "VLC media player"), new("OBSProject.OBSStudio", "OBS Studio"),
        new("Notepad++.Notepad++", "Notepad++"), new("Postman.Postman", "Postman"), new("Docker.DockerDesktop", "Docker Desktop"),
        new("Spotify.Spotify", "Spotify"),
    };

    private static HashSet<string> _installed = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string?> _versions = new(StringComparer.OrdinalIgnoreCase);

    public static string Exe()
    {
        var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
        return File.Exists(p) ? p : "winget.exe";
    }

    public static bool IsInstalled(string id) => _installed.Contains(id);
    public static string? VersionOf(string id) => _versions.TryGetValue(id, out var v) ? v : null;

    /// <summary>Refreshes the list of winget-installed packages (winget export is the only stable machine-readable list).</summary>
    public static async Task RefreshAsync()
    {
        var file = Path.Combine(Path.GetTempPath(), $"d7m-winget-{Guid.NewGuid():N}.json");
        try
        {
            await Shell.RunAsync(Exe(), $"export -o \"{file}\" --include-versions --accept-source-agreements --disable-interactivity", timeoutMs: 90_000);
            if (!File.Exists(file)) return;
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(file));
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var vers = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var src in doc.RootElement.GetProperty("Sources").EnumerateArray())
                foreach (var p in src.GetProperty("Packages").EnumerateArray())
                {
                    var id = p.GetProperty("PackageIdentifier").GetString()!;
                    set.Add(id);
                    vers[id] = p.TryGetProperty("Version", out var v) ? v.GetString() : null;
                }
            _installed = set; _versions = vers;
        }
        catch (Exception ex) { Log.Warn("winget list unavailable: " + ex.Message); }
        finally { try { File.Delete(file); } catch { } }
    }

    public static async Task<List<WingetHit>> SearchAsync(string query)
    {
        query = Regex.Replace(query ?? "", "[\"&|<>^]", "").Trim();
        if (query.Length < 2) return new();
        var (_, output) = await Shell.RunAsync(Exe(), $"search \"{query}\" --source winget --count 30 --accept-source-agreements --disable-interactivity", timeoutMs: 60_000);
        var lines = output.Replace("\r", "").Split('\n');
        var hi = Array.FindIndex(lines, l => Regex.IsMatch(l, @"\bId\b") && Regex.IsMatch(l, @"\bVersion\b"));
        if (hi < 0) return new();
        var header = lines[hi];
        // The header may follow a progress spinner on the same line; take the part from "Name".
        var start = header.LastIndexOf("Name", StringComparison.Ordinal);
        if (start > 0) header = header[start..];
        int cId = header.IndexOf("Id", StringComparison.Ordinal), cVer = header.IndexOf("Version", StringComparison.Ordinal);
        int cMatch = header.IndexOf("Match", StringComparison.Ordinal), cSrc = header.IndexOf("Source", StringComparison.Ordinal);
        var list = new List<WingetHit>();
        foreach (var raw in lines.Skip(hi + 2))
        {
            var l = raw.TrimEnd();
            if (l.Length < cVer || string.IsNullOrWhiteSpace(l)) continue;
            string Col(int a, int b) => a < 0 || a >= l.Length ? "" : l.Substring(a, Math.Max(0, Math.Min(b < 0 ? l.Length : b, l.Length) - a)).Trim();
            var name = Col(0, cId); var id = Col(cId, cVer);
            var ver = Col(cVer, cMatch > 0 ? cMatch : cSrc);
            if (id.Length == 0 || id.Contains(' ')) continue;
            list.Add(new WingetHit(name.TrimEnd('…'), id, ver, "winget"));
        }
        return list;
    }

    public static async Task InstallAsync(string id, InstallCtx ctx)
    {
        var source = id.Contains('.') ? "winget" : "msstore";
        ctx.Install(1, "winget");
        var code = await Proc.RunEstimatedAsync(Exe(),
            $"install --id {id} -e --source {source} --silent --accept-package-agreements --accept-source-agreements --disable-interactivity",
            180, (p, _) => ctx.Install(p, "winget"), ct: ctx.Ct);
        // 0x8A15002B: already installed and no newer version. 0x8A150109: installed, restart needed.
        if (code == unchecked((int)0x8A150109)) ctx.RebootNeeded = true;
        else if (code != 0 && code != unchecked((int)0x8A15002B)) throw new Exception($"winget exited with 0x{code:X8}");
        _installed.Add(id);
    }

    public static AppDef ToAppDef(CustomApp c) => new()
    {
        Id = "w:" + c.Id, Name = c.Name, Icon = "ti-package", Kind = "winget", Source = c.Id, EstimateMb = 80, Custom = true,
        Detect = () => IsInstalled(c.Id) ? new Detected(true, VersionOf(c.Id)) : new Detected(false),
        Install = ctx => InstallAsync(c.Id, ctx),
    };
}
