using System.Text.Json;

namespace D7M.Core;

/// <summary>Language packages for Atom and Pulsar.</summary>
public static class EditorPackages
{
    public record Pkg(string Id, string Name, string Package, bool PulsarCore = false, string Group = "langs");

    public static readonly string[] Core =
        { "JavaScript", "TypeScript", "Python", "PHP", "HTML", "CSS", "C / C++", "C#", "Java", "Go", "Ruby", "SQL", "Shell", "JSON", "YAML", "Markdown" };

    public static readonly List<Pkg> All = new()
    {
        new("lua", "Lua", "language-lua"), new("rust", "Rust", "language-rust", true), new("kotlin", "Kotlin", "language-kotlin"),
        new("dart", "Dart", "language-dart"), new("swift", "Swift", "language-swift"), new("vue", "Vue", "language-vue"),
        new("svelte", "Svelte", "language-svelte"), new("blade", "Laravel Blade", "language-blade"), new("ps", "PowerShell", "language-powershell"),
        new("bat", "Batch / CMD", "language-batch"), new("docker", "Dockerfile", "language-docker"), new("gql", "GraphQL", "language-graphql"),
        new("env", ".env", "language-dotenv"), new("apache", "Apache config", "language-apache"), new("nginx", "Nginx", "language-nginx"),
        new("ini", "INI", "language-ini"), new("glsl", "GLSL shaders", "language-glsl"), new("r", "R", "language-r"),
        new("elixir", "Elixir", "language-elixir"), new("haskell", "Haskell", "language-haskell"),
        new("emmet", "Emmet", "emmet", Group: "tools"), new("icons", "File icons", "file-icons", Group: "tools"),
        new("minimap", "Minimap", "minimap", Group: "tools"), new("hl", "Highlight selected", "highlight-selected", Group: "tools"),
        new("pig", "Color preview", "pigments", Group: "tools"), new("lint", "Linter", "linter", Group: "tools"),
        new("autoclose", "Auto close HTML", "autoclose-html", Group: "tools"), new("paths", "Path autocomplete", "autocomplete-paths", Group: "tools"),
    };

    public static readonly Dictionary<string, string[]> Presets = new()
    {
        ["popular"] = new[] { "lua", "rust", "kotlin", "dart", "vue", "blade", "ps", "docker", "env", "apache", "emmet", "icons", "minimap", "lint" },
        ["web"] = new[] { "vue", "svelte", "blade", "gql", "env", "apache", "nginx", "docker", "emmet", "icons", "pig", "autoclose", "paths" },
        ["game"] = new[] { "lua", "glsl", "rust", "ps", "bat", "icons", "minimap", "hl" },
    };

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string PackagesDir(string app) => Path.Combine(Home, app == "atom" ? ".atom" : ".pulsar", "packages");

