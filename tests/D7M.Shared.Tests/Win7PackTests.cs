using System.Net;
using D7M.Core;

namespace D7M.Shared.Tests;

public class Win7PackTests
{
    [Theory]
    [InlineData("x64")]
    [InlineData("x86")]
    public void EachEditionHasTheSevenUpdatesInOrder(string arch)
    {
        var all = Win7Pack.For(arch, sp1: true);
        Assert.Equal(["KB976932", "KB3020369", "KB3125574", "KB4490628", "KB4474419", "KB4536952", "KB4534310"], all.Select(x => x.Kb));
        Assert.All(all, x => Assert.Equal(arch, x.Arch));
        Assert.Equal(all.Select(x => x.Stage).Order(), all.Select(x => x.Stage));
        Assert.DoesNotContain(Win7Pack.For(arch, sp1: false), x => x.IsSp1);
    }

    [Fact]
    public void EveryFileIsFromMicrosoftAndNamedForItsHash()
    {
        foreach (var x in Win7Pack.All)
        {
            Assert.StartsWith("https://catalog.s.download.windowsupdate.com/", x.Url);
            Assert.Contains("_" + x.Sha1 + ".", x.Url);
            Assert.Contains(x.Kb.ToLowerInvariant(), x.Url);
            Assert.Contains("-" + x.Arch, x.Url);
            Assert.Matches("^[0-9a-f]{40}$", x.Sha1);
            Assert.True(x.Size > 1_000_000);
            Assert.DoesNotContain(x.Sha1, x.FileName);
        }
        Assert.Equal("windows6.1-kb3125574-v4-x64.msu", Win7Pack.All.First(x => x.Kb == "KB3125574" && x.Arch == "x64").FileName);
    }

    [Fact]
    public void ScriptInstallsEachUpdateAndRestartsBetweenStages()
    {
        var items = Win7Pack.For("x64", sp1: true);
        var s = Win7Pack.Script("x64", items);
        Assert.DoesNotContain("\n", s.Replace("\r\n", ""));
        Assert.True(s.All(c => c < 128), "the script must be plain ASCII");
        foreach (var x in items) Assert.Contains(x.FileName, s);
        Assert.Contains("call :sp1 \"windows6.1-kb976932-x64.exe\"", s);
        Assert.Contains("wusa.exe", s);
        Assert.Equal(4, CountOf(s, "if defined DID goto restart"));
        Assert.Contains("schtasks /create", s);
        Assert.Contains("schtasks /delete", s);
        Assert.Contains("if not \"%OSARCH%\"==\"x64\"", s);
        // Parentheses in a path would end a cmd block early, so the folder name has none.
        Assert.DoesNotContain("(", Win7Pack.FolderName("x86"));
    }

    [Fact]
    public void ScriptWithoutSp1LeavesItOut()
    {
        var s = Win7Pack.Script("x86", Win7Pack.For("x86", sp1: false));
        Assert.DoesNotContain("call :sp1", s);
        Assert.Equal(3, CountOf(s, "if defined DID goto restart"));
    }

    [Fact]
    public async Task AFileThatDoesNotMatchItsHashIsRejected()
    {
        var dir = Path.Combine(Path.GetTempPath(), "d7m-w7-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var http = new HttpClient(new Fixed(new byte[1024]));
            Assert.Equal("w7Sum", (await Assert.ThrowsAsync<AppError>(() => Win7Pack.BuildAsync(http, dir, "x64", false, _ => { }, TestContext.Current.CancellationToken))).Key);
            Assert.Empty(Directory.GetFiles(dir));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    private static int CountOf(string s, string part) => (s.Length - s.Replace(part, "").Length) / part.Length;

    private sealed class Fixed(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }
}
