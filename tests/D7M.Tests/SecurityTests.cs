using D7M.Core;

namespace D7M.Tests;

public class SecurityTests
{
    [Theory]
    [InlineData("Listen 127.0.0.1:80\r\n", true)]
    [InlineData("Listen 127.0.0.1:80\r\nListen [::1]:80\r\n", true)]
    [InlineData("Listen 127.0.0.1:80\r\nListen 8080\r\n", false)]
    [InlineData("Listen 80\r\n", false)]
    [InlineData("ServerName localhost\r\n", false)]
    public void ApacheLocalOnly_needs_every_listen_on_loopback(string httpd, bool expected)
    {
        using var a = new TempDir();
        a.Write(@"conf\httpd.conf", httpd);
        Assert.Equal(expected, Security.ApacheLocalOnly(a.Root));
    }

    [Fact]
    public void ApacheLocalOnly_is_false_without_apache() =>
        Assert.False(Security.ApacheLocalOnly(Path.Combine(Path.GetTempPath(), "d7m-no-such-apache")));

    [Fact]
    public void BuildSecConf_writes_only_the_chosen_options()
    {
        using var a = new TempDir();
        a.Write(@"conf\httpd.conf", "DocumentRoot \"${SRVROOT}/htdocs\"\r\n");

        var none = Security.BuildSecConf(a.Root, new());
        Assert.DoesNotContain("# d7m:", none);

        var hide = Security.BuildSecConf(a.Root, new() { "hide" });
        Assert.Contains("# d7m:hide", hide);
        Assert.Contains("ServerTokens Prod", hide);
        Assert.DoesNotContain("# d7m:headers", hide);
    }

    [Fact]
    public void BuildSecConf_blocks_listings_in_the_real_document_root()
    {
        using var a = new TempDir();
        a.Write(@"conf\httpd.conf", "# DocumentRoot \"C:/old\"\r\nDocumentRoot \"D:/www\"\r\n");

        var conf = Security.BuildSecConf(a.Root, new() { "hide", "headers", "index" });

        Assert.Contains("<Directory \"D:/www\">\r\n    Options -Indexes", conf);
        Assert.Contains("X-Content-Type-Options \"nosniff\"", conf);
        Assert.Contains("TraceEnable Off", conf);
    }

    [Fact]
    public void IniValue_reads_only_the_requested_section()
    {
        using var d = new TempDir();
        var ini = d.Write("my.ini", "[client]\r\nport=3306\r\n\r\n[mysqld]\r\ndatadir=\"C:/data\"\r\nport = 3307\r\n[mariadb]\r\nport=1\r\n");

        Assert.Equal("3307", Security.IniValue(ini, "mysqld", "port"));
        Assert.Equal("C:/data", Security.IniValue(ini, "mysqld", "datadir"));
        Assert.Null(Security.IniValue(ini, "mysqld", "bind-address"));
        Assert.Equal("3306", Security.IniValue(ini, "CLIENT", "port"));
    }

    [Fact]
    public void IniValue_matches_key_patterns()
    {
        using var d = new TempDir();
        var ini = d.Write("my.ini", "[mysqld]\r\nbind_address=127.0.0.1\r\n");
        Assert.Equal("127.0.0.1", Security.IniValue(ini, "mysqld", "bind[-_]address"));
    }
}