    public static string? PulsarExe()
    {
        var c = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Pulsar\Pulsar.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Pulsar\Pulsar.exe"),
        };
        return c.FirstOrDefault(File.Exists);
    }

    private static string? Ppm()
    {
        var exe = PulsarExe();
        if (exe == null) return null;
        var p = Path.Combine(Path.GetDirectoryName(exe)!, @"resources\app\ppm\bin\ppm.cmd");
        return File.Exists(p) ? p : null;
    }

    private static string? Apm()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "atom");
        if (!Directory.Exists(root)) return null;
        return Directory.GetDirectories(root, "app-*").OrderByDescending(d => d)
            .Select(d => Path.Combine(d, @"resources\app\apm\bin\apm.cmd")).FirstOrDefault(File.Exists);
    }

    public static List<string> Installed(string app)
    {
        var d = PackagesDir(app);
        return Directory.Exists(d) ? Directory.GetDirectories(d).Select(Path.GetFileName).Where(n => n != null).Select(n => n!).ToList() : new();
    }

    /// <summary>Installs the packages listed in ctx options ("pkgs": [package names]). Missing list means the popular preset.</summary>
    public static async Task InstallAsync(string app, InstallCtx ctx)
    {
        var names = new List<string>();
        if (ctx.Options.ValueKind == JsonValueKind.Object && ctx.Options.TryGetProperty("pkgs", out var arr))
            names.AddRange(arr.EnumerateArray().Select(e => e.GetString()!).Where(n => All.Any(p => p.Package == n)));
        else
            names.AddRange(All.Where(p => Presets["popular"].Contains(p.Id) && !(app == "pulsar" && p.PulsarCore)).Select(p => p.Package));
        var have = Installed(app);
        names = names.Where(n => !have.Contains(n, StringComparer.OrdinalIgnoreCase)).Distinct().ToList();
        if (names.Count == 0) return;

        var failed = new List<string>();
        for (int i = 0; i < names.Count; i++)
        {
            var n = names[i];
            ctx.Pkg(i * 100.0 / names.Count, $"{n}|{i + 1}|{names.Count}");
            try
            {
                if (app == "pulsar") await PulsarInstall(n, ctx.Ct);
                else await AtomInstall(n, ctx.Ct);
                Log.Ok($"{(app == "pulsar" ? "Pulsar" : "Atom")}: {n} installed");
            }
            catch (Exception ex)
            {
                failed.Add(n);
                Log.Warn($"{n} didn't install: {ex.Message}");
            }
        }
        ctx.Pkg(100, null);
        if (failed.Count == names.Count) throw new Exception("None of the packages installed. Check the Activity log.");
    }

    private static async Task PulsarInstall(string name, CancellationToken ct)
    {
        var ppm = Ppm() ?? throw new Exception("ppm wasn't found next to Pulsar");
        var (code, output) = await Shell.RunAsync("cmd.exe", $"/c \"\"{ppm}\" install {name} --no-color\"", ct: ct, timeoutMs: 300_000);
        if (code != 0) throw new Exception(Last(output));
    }

    /// <summary>Atom's registry is gone, so fetch the package source from GitHub (via Pulsar's registry metadata).</summary>
    private static async Task AtomInstall(string name, CancellationToken ct)
    {
        using var meta = await Net.GetJsonAsync($"https://api.pulsar-edit.dev/api/packages/{name}", ct);
        var repo = meta.RootElement.TryGetProperty("repository", out var r) && r.TryGetProperty("url", out var u) ? u.GetString() : null;
        if (repo == null) throw new Exception("no source repository listed");
        repo = repo.Replace("git+", "").Replace(".git", "").TrimEnd('/');
        var slug = new Uri(repo).AbsolutePath.Trim('/');
        var zip = Path.Combine(Paths.Downloads, "atom-packages", name + ".zip");
        await Downloader.DownloadAsync($"https://codeload.github.com/{slug}/zip/HEAD", zip, (_, _, _) => { }, ct);
        var tmp = Path.Combine(Path.GetTempPath(), "D7M-atom-" + name);
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        Zip.Extract(zip, tmp, _ => { });
        var src = Directory.GetDirectories(tmp).First();
        var dest = Path.Combine(PackagesDir("atom"), name);
        Directory.CreateDirectory(PackagesDir("atom"));
        if (Directory.Exists(dest)) Directory.Delete(dest, true);
        Directory.Move(src, dest);
        try { Directory.Delete(tmp, true); } catch { }
        // Packages with npm dependencies need them installed; grammar-only packages have none.
        using var pkg = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(dest, "package.json"), ct));
        if (pkg.RootElement.TryGetProperty("dependencies", out var deps) && deps.EnumerateObject().Any())
        {
            var apm = Apm();
            if (apm == null) { Log.Warn($"{name}: apm not found, dependencies not installed"); return; }
            var (code, output) = await Shell.RunAsync("cmd.exe", $"/c \"\"{apm}\" install --production --no-color\"", dest, ct, 300_000);
            if (code != 0) throw new Exception(Last(output));
        }
    }

    private static string Last(string output) => output.Trim().Split('\n').LastOrDefault()?.Trim() ?? "failed";
}
