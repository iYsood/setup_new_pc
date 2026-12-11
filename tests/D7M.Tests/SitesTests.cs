using D7M.Core;

namespace D7M.Tests;

public class SitesTests
{
    [Fact]
    public void DocRoot_uses_public_for_laravel_projects()
    {
        using var d = new TempDir();
        d.Write(@"public\index.php", "<?php");
        d.Write("artisan", "");
        Assert.Equal(Path.Combine(d.Root, "public"), Sites.DocRoot(d.Root));
    }

    [Fact]
    public void DocRoot_keeps_plain_folders()
    {
        using var d = new TempDir();
        d.Write(@"public\index.php", "<?php");
        Assert.Equal(d.Root, Sites.DocRoot(d.Root));
    }

    [Fact]
    public void BuildConf_writes_a_vhost_on_apaches_http_port()
    {
        using var a = new TempDir();
        using var site = new TempDir();
        var httpd = a.Write(@"conf\httpd.conf", "Listen 8080\r\n");

        var conf = Sites.BuildConf(a.Root, new() { new Site("shop.test", site.Root, false) }, File.ReadAllText(httpd));

        Assert.Contains("<VirtualHost *:8080>\r\n    ServerName shop.test", conf);
        Assert.Contains($"DocumentRoot \"{site.Root.Replace('\\', '/')}\"", conf);
        Assert.DoesNotContain("SSLEngine", conf);
        // localhost must stay reachable once name-based vhosts exist.
        Assert.StartsWith("<VirtualHost *:8080>\r\n    ServerName localhost", conf);
    }

    [Fact]
    public void BuildConf_adds_https_and_listens_on_443()
    {
        using var a = new TempDir();
        using var site = new TempDir();
        var httpd = a.Write(@"conf\httpd.conf", "Listen 80\r\n");

        var conf = Sites.BuildConf(a.Root, new() { new Site("myapp.test", site.Root, true) }, File.ReadAllText(httpd));

        Assert.Contains("LoadModule ssl_module modules/mod_ssl.so", conf);
        Assert.Contains("\nListen 443\r\n", conf);
        Assert.Contains("<VirtualHost *:443>", conf);
        Assert.Contains("SSLCertificateFile", conf);
        Assert.Contains("myapp.test-key.pem", conf);
    }

    [Fact]
    public void BuildConf_listens_on_localhost_only_when_apache_is_local_only()
    {
        using var a = new TempDir();
        using var site = new TempDir();
        var httpd = a.Write(@"conf\httpd.conf", "Listen 127.0.0.1:80\r\n");

        var conf = Sites.BuildConf(a.Root, new() { new Site("myapp.test", site.Root, true) }, File.ReadAllText(httpd));

        Assert.Contains("Listen 127.0.0.1:443", conf);
        Assert.DoesNotContain("\nListen 443", conf);
    }

    [Fact]
    public void BuildConf_does_not_listen_on_443_twice()
    {
        using var a = new TempDir();
        using var site = new TempDir();
        var httpd = a.Write(@"conf\httpd.conf", "Listen 80\r\nInclude conf/extra/httpd-ssl.conf\r\n");
        a.Write(@"conf\extra\httpd-ssl.conf", "Listen 443\r\n");

        var conf = Sites.BuildConf(a.Root, new() { new Site("myapp.test", site.Root, true) }, File.ReadAllText(httpd));

        Assert.DoesNotContain("Listen", conf);
    }

    [Fact]
    public void BuildConf_skips_the_localhost_vhost_when_httpd_vhosts_has_one()
    {
        using var a = new TempDir();
        using var site = new TempDir();
        var httpd = a.Write(@"conf\httpd.conf", "Listen 80\r\nInclude conf/extra/httpd-vhosts.conf\r\n");
        a.Write(@"conf\extra\httpd-vhosts.conf", "<VirtualHost *:80>\r\n ServerName localhost\r\n</VirtualHost>\r\n");

        var conf = Sites.BuildConf(a.Root, new() { new Site("shop.test", site.Root, false) }, File.ReadAllText(httpd));

        Assert.DoesNotContain("ServerName localhost", conf);
    }
}
