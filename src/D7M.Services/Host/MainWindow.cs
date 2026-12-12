using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using D7M.Core;
using Microsoft.Web.WebView2.Core;
using static D7M.Host.Win32;

namespace D7M.Host;

/// <summary>
/// The app window: a borderless, resizable Win32 window that hosts WebView2 directly.
/// The web UI draws the title bar (CSS app-region: drag); until it loads, the window paints a small native splash.
/// </summary>
internal sealed class MainWindow
{
    public const string Host = "app.d7m.local";
    private const string ClassName = "D7M.Services";
    private const int WidthDip = 1280, HeightDip = 820, MinWidthDip = 1080, MinHeightDip = 680, MarginDip = 3, ResizeDip = 6;
    private const int RetryId = 1001;
    private const nuint ProgressTimer = 1;
    private static MainWindow? _instance;

    public static string? StartPage;
    public nint Handle { get; private set; }
    private nint _retryBtn, _icon, _iconBig, _fontTitle, _fontText, _fontBtn;
    private CoreWebView2Controller? _web;
    private Bridge? _bridge;
    private Tray? _tray;
    private bool _webShown, _reallyClose, _dark;
    private string _status = "Starting…";
    private double _progress = -1;
    private int _phase;
    private readonly uint _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");

    public unsafe MainWindow()
    {
        _instance = this;
        _dark = Settings.Current.Theme == "dark";
        var inst = GetModuleHandleW(null);
        _icon = AppIcon(32);
        fixed (char* name = ClassName)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW), style = CS_HREDRAW | CS_VREDRAW | CS_DBLCLKS, lpfnWndProc = &Proc, hInstance = inst,
                hIcon = _icon, hIconSm = AppIcon(16), hCursor = LoadCursorW(0, 32512 /* IDC_ARROW */), lpszClassName = name,
            };
            RegisterClassExW(&wc);
        }

        // Centered on the monitor under the mouse, sized for its DPI.
        GetCursorPos(out var cur);
        var mi = new MONITORINFO { cbSize = sizeof(MONITORINFO) };
        GetMonitorInfo(MonitorFromPoint(cur, 2), ref mi);
        var dpi = (int)GetDpiForSystem();
        int w = Math.Min(Scale(WidthDip, dpi), mi.rcWork.Width), h = Math.Min(Scale(HeightDip, dpi), mi.rcWork.Height);
        int x = mi.rcWork.left + (mi.rcWork.Width - w) / 2, y = mi.rcWork.top + (mi.rcWork.Height - h) / 2;

        Handle = CreateWindowExW(0, ClassName, "D7M Services", WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN, x, y, w, h, 0, 0, inst, 0);
        if (Handle == 0) throw new Exception($"Couldn't create the window (error {Marshal.GetLastPInvokeError()})");
        int round = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
        _retryBtn = CreateWindowExW(0, "BUTTON", "Try again", WS_CHILD | WS_TABSTOP | BS_PUSHBUTTON, 0, 0, 0, 0, Handle, RetryId, inst, 0);
        MakeFonts();
        // Re-apply the frame so WM_NCCALCSIZE removes the title bar before the first paint,
        // then grow the window by its invisible resize borders so the visible part has the intended size.
        SetWindowPos(Handle, 0, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | 0x20 /* SWP_FRAMECHANGED */);
        var (fx, fy) = Frame();
        SetWindowPos(Handle, 0, x - fx / 2, y, w + fx, h + fy, SWP_NOZORDER | SWP_NOACTIVATE);
        SingleInstance.Activated += () => UiThread.Post(BringToFront);
    }

    public void Show()
    {
        ShowWindow(Handle, SW_SHOWNORMAL);
        SetTimer(Handle, ProgressTimer, 30, 0);
        _ = StartAsync();
    }

    // ---------- commands from the UI, the tray and the bridge ----------
    public void Minimize() => ShowWindow(Handle, SW_MINIMIZE);
    public void ToggleMaximize() => ShowWindow(Handle, IsZoomed(Handle) ? SW_RESTORE : SW_MAXIMIZE);
    public void Close() => PostMessageW(Handle, WM_CLOSE, 0, 0);
    public void ExitApp() { _reallyClose = true; Close(); }

    public void SetTheme(string theme)
    {
        _dark = theme == "dark";
        Invalidate(Handle, true);
    }

    /// <summary>A minimized or hidden window's web view stops drawing, which saves CPU and battery, and asks WebView2
    /// to give back memory it can spare, which helps PCs with little RAM.</summary>
    private void SetWebVisible(bool on)
    {
        if (_web == null || _web.IsVisible == on) return;   // WM_SIZE repeats this while the window is resized
        _web.IsVisible = on;
        try { _web.CoreWebView2.MemoryUsageTargetLevel = on ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low; }
        catch { }   // older WebView2 runtimes don't have it
    }

    public void BringToFront()
    {
        if (!IsWindowVisible(Handle)) ShowWindow(Handle, SW_SHOW);
        if (IsIconic(Handle)) ShowWindow(Handle, SW_RESTORE);
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
        SetWindowPos(Handle, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
        SetForegroundWindow(Handle);
        if (_web != null) { SetWebVisible(_webShown); if (_webShown) _web.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); }
    }

    public string? PickFolder(string title, string? start) => FolderPicker.Show(Handle, title, start);

    // ---------- startup ----------
    private async Task StartAsync()
    {
        ShowWindow(_retryBtn, SW_HIDE);
        SetStatus("Starting…", -1);
        try
        {
            if (!WebViewRuntime.IsInstalled())
            {
                SetStatus("Installing the Microsoft Edge WebView2 runtime that D7M uses to draw its window. This happens once.", -1);
                await WebViewRuntime.InstallAsync(p => UiThread.Post(() => SetStatus(_status, p)));
                SetStatus("Starting…", -1);
            }

            var env = await CoreWebView2Environment.CreateAsync(null, Paths.WebViewData,
                new CoreWebView2EnvironmentOptions("--disable-features=msSmartScreenProtection"));
            _web = await env.CreateCoreWebView2ControllerAsync(Handle);
            _web.DefaultBackgroundColor = System.Drawing.Color.Transparent;
            _web.IsVisible = false;
            Layout();
            var core = _web.CoreWebView2;
            core.Settings.IsNonClientRegionSupportEnabled = true;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsPinchZoomEnabled = false;
            core.Settings.IsSwipeNavigationEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
#if DEBUG
            core.Settings.AreDevToolsEnabled = true;
#else
            core.Settings.AreDevToolsEnabled = false;
#endif
            core.AddWebResourceRequestedFilter($"https://{Host}/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, a) => a.Response = UiResources.Serve(core.Environment, a.Request.Uri);
            core.NewWindowRequested += (_, a) => { a.Handled = true; Shell.OpenUrl(a.Uri); };
            core.NavigationStarting += (_, a) =>
            {
                if (!a.Uri.StartsWith($"https://{Host}/", StringComparison.OrdinalIgnoreCase))
                {
                    a.Cancel = true;
                    Shell.OpenUrl(a.Uri);
                }
            };
            core.ProcessFailed += (_, a) => Log.Error($"The display engine stopped ({a.ProcessFailedKind}, {a.Reason})");

            _bridge = new Bridge(this, core);
            _tray = new Tray(this, _bridge);
            core.NavigationCompleted += (_, _) =>
            {
                if (_webShown) return;
                _webShown = true;
                KillTimer(Handle, ProgressTimer);
                SetWebVisible(!IsIconic(Handle) && IsWindowVisible(Handle));
                _web.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
                Invalidate(Handle, true);
            };
            // The version rides in the URL so the splash shows it before the boot checks answer.
            core.Navigate($"https://{Host}/index.html?v={Uri.EscapeDataString(SelfUpdate.Current)}{(StartPage != null ? "#" + StartPage : "")}");
        }
        catch (Exception ex)
        {
            Log.Error("Startup failed", ex);
            _web?.Close();
            _web = null;
            KillTimer(Handle, ProgressTimer);
            SetStatus("D7M couldn't start its display engine. Check your internet connection and try again.\n" + ex.Message, 0);
            ShowWindow(_retryBtn, SW_SHOW);
            Layout();
        }
    }

    private void SetStatus(string text, double progress)
    {
        _status = text;
        _progress = progress;
        if (!_webShown) Invalidate(Handle, false);
    }

    // ---------- layout and painting ----------
    private int Dpi => (int)GetDpiForWindow(Handle);
    private static int Scale(int v, int dpi) => v * dpi / 96;
    private int S(int v) => Scale(v, Dpi);

    private void MakeFonts()
    {
        foreach (var f in new[] { _fontTitle, _fontText, _fontBtn }) if (f != 0) DeleteObject(f);
        if (_iconBig != 0) DestroyIcon(_iconBig);
        _fontTitle = CreateFontW(-S(50), 0, 0, 0, 900, 0, 0, 0, 1, 0, 0, 5, 0, "Bahnschrift");
        _fontText = CreateFontW(-S(13), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        _fontBtn = CreateFontW(-S(13), 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        _iconBig = AppIcon(S(84));
        SendMessageW(_retryBtn, WM_SETFONT, _fontBtn, 1);
    }

    private void Layout()
    {
        GetClientRect(Handle, out var rc);
        if (_web != null)
        {
            var m = IsZoomed(Handle) ? 0 : S(MarginDip);
            _web.Bounds = new System.Drawing.Rectangle(m, m, Math.Max(0, rc.Width - 2 * m), Math.Max(0, rc.Height - 2 * m));
        }
        var (_, _, btn) = SplashRects(rc, 0);
        MoveWindow(_retryBtn, btn.left, btn.top, btn.Width, btn.Height, true);
    }

    /// <summary>Where the splash draws the status text, the progress bar and the retry button.</summary>
    private (RECT text, RECT bar, RECT btn) SplashRects(RECT rc, nint hdc)
    {
        int col = S(420), cx = rc.Width / 2;
        var text = new RECT { left = cx - col / 2, right = cx + col / 2 };
        int textH = S(40);
        if (hdc != 0)
        {
            var old = SelectObject(hdc, _fontText);
            var measure = text;
            DrawTextW(hdc, _status, -1, ref measure, 0x0400 | 0x0010 | 0x0001); // DT_CALCRECT | DT_WORDBREAK | DT_CENTER
            textH = measure.Height;
            SelectObject(hdc, old);
        }
        int total = S(84) + S(22) + S(60) + S(34) + textH + S(14) + S(4) + S(22) + S(36);
        int top = Math.Max(S(12), (rc.Height - total) / 2) + S(84) + S(22) + S(60) + S(34);
        text.top = top; text.bottom = top + textH;
        var bar = new RECT { left = text.left, right = text.right, top = text.bottom + S(14), bottom = text.bottom + S(18) };
        var btn = new RECT { left = cx - S(60), right = cx + S(60), top = bar.bottom + S(22), bottom = bar.bottom + S(58) };
        return (text, bar, btn);
    }

    private void Paint()
    {
        var hdc = BeginPaint(Handle, out var ps);
        GetClientRect(Handle, out var rc);
        if (_webShown)
        {
            // Only the thin resize margin around the web view shows.
            var b = CreateSolidBrush(_dark ? Rgb(0x0A, 0x0A, 0x10) : Rgb(0xF4, 0xF3, 0xF9));
            FillRect(hdc, rc, b);
            DeleteObject(b);
            EndPaint(Handle, ps);
            return;
        }
        var bg = CreateSolidBrush(Rgb(0x0A, 0x0A, 0x10));
        FillRect(hdc, rc, bg);
        DeleteObject(bg);
        SetBkMode(hdc, 1); // TRANSPARENT
        var (text, bar, _) = SplashRects(rc, hdc);
        int iconTop = text.top - S(34) - S(60) - S(22) - S(84);
        if (_iconBig != 0) DrawIconEx(hdc, rc.Width / 2 - S(42), iconTop, _iconBig, S(84), S(84), 0, 0, 3);

        var title = new RECT { left = 0, right = rc.Width, top = iconTop + S(84) + S(22), bottom = iconTop + S(84) + S(22) + S(60) };
        var old = SelectObject(hdc, _fontTitle);
        SetTextColor(hdc, Rgb(0xFF, 0xFF, 0xFF));
        DrawTextW(hdc, "D7M", -1, ref title, 0x0001 | 0x0004 | 0x0020); // DT_CENTER | DT_VCENTER | DT_SINGLELINE
        SelectObject(hdc, _fontText);
        SetTextColor(hdc, Rgb(0xED, 0xEB, 0xF7));
        DrawTextW(hdc, _status, -1, ref text, 0x0010 | 0x0001);
        SelectObject(hdc, old);

        var track = CreateSolidBrush(Rgb(0x25, 0x25, 0x34));
        var fill = CreateSolidBrush(Rgb(0x7B, 0x5C, 0xFF));
        FillRect(hdc, bar, track);
        var f = bar;
        if (_progress < 0)
        {
            // Indeterminate: a segment sweeping across the track.
            int seg = bar.Width * 3 / 10, span = bar.Width + seg;
            f.left = bar.left - seg + _phase * span / 100;
            f.right = f.left + seg;
            f.left = Math.Max(f.left, bar.left); f.right = Math.Min(f.right, bar.right);
        }
        else f.right = bar.left + (int)(bar.Width * Math.Clamp(_progress, 0, 100) / 100);
        if (f.right > f.left) FillRect(hdc, f, fill);
        DeleteObject(track); DeleteObject(fill);
        EndPaint(Handle, ps);
    }

    /// <summary>How much wider and taller the window is than what shows: the invisible resize borders.</summary>
    private (int x, int y) Frame()
    {
        if (IsZoomed(Handle)) return (0, 0);
        GetWindowRect(Handle, out var wr);
        GetClientRect(Handle, out var cr);
        return (wr.Width - cr.Width, wr.Height - cr.Height);
    }

    private int HitTest(nint lParam)
    {
        if (IsZoomed(Handle)) return HTCLIENT;
        var pt = new POINT { x = Loword(lParam), y = Hiword(lParam) };
        ScreenToClient(Handle, ref pt);
        GetClientRect(Handle, out var rc);
        int b = S(ResizeDip);
        bool l = pt.x < b, r = pt.x >= rc.right - b, t = pt.y < b, d = pt.y >= rc.bottom - b;
        return t && l ? HTTOPLEFT : t && r ? HTTOPRIGHT : d && l ? HTBOTTOMLEFT : d && r ? HTBOTTOMRIGHT
            : l ? HTLEFT : r ? HTRIGHT : t ? HTTOP : d ? HTBOTTOM : HTCLIENT;
    }

    // ---------- window messages ----------
    private unsafe nint? Handle_(uint msg, nint w, nint l)
    {
        if (msg == _taskbarCreated) { _tray?.Recreate(); return 0; }
        switch (msg)
        {
            case WM_NCCALCSIZE when w != 0:
                {
                    // No system title bar. When not maximized, Windows keeps its invisible resize borders
                    // outside the window on the left, right and bottom, so resizing works even over the web view.
                    if (IsZoomed(Handle)) return 0;
                    var r = (RECT*)l;
                    var top = r->top;
                    DefWindowProcW(Handle, msg, w, l);
                    r->top = top;
                    return 0;
                }
            case WM_NCACTIVATE:
                return DefWindowProcW(Handle, msg, w, -1); // keep Windows from drawing a caption on focus changes
            case WM_NCHITTEST:
                {
                    var hit = DefWindowProcW(Handle, msg, w, l);
                    return hit != HTCLIENT ? hit : HitTest(l);
                }
            case WM_GETMINMAXINFO:
                {
                    var mmi = (MINMAXINFO*)l;
                    var mon = MonitorFromWindow(Handle, 2);
                    if (mon != 0)
                    {
                        var mi = new MONITORINFO { cbSize = sizeof(MONITORINFO) };
                        GetMonitorInfo(mon, ref mi);
                        // Maximized fills the work area exactly (the taskbar stays visible).
                        mmi->ptMaxPosition.x = Math.Abs(mi.rcWork.left - mi.rcMonitor.left);
                        mmi->ptMaxPosition.y = Math.Abs(mi.rcWork.top - mi.rcMonitor.top);
                        mmi->ptMaxSize.x = mi.rcWork.Width;
                        mmi->ptMaxSize.y = mi.rcWork.Height;
                    }
                    var (fx, fy) = Frame();
                    mmi->ptMinTrackSize.x = S(MinWidthDip) + fx;
                    mmi->ptMinTrackSize.y = S(MinHeightDip) + fy;
                    return 0;
                }
            case WM_SIZE:
                if (_web != null)
                {
                    SetWebVisible(_webShown && (int)w != SIZE_MINIMIZED);
                    if ((int)w != SIZE_MINIMIZED) Layout();
                }
                else Layout();
                Invalidate(Handle, true);
                return 0;
            case WM_SHOWWINDOW:
                SetWebVisible(_webShown && w != 0 && !IsIconic(Handle));
                return null;
            case WM_MOVE:
                _web?.NotifyParentWindowPositionChanged();
                return null;
            case WM_ACTIVATE:
            case WM_SETFOCUS:
                if (_webShown && _web != null && (msg == WM_SETFOCUS || Loword(w) != 0)) _web.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
                return null;
            case WM_DPICHANGED:
                {
                    var r = (RECT*)l;
                    SetWindowPos(Handle, 0, r->left, r->top, r->Width, r->Height, SWP_NOZORDER | SWP_NOACTIVATE);
                    MakeFonts();
                    Layout();
                    return 0;
                }
            case WM_ERASEBKGND:
                return 1; // WM_PAINT fills everything
            case WM_PAINT:
                Paint();
                return 0;
            case WM_TIMER when w == (nint)ProgressTimer:
                if (_progress < 0 && !_webShown)
                {
                    _phase = (_phase + 2) % 100;
                    GetClientRect(Handle, out var rc);
                    var bar = SplashRects(rc, 0).bar;
                    bar.top -= 1; bar.bottom += 1;
                    InvalidateRect(Handle, &bar, false);
                }
                return 0;
            case WM_COMMAND when Loword(w) == RetryId:
                _ = StartAsync();
                return 0;
            case Tray.Message:
                _tray?.OnMessage(Loword(l));
                return 0;
            case WM_CLOSE:
                if (!_reallyClose && Settings.Current.TrayOnClose && _tray != null)
                {
                    ShowWindow(Handle, SW_HIDE);
                    _tray.Balloon();
                    return 0;
                }
                DestroyWindow(Handle);
                return 0;
            case WM_DESTROY:
                _tray?.Dispose();
                _bridge?.Dispose();
                _web?.Close();
                PostQuitMessage(0);
                return 0;
        }
        return null;
    }

    [UnmanagedCallersOnly]
    private static nint Proc(nint hwnd, uint msg, nint w, nint l)
    {
        var self = _instance;
        if (self == null || (self.Handle != 0 && self.Handle != hwnd)) return DefWindowProcW(hwnd, msg, w, l);
        if (self.Handle == 0) self.Handle = hwnd; // messages sent while CreateWindowExW is still running
        try
        {
            if (self.Handle_(msg, w, l) is { } r) return r;
        }
        catch (Exception ex) { Log.Error($"Window message 0x{msg:X4} failed", ex); }
        return DefWindowProcW(hwnd, msg, w, l);
    }
}
