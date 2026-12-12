using System.Text.RegularExpressions;
using D7M.Core;

namespace D7M.Shared.Tests;

/// <summary>Checks src/D7M.Shared/apps.json, the apps offered in Add app on both hosts.</summary>
public class AppCatalogTests
{
    [Fact]
    public void Loads_with_apps_for_both_platforms()
    {
        Assert.NotEmpty(AppCatalog.Categories);
        Assert.True(AppCatalog.For(linux: false).Count() >= 20);
        Assert.True(AppCatalog.For(linux: true).Count() >= 20);
    }

    [Fact]
    public void Every_app_has_a_known_category_and_an_id_for_some_platform()
    {
        Assert.Equal(AppCatalog.Categories.Count, AppCatalog.Categories.Distinct().Count());
        foreach (var a in AppCatalog.Apps)
        {
            Assert.Contains(a.Category, AppCatalog.Categories);
            Assert.True(a.Winget != null || a.Flathub != null, $"{a.Name} has no winget or Flathub id");
        }
        Assert.All(AppCatalog.Categories, c => Assert.Contains(AppCatalog.Apps, a => a.Category == c));
    }

    [Fact]
    public void Ids_are_unique_and_well_formed()
    {
        var winget = AppCatalog.Apps.Where(a => a.Winget != null).Select(a => a.Winget!).ToList();
        var flathub = AppCatalog.Apps.Where(a => a.Flathub != null).Select(a => a.Flathub!).ToList();
        Assert.Equal(winget.Count, winget.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(flathub.Count, flathub.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        // winget ids are Publisher.Package; Flathub ids are reverse DNS. Both go on a command line, so nothing else.
        Assert.All(winget, id => Assert.Matches(@"^[A-Za-z0-9+_-]+(\.[A-Za-z0-9+_-]+)+$", id));
        Assert.All(flathub, id => Assert.Matches(@"^[A-Za-z0-9_-]+(\.[A-Za-z0-9_-]+){2,}$", id));
    }

    [Fact]
    public void Every_icon_is_in_the_bundled_icon_font()
    {
        var css = File.ReadAllText(Path.Combine(RepoRoot(), "src", "D7M.Services", "ui", "assets", "tabler", "tabler-icons.min.css"));
        foreach (var a in AppCatalog.Apps)
            Assert.True(Regex.IsMatch(css, @"\." + Regex.Escape(a.Icon) + @":before"), $"{a.Name}: icon {a.Icon} isn't in tabler-icons");
    }

    [Fact]
    public void Parse_skips_comments_and_fills_a_missing_icon()
    {
        var (cats, apps) = AppCatalog.Parse("""
            { // a comment
              "categories": ["x"],
              "apps": [ { "name": "A", "cat": "x", "winget": "A.B" }, ]
            }
            """);
        Assert.Equal(["x"], cats);
        Assert.Equal(new CatalogApp("A", "ti-package", "x", "A.B", null), Assert.Single(apps));
    }

    private static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "D7M.slnx"))) return d.FullName;
        throw new DirectoryNotFoundException("D7M.slnx not found above " + AppContext.BaseDirectory);
    }
}
