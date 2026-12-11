using D7M.Core;

namespace D7M.Tests;

public class ServiceManagerTests
{
    [Theory]
    [InlineData("\"C:\\Apache24\\bin\\httpd.exe\" -k runservice", "C:\\Apache24\\bin\\httpd.exe")]
    [InlineData("\"C:\\Program Files\\MariaDB 12.1\\bin\\mysqld.exe\" \"--defaults-file=C:\\x\\my.ini\" MariaDB", "C:\\Program Files\\MariaDB 12.1\\bin\\mysqld.exe")]
    [InlineData("C:\\Apache24\\bin\\httpd.exe -k runservice", "C:\\Apache24\\bin\\httpd.exe")]
    public void ExeFromPathName_reads_the_exe(string pathName, string exe) =>
        Assert.Equal(exe, ServiceManager.ExeFromPathName(pathName));

    [Fact]
    public void ApachePorts_is_80_when_there_is_no_config()
    {
        using var d = new TempDir();
        Assert.Equal(new[] { 80 }, ServiceManager.ApachePorts(d.Root));
        Assert.Equal(new[] { 80 }, ServiceManager.ApachePorts(null));
    }

    [Fact]
    public void ApachePorts_reads_httpd_ssl_and_sites()
    {
        using var d = new TempDir();
        d.Write(@"conf\httpd.conf", "#Listen 81\r\nListen 8080\r\nListen [::1]:8081\r\n  Include conf/extra/httpd-ssl.conf\r\n");
        d.Write(@"conf\extra\httpd-ssl.conf", "Listen 127.0.0.1:8443\r\n");
        d.Write(@"conf\extra\d7m-sites.conf", "Listen 127.0.0.1:443\r\n");

        var ports = ServiceManager.ApachePorts(d.Root);
        Assert.Equal(new[] { 8080, 8081, 8443, 443 }, ports);
        Assert.DoesNotContain(443, ServiceManager.ApachePorts(d.Root, includeSites: false));
    }

    [Fact]
    public void ApachePorts_ignores_ssl_config_that_is_not_included()
    {
        using var d = new TempDir();
        d.Write(@"conf\httpd.conf", "Listen 80\r\n#Include conf/extra/httpd-ssl.conf\r\n");
        d.Write(@"conf\extra\httpd-ssl.conf", "Listen 443\r\n");
        Assert.Equal(new[] { 80 }, ServiceManager.ApachePorts(d.Root));
    }
}
