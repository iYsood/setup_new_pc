using Microsoft.Win32;

namespace D7M.Core;

/// <summary>
/// "Group by: None" in every folder. Explorer takes a folder's grouping from two places: the template of the folder type
/// (Downloads, search results and some library views group by default) and the view it saved for each folder opened before.
/// Only the grouping is changed, so icon sizes, sorting and columns stay, and the old values are kept next to the new ones to undo it.
/// </summary>
public static class FolderGrouping
{
    private const string Types = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FolderTypes";
    private static readonly string[] Bags =
        { @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags", @"Software\Microsoft\Windows\Shell\Bags" };
    private const string Mark = "D7M.NoGrouping", OldGroup = "D7M.GroupBy", OldView = "D7M.GroupView";
    private const string NoKey = "{00000000-0000-0000-0000-000000000000}", HomeKey = "{30C8EEF4-A832-41E2-AB32-E3C3CA28FD29}";
    // Groups that are the layout of Home, Start and Gallery, not a way to sort files.
    private static readonly string[] Keep = { "System.Home.", "System.StartMenu.", "System.Null" };

    public static bool IsOn(RegistryKey user)
    {
        using var k = user.OpenSubKey(Types);
        return k?.GetValue(Mark) != null;
    }

    public static void Set(RegistryKey user, RegistryKey machine, bool on)
    {
        if (on) { if (ClearTemplates(user, machine)) ClearSaved(user); }
        else { RestoreTemplates(user); RestoreSaved(user); }
    }

    // Explorer reads the user's copy of the folder types instead of the machine's, so the copy has to be complete.
    private static bool ClearTemplates(RegistryKey user, RegistryKey machine)
    {
        if (IsOn(user)) return true;
        using var src = machine.OpenSubKey(Types);
        if (src == null) { Log.Warn("Folder grouping: Windows has no FolderTypes key, nothing changed"); return false; }
        bool had;
        using (var mine = user.OpenSubKey(Types)) had = mine != null;
        using var types = user.CreateSubKey(Types, true);
        if (!had)
        {
            try { Copy(src, types); }
            catch { user.DeleteSubKeyTree(Types, false); throw; }   // half a copy would break folder views
        }
        Walk(types, k =>
        {
            if (k.GetValue("GroupBy") is not string g || g == "" || Keep.Any(g.StartsWith)) return;
            k.SetValue(OldGroup, g);
            k.DeleteValue("GroupBy");
        });
        types.SetValue(Mark, had ? "edited" : "created");
        return true;
    }

    private static void RestoreTemplates(RegistryKey user)
    {
        string? mark;
        using (var types = user.OpenSubKey(Types, true))
        {
            mark = types?.GetValue(Mark) as string;
            if (types == null || mark == null) return;
            if (mark != "created")   // the copy was there before D7M: put its values back and leave it
            {
                Walk(types, k =>
                {
                    if (k.GetValue(OldGroup) is not string g) return;
                    k.SetValue("GroupBy", g);
                    k.DeleteValue(OldGroup);
                });
                types.DeleteValue(Mark);
            }
        }
        if (mark == "created") user.DeleteSubKeyTree(Types, false);
    }

    /// <summary>Turns grouping off in the saved view of every folder opened before.</summary>
    public static void ClearSaved(RegistryKey user) => WalkSaved(user, k =>
    {
        if (k.GetValue("GroupView") is not int view || view == 0) return;
        var key = k.GetValue("GroupByKey:FMTID") as string ?? NoKey;
        if (key.Equals(HomeKey, StringComparison.OrdinalIgnoreCase)) return;
        k.SetValue(OldView, $"{view}|{key}|{k.GetValue("GroupByKey:PID") as int? ?? 0}");
        Write(k, 0, NoKey, 0);
    });

    private static void RestoreSaved(RegistryKey user) => WalkSaved(user, k =>
    {
        if (k.GetValue(OldView) is not string old) return;
        var p = old.Split('|');
        if (k.GetValue("GroupView") is 0 && p.Length == 3 && int.TryParse(p[0], out var view) && int.TryParse(p[2], out var pid)) Write(k, view, p[1], pid);
        k.DeleteValue(OldView);
    });

    private static void Write(RegistryKey k, int view, string key, int pid)
    {
        k.SetValue("GroupView", view, RegistryValueKind.DWord);
        k.SetValue("GroupByKey:FMTID", key);
        k.SetValue("GroupByKey:PID", pid, RegistryValueKind.DWord);
    }

    private static void WalkSaved(RegistryKey user, Action<RegistryKey> act)
    {
        foreach (var path in Bags)
        {
            using var k = user.OpenSubKey(path, true);
            if (k != null) Walk(k, act);
        }
    }

    private static void Walk(RegistryKey key, Action<RegistryKey> act)
    {
        act(key);
        foreach (var n in key.GetSubKeyNames())
        {
            using var k = key.OpenSubKey(n, true);
            if (k != null) Walk(k, act);
        }
    }

    private static void Copy(RegistryKey from, RegistryKey to)
    {
        foreach (var n in from.GetValueNames())
            to.SetValue(n, from.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames)!, from.GetValueKind(n));
        foreach (var n in from.GetSubKeyNames())
        {
            using var src = from.OpenSubKey(n);
            if (src == null) continue;
            using var dst = to.CreateSubKey(n, true);
            Copy(src, dst);
        }
    }
}
