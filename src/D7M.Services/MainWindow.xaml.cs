using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using D7M.Core;
using Microsoft.Web.WebView2.Core;

namespace D7M;

public partial class MainWindow : Window
{
    public const string Host = "app.d7m.local";
    private Bridge? _bridge;
    private Tray? _tray;
    internal bool ReallyClose;
    public static string? StartPage;

    public MainWindow()
    {
        InitializeComponent();
        Background = Settings.Current.Theme == "dark"
            ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0A, 0x0A, 0x10))
            : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF4, 0xF3, 0xF9));
        SourceInitialized += OnSourceInitialized;
        StateChanged += (_, _) => Web.Margin = new Thickness(WindowState == WindowState.Maximized ? 0 : 3);
        Loaded += async (_, _) => await StartAsync();
        Closing += OnClosing;
        SingleInstance.Activated += () => Dispatcher.Invoke(BringToFront);
    }

    public void BringToFront()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true; Topmost = false;
        Focus();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!ReallyClose && Settings.Current.TrayOnClose)
        {
            e.Cancel = true;
            Hide();
            _tray?.Balloon();
            return;
        }
        _tray?.Dispose();
        _bridge?.Dispose();
        Application.Current.Shutdown();
    }

    public void ExitApp()
    {
        ReallyClose = true;
        Close();
    }

    private async Task StartAsync()
    {
        NativeRetry.Visibility = Visibility.Collapsed;
        try
        {
            if (!WebViewRuntime.IsInstalled())
            {
                NativeStatus.Text = "Installing the Microsoft Edge WebView2 runtime that D7M uses to draw its window. This happens once.";
                await WebViewRuntime.InstallAsync(p => Dispatcher.Invoke(() =>
                {
                    NativeProgress.IsIndeterminate = p < 0;
                    if (p >= 0) NativeProgress.Value = p;
                }));
            }

            NativeStatus.Text = "Starting…";
            var env = await CoreWebView2Environment.CreateAsync(null, Paths.WebViewData,
                new CoreWebView2EnvironmentOptions("--disable-features=msSmartScreenProtection"));
            await Web.EnsureCoreWebView2Async(env);
            var core = Web.CoreWebView2;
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

            _bridge = new Bridge(this, core);
            _tray = new Tray(this, _bridge);
            core.NavigationCompleted += (_, _) =>
            {
                Web.Visibility = Visibility.Visible;
                Native.Visibility = Visibility.Collapsed;
            };
            // The version rides in the URL so the splash shows it before the boot checks answer.
            core.Navigate($"https://{Host}/index.html?v={Uri.EscapeDataString(D7M.Core.SelfUpdate.Current)}{(StartPage != null ? "#" + StartPage : "")}");
        }
        catch (Exception ex)
        {
            Log.Error("Startup failed", ex);
            NativeProgress.IsIndeterminate = false;
            NativeStatus.Text = "D7M couldn't start its display engine. Check your internet connection and try again.\n" + ex.Message;
            NativeRetry.Visibility = Visibility.Visible;
        }
    }

    private async void Retry_Click(object sender, RoutedEventArgs e) => await StartAsync();

    // ---------- native window plumbing ----------
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        int round = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_GETMINMAXINFO = 0x0024;
        if (msg == WM_GETMINMAXINFO)
        {
            var mon = MonitorFromWindow(hwnd, 2);
            if (mon != IntPtr.Zero)
            {
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                GetMonitorInfo(mon, ref mi);
                var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
                mmi.ptMaxPosition.x = Math.Abs(mi.rcWork.left - mi.rcMonitor.left);
                mmi.ptMaxPosition.y = Math.Abs(mi.rcWork.top - mi.rcMonitor.top);
                mmi.ptMaxSize.x = Math.Abs(mi.rcWork.right - mi.rcWork.left);
                mmi.ptMaxSize.y = Math.Abs(mi.rcWork.bottom - mi.rcWork.top);
                Marshal.StructureToPtr(mmi, lParam, true);
            }
        }
        return IntPtr.Zero;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MINMAXINFO { public POINT ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }
}
