using System.Reflection;
using System.Text.Json;

namespace D7M.Core;

/// <summary>An app offered in Add app. Winget is its Windows package id, Flathub its Linux app id.</summary>
public record CatalogApp(string Name, string Icon, string Category, string? Winget, string? Flathub);

/// <summary>The apps in apps.json (embedded in both hosts), grouped by category. Read with JsonDocument, so trimming
/// can't break it.</summary>
public static class AppCatalog
{
    private static (IReadOnlyList<string> Categories, IReadOnlyList<CatalogApp> Apps)? _loaded;

    public static IReadOnlyList<string> Categories => Load().Categories;
    public static IReadOnlyList<CatalogApp> Apps => Load().Apps;

    /// <summary>The apps this platform can install: winget ids on Windows, Flathub ids on Linux.</summary>
    public static IEnumerable<(string Id, CatalogApp App)> For(bool linux) =>
        Apps.Select(a => (Id: linux ? a.Flathub : a.Winget, App: a)).Where(x => x.Id != null).Select(x => (x.Id!, x.App));

    /// <summary>A catalog entry as the UI's Add app dialog shows it.</summary>
    public static object Dto(string id, CatalogApp a) => new { id, name = a.Name, icon = a.Icon, cat = a.Category };

    private static (IReadOnlyList<string> Categories, IReadOnlyList<CatalogApp> Apps) Load()
    {
        if (_loaded is { } l) return l;
        using var s = typeof(AppCatalog).Assembly.GetManifestResourceStream("apps.json")
            ?? throw new InvalidOperationException("apps.json isn't embedded");
        using var r = new StreamReader(s);
        var parsed = Parse(r.ReadToEnd());
        _loaded = parsed;
        return parsed;
    }

    public static (IReadOnlyList<string> Categories, IReadOnlyList<CatalogApp> Apps) Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = doc.RootElement;
        var cats = root.GetProperty("categories").EnumerateArray().Select(c => c.GetString()!).ToList();
        static string? Opt(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var apps = root.GetProperty("apps").EnumerateArray().Select(e => new CatalogApp(
            e.GetProperty("name").GetString()!, Opt(e, "icon") ?? "ti-package", e.GetProperty("cat").GetString()!, Opt(e, "winget"), Opt(e, "flathub"))).ToList();
        return (cats, apps);
    }
}
