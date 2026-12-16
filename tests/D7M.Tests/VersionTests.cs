using D7M.Core;

namespace D7M.Tests;

public class VersionTests
{
    [Theory]
    [InlineData("3.15.2", "3.14.7", true)]
    [InlineData("26.13.1 LTS", "v26.9.0", true)]
    [InlineData("2.56.1", "2.56.1", false)]
    [InlineData("2.55.0", "2.56.1", false)]
    [InlineData("2.56.1", null, false)]
    [InlineData(null, "2.56.1", false)]
    [InlineData("2.56.1", "unknown", false)]
    [InlineData("10.0", "9.9.9", true)]
    public void Newer_compares_versions(string? latest, string? have, bool expected) =>
        Assert.Equal(expected, Catalog.Newer(latest, have));

    [Theory]
    [InlineData(0u, true)]
    [InlineData(3010u, true)]
    [InlineData(1641u, true)]
    [InlineData(1602u, false)]
    [InlineData(1603u, false)]
    public void Msi_result_codes(uint rc, bool ok) => Assert.Equal(ok, Msi.Ok(rc));

    [Theory]
    [InlineData(1603u, "Node.js: a fatal error stopped the installation.")]
    [InlineData(1625u, "Node.js: Windows Installer error 1625.")]
    public void Msi_errors_are_explained_from_the_language_files(uint rc, string text) => Assert.Equal(text, Msi.Error("Node.js", rc).Message);
}
