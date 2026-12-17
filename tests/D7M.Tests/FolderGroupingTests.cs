using D7M.Core;
using Microsoft.Win32;

namespace D7M.Tests;

/// <summary>Runs on throwaway keys that stand in for HKCU and HKLM; the real folder views are never touched.</summary>
public sealed class FolderGroupingTests : IDisposable
{
    private const string Types = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FolderTypes";
    private const string Bags = @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags";
    private const string Date = "{B725F130-47EF-101A-A5F1-02608C9EEBAC}", Home = "{30C8EEF4-A832-41E2-AB32-E3C3CA28FD29}";
    private readonly string _path = @"Software\D7M.Tests\" + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _user, _machine;

    public FolderGroupingTests()
    {
        _user = Registry.CurrentUser.CreateSubKey(_path + @"\user", true);
        _machine = Registry.CurrentUser.CreateSubKey(_path + @"\machine", true);
        Template(_machine, "downloads", "System.DateModified");
        Template(_machine, "home", "System.Home.Grouping");
        Template(_machine, "generic", null);
        Bag("1", -1, Date, 14);
        Bag("2", -1, Home, 2);
        Bag("3", 0, "{00000000-0000-0000-0000-000000000000}", 0);
    }

    public void Dispose()
    {
        _user.Dispose(); _machine.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path, false);
    }

    private static void Template(RegistryKey root, string type, string? group)
    {
        using var k = root.CreateSubKey($@"{Types}\{type}\TopViews\v", true);
        k.SetValue("ColumnList", "prop:0System.ItemNameDisplay");
        k.SetValue("LogicalViewMode", 1, RegistryValueKind.DWord);
        if (group != null) k.SetValue("GroupBy", group);
    }
    private void Bag(string id, int view, string key, int pid)
    {
        using var k = _user.CreateSubKey($@"{Bags}\{id}\Shell\t", true);
        k.SetValue("IconSize", 96, RegistryValueKind.DWord);
        k.SetValue("GroupView", view, RegistryValueKind.DWord);
        k.SetValue("GroupByKey:FMTID", key);
        k.SetValue("GroupByKey:PID", pid, RegistryValueKind.DWord);
    }
    private object? Group(string type) { using var k = _user.OpenSubKey($@"{Types}\{type}\TopViews\v"); return k?.GetValue("GroupBy"); }
    private (object? view, object? key, object? pid, object? icon) View(string id)
    {
        using var k = _user.OpenSubKey($@"{Bags}\{id}\Shell\t")!;
        return (k.GetValue("GroupView"), k.GetValue("GroupByKey:FMTID"), k.GetValue("GroupByKey:PID"), k.GetValue("IconSize"));
    }

    [Fact]
    public void On_removes_grouping_from_templates_and_saved_views_but_not_from_Home()
    {
        FolderGrouping.Set(_user, _machine, true);
        Assert.True(FolderGrouping.IsOn(_user));
        Assert.Null(Group("downloads"));
        Assert.Equal("System.Home.Grouping", Group("home"));
        using (var k = _user.OpenSubKey($@"{Types}\generic\TopViews\v")!) Assert.Equal(1, k.GetValue("LogicalViewMode"));
        Assert.Equal((0, "{00000000-0000-0000-0000-000000000000}", 0, 96), View("1"));
        Assert.Equal((-1, Home, 2, 96), View("2"));
    }

    [Fact]
    public void Off_puts_everything_back()
    {
        FolderGrouping.Set(_user, _machine, true);
        FolderGrouping.Set(_user, _machine, true);   // a second time must not lose the old values
        FolderGrouping.Set(_user, _machine, false);
        Assert.False(FolderGrouping.IsOn(_user));
        using (var k = _user.OpenSubKey(Types)) Assert.Null(k);
        Assert.Equal((-1, Date, 14, 96), View("1"));
        Assert.Equal((0, "{00000000-0000-0000-0000-000000000000}", 0, 96), View("3"));
    }

    [Fact]
    public void A_copy_of_the_templates_made_by_another_tool_is_kept()
    {
        Template(_user, "downloads", "System.ItemTypeText");
        FolderGrouping.Set(_user, _machine, true);
        Assert.Null(Group("downloads"));
        FolderGrouping.Set(_user, _machine, false);
        Assert.Equal("System.ItemTypeText", Group("downloads"));
    }

    [Fact]
    public void Off_without_on_changes_nothing()
    {
        FolderGrouping.Set(_user, _machine, false);
        Assert.Equal((-1, Date, 14, 96), View("1"));
    }
}
