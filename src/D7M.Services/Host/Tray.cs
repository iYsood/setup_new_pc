using D7M.Core;
using static D7M.Host.Win32;

namespace D7M.Host;

/// <summary>Notification-area icon with quick Apache and MariaDB controls.</summary>
internal sealed class Tray : IDisposable
{
    public const uint Message = WM_APP + 2;
    private readonly MainWindow _win;
    private readonly Bridge _bridge;
    private readonly nint _icon = AppIcon(16);
    private bool _ballooned, _disposed;

    public Tray(MainWindow win, Bridge bridge)
    {
        _win = win; _bridge = bridge;
        Recreate();
    }

    private unsafe NOTIFYICONDATAW Data(uint flags)
    {
        var d = new NOTIFYICONDATAW { cbSize = (uint)sizeof(NOTIFYICONDATAW), hWnd = _win.Handle, uID = 1, uFlags = flags, uCallbackMessage = Message, hIcon = _icon };
        Copy("D7M Services", d.szTip, 128);
        return d;
    }

    private static unsafe void Copy(string s, char* dst, int max)
    {
        var n = Math.Min(s.Length, max - 1);
        for (var i = 0; i < n; i++) dst[i] = s[i];
        dst[n] = '\0';
    }

    /// <summary>Adds the icon; also called when Explorer restarts and the taskbar comes back empty.</summary>
    public void Recreate()
    {
        if (_disposed) return;
        var d = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP);
        Shell_NotifyIconW(NIM_DELETE, ref d);
        Shell_NotifyIconW(NIM_ADD, ref d);
    }

    public void OnMessage(int mouseMsg)
    {
        if (mouseMsg == (int)WM_LBUTTONDBLCLK) _win.BringToFront();
        else if (mouseMsg is (int)WM_RBUTTONUP or (int)WM_CONTEXTMENU) ShowMenu();
    }

    private void ShowMenu()
    {
        var actions = new Dictionary<int, Action>();
        var menu = CreatePopupMenu();
        var subs = new List<nint>();
        int next = 1;
        void Item(nint m, string text, Action a, bool enabled = true) { actions[next] = a; AppendMenuW(m, MF_STRING | (enabled ? 0 : MF_GRAYED), next++, text); }

        Item(menu, Txt.T("trayOpen"), _win.BringToFront);
        AppendMenuW(menu, MF_SEPARATOR, 0, null);
        foreach (var (key, name) in new[] { ("apache", "Apache"), ("maria", "MariaDB") })
        {
            SvcStatus s;
            try { s = ServiceManager.Status(key); } catch { continue; }
            if (!s.Installed) continue;
            var sub = CreatePopupMenu();
            subs.Add(sub);
            Item(sub, Txt.T(s.Running ? "stop" : "start"), () => Bg.Run(async () =>
            {
                if (s.Running) await ServiceManager.StopAsync(key); else await ServiceManager.StartAsync(key);
                _bridge.EmitServices();
            }, $"{name} from tray"));
            Item(sub, Txt.T("restart"), () => Bg.Run(async () => { await ServiceManager.RestartAsync(key); _bridge.EmitServices(); }, $"{name} restart from tray"), s.Running);
            AppendMenuW(menu, MF_POPUP, sub, $"{name} · {Txt.T(s.Running ? "running" : "stopped")}");
        }
        AppendMenuW(menu, MF_SEPARATOR, 0, null);
        Item(menu, Txt.T("trayExit"), _win.ExitApp);

        GetCursorPos(out var pt);
        // The window must be in front, or the menu doesn't close when you click elsewhere.
        SetForegroundWindow(_win.Handle);
        var cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_BOTTOMALIGN | (Txt.Rtl ? 0x8000u /* TPM_LAYOUTRTL */ : 0), pt.x, pt.y, _win.Handle, 0);
        PostMessageW(_win.Handle, WM_NULL, 0, 0);
        DestroyMenu(menu); // also destroys the submenus attached to it
        if (actions.TryGetValue(cmd, out var run)) run();
    }

    public unsafe void Balloon()
    {
        if (_ballooned) return;
        _ballooned = true;
        var d = Data(NIF_INFO);
        Copy("D7M Services", d.szInfoTitle, 64);
        Copy(Txt.T("trayHint"), d.szInfo, 256);
        Shell_NotifyIconW(NIM_MODIFY, ref d);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var d = Data(0);
        Shell_NotifyIconW(NIM_DELETE, ref d);
        if (_icon != 0) DestroyIcon(_icon);
    }
}
