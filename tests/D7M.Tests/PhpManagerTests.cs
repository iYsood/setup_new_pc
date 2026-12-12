using D7M.Core;

namespace D7M.Tests;

public class PhpManagerTests
{
    private const string Httpd = "ServerRoot \"C:/Apache24\"\r\nListen 80\r\n<IfModule dir_module>\r\n    DirectoryIndex index.html\r\n</IfModule>\r\n";

    [Fact]
    public void ApplyPhp_adds_the_php8_module_block()
    {
        var text = PhpManager.ApplyPhp(Httpd, @"C:\php\current", "8", dllExists: true);

        Assert.Contains("LoadModule php_module \"C:/php/current/php8apache2_4.dll\"", text);
        Assert.Contains("PHPIniDir \"C:/php/current\"", text);
        Assert.Contains("AddHandler application/x-httpd-php .php", text);
        Assert.Contains("DirectoryIndex index.php index.html", text);
    }

    [Fact]
    public void ApplyPhp_uses_php7_module_for_php7()
    {
        var text = PhpManager.ApplyPhp(Httpd, @"C:\php\current", "7", dllExists: true);
        Assert.Contains("LoadModule php7_module \"C:/php/current/php7apache2_4.dll\"", text);
        Assert.DoesNotContain("LoadModule php_module", text);
    }

    [Fact]
    public void ApplyPhp_twice_gives_the_same_file()
    {
        var once = PhpManager.ApplyPhp(Httpd, @"C:\php\current", "8", true);
        var twice = PhpManager.ApplyPhp(once, @"C:\php\current", "8", true);
        Assert.Equal(once, twice);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(twice, "LoadModule php"));
    }

    [Fact]
    public void ApplyPhp_replaces_lines_from_another_php_setup()
    {
        var old = Httpd + "LoadModule php7_module \"C:/xampp/php/php7apache2_4.dll\"\r\n#PHPIniDir \"C:/xampp/php\"\r\nAddHandler application/x-httpd-php .php\r\n";
        var text = PhpManager.ApplyPhp(old, @"C:\php\current", "8", true);
        Assert.DoesNotContain("xampp", text);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "AddHandler application/x-httpd-php"));
    }

    [Fact]
    public void ApplyPhp_without_the_apache_dll_removes_the_module()
    {
        var wired = PhpManager.ApplyPhp(Httpd, @"C:\php\current", "8", true);
        var text = PhpManager.ApplyPhp(wired, @"C:\php\current", "8", dllExists: false);
        Assert.DoesNotContain("LoadModule php", text);
        Assert.DoesNotContain("# D7M PHP", text);
        Assert.Contains("Listen 80", text);
    }

    [Fact]
    public void ApplyPhp_keeps_a_DirectoryIndex_that_already_has_index_php()
    {
        var conf = Httpd.Replace("DirectoryIndex index.html", "DirectoryIndex index.php index.html");
        var text = PhpManager.ApplyPhp(conf, @"C:\php\current", "8", true);
        Assert.Contains("DirectoryIndex index.php index.html", text);
        Assert.DoesNotContain("index.php index.php", text);
    }

    private const string IniDev = "; extension_dir = \"ext\"\r\n;extension=curl\r\n;extension=gd\r\n;extension=sodium\r\n;extension=php_gd2.dll\r\n;extension=php_curl.dll\r\n;extension=php_sodium.dll\r\n;date.timezone =\r\nmemory_limit = 128M\r\nupload_max_filesize = 2M\r\npost_max_size = 8M\r\n";

    [Fact]
    public void WriteDefaultIni_turns_on_the_default_extensions_for_php8()
    {
        using var d = new TempDir();
        d.Write("php.ini-development", IniDev);
        PhpManager.WriteDefaultIni(d.Root, "8.4.2");
        var ini = d.Read("php.ini");

        Assert.Contains("extension_dir = \"ext\"", ini);
        Assert.Contains("\nextension=curl", ini);
        Assert.Contains("\nextension=gd", ini);
        Assert.Contains("\nextension=sodium", ini);
        Assert.Contains("memory_limit = 512M", ini);
        Assert.Contains("upload_max_filesize = 64M", ini);
        Assert.Contains("post_max_size = 64M", ini);
        Assert.Matches(@"(?m)^date\.timezone = \S+", ini);
    }

    [Fact]
    public void WriteDefaultIni_uses_dll_names_and_skips_sodium_for_php71()
    {
        using var d = new TempDir();
        d.Write("php.ini-development", IniDev);
        PhpManager.WriteDefaultIni(d.Root, "7.1.33");
        var ini = d.Read("php.ini");

        Assert.Contains("\nextension=php_gd2.dll", ini);
        Assert.Contains("\nextension=php_curl.dll", ini);
        Assert.Contains(";extension=php_sodium.dll", ini);
        Assert.Contains(";extension=gd", ini);
    }

    [Fact]
    public void WriteDefaultIni_does_nothing_without_the_template()
    {
        using var d = new TempDir();
        PhpManager.WriteDefaultIni(d.Root, "8.4.2");
        Assert.False(File.Exists(Path.Combine(d.Root, "php.ini")));
    }
}
