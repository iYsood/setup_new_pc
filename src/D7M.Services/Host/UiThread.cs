using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using D7M.Core;
using static D7M.Host.Win32;

namespace D7M.Host;

/// <summary>
/// The UI thread's dispatcher: a hidden message-only window that runs posted work between window messages.
/// It keeps running during window drags, menus and dialogs, and it is the SynchronizationContext for awaits on this thread.
/// </summary>
internal sealed class UiThread : SynchronizationContext
{
    private const uint WM_RUN = WM_APP + 1;
    private static UiThread? _ctx;
    private static int _threadId;
    private readonly ConcurrentQueue<(SendOrPostCallback cb, object? state)> _queue = new();
    private nint _hwnd;

    public static unsafe void Init()
    {
        _threadId = Environment.CurrentManagedThreadId;
        _ctx = new UiThread();
        fixed (char* name = "D7M.UiThread")
        {
            var wc = new WNDCLASSEXW { cbSize = (uint)sizeof(WNDCLASSEXW), lpfnWndProc = &Proc, hInstance = GetModuleHandleW(null), lpszClassName = name };
            RegisterClassExW(&wc);
        }
        _ctx._hwnd = CreateWindowExW(0, "D7M.UiThread", null, 0, 0, 0, 0, 0, HWND_MESSAGE, 0, GetModuleHandleW(null), 0);
        SetSynchronizationContext(_ctx);
    }

    public static bool OnUiThread => Environment.CurrentManagedThreadId == _threadId;

    /// <summary>Runs an action on the UI thread (later, unless already on it).</summary>
    public static void Post(Action a) => _ctx!.Post(_ => a(), null);

    public static Task<T> InvokeAsync<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ctx!.Post(_ => { try { tcs.SetResult(f()); } catch (Exception ex) { tcs.SetException(ex); } }, null);
        return tcs.Task;
    }

    /// <summary>Pumps messages until the main window posts WM_QUIT.</summary>
    public static int Run()
    {
        while (GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            TranslateMessage(msg);
            DispatchMessageW(msg);
        }
        return 0;
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        _queue.Enqueue((d, state));
        PostMessageW(_hwnd, WM_RUN, 0, 0);
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (OnUiThread) { d(state); return; }
        using var done = new ManualResetEventSlim();
        Exception? error = null;
        Post(_ => { try { d(state); } catch (Exception ex) { error = ex; } finally { done.Set(); } }, null);
        done.Wait();
        if (error != null) throw error;
    }

    public override SynchronizationContext CreateCopy() => this;

    private void Drain()
    {
        while (_queue.TryDequeue(out var w))
        {
            try { w.cb(w.state); }
            catch (Exception ex) { Log.Error("Unhandled UI exception", ex); }
        }
    }

    [UnmanagedCallersOnly]
    private static nint Proc(nint hwnd, uint msg, nint w, nint l)
    {
        if (msg == WM_RUN) { _ctx?.Drain(); return 0; }
        return DefWindowProcW(hwnd, msg, w, l);
    }
}
