using System.Text.Json;

namespace D7M.Core;

public class Job
{
    public required string Key { get; init; }          // app id or driver id; the UI card it belongs to
    public required string Kind { get; init; }         // app | pkgs | winget | wu
    public required string Label { get; init; }
    public string? Target { get; init; }
    public JsonElement Options { get; init; }
    public string State { get; set; } = "queued";      // queued | active | done | failed | cancelled
    public string Phase { get; set; } = "download";    // download | install | pkg
    public double P { get; set; }
    public string? Detail { get; set; }
    public long Got { get; set; }
    public long Total { get; set; }
    public double Speed { get; set; }
    public string? Error { get; set; }
    public bool HasPkgs { get; set; }
    internal CancellationTokenSource Cts { get; } = new();
    internal DateTime LastSent;
}

public static class InstallEngine
{
    private static readonly object Gate = new();
    private static readonly List<Job> Batch = new();
    private static bool _running;
    public static event Action<Job>? Updated;
    public static event Action<Job>? Finished;
    public static event Action? QueueChanged;

    public static List<Job> Snapshot() { lock (Gate) return Batch.ToList(); }

    public static bool Busy(string key) { lock (Gate) return Batch.Any(j => j.Key == key && j.State is "queued" or "active"); }

    public static void Enqueue(Job job)
    {
        lock (Gate)
        {
            if (Batch.Any(j => j.Key == job.Key && j.State is "queued" or "active")) return;
            if (!_running) Batch.RemoveAll(j => j.State is "done" or "failed" or "cancelled");
            Batch.Add(job);
            Log.Info($"Queued {job.Label}");
            if (!_running) { _running = true; _ = Task.Run(WorkAsync); }
        }
        QueueChanged?.Invoke();
    }

    public static void Cancel(string key)
    {
        Job? j;
        lock (Gate) j = Batch.FirstOrDefault(x => x.Key == key && x.State is "queued" or "active");
        if (j == null) return;
        if (j.State == "queued") { lock (Gate) Batch.Remove(j); Log.Warn($"{j.Label} removed from the queue"); QueueChanged?.Invoke(); }
        else if (j.Phase == "download") { j.Cts.Cancel(); }
    }

    private static async Task WorkAsync()
    {
        while (true)
        {
            Job? job;
            lock (Gate)
            {
                job = Batch.FirstOrDefault(j => j.State == "queued");
                if (job == null) { _running = false; break; }
                job.State = "active";
            }
            QueueChanged?.Invoke();
            await RunAsync(job);
            Finished?.Invoke(job);
            QueueChanged?.Invoke();
        }
    }

    private static async Task RunAsync(Job job)
    {
        var ctx = new InstallCtx
        {
            AppId = job.Key, Ct = job.Cts.Token, Options = job.Options,
            Report = (phase, p, detail, got, total, speed) =>
            {
                var phaseChanged = job.Phase != phase;
                job.Phase = phase; job.P = Math.Clamp(p, 0, 100); job.Detail = detail;
                if (phase == "download") { job.Got = got; job.Total = total; job.Speed = speed; }
                if (phaseChanged || (DateTime.UtcNow - job.LastSent).TotalMilliseconds > 120)
                {
                    job.LastSent = DateTime.UtcNow;
                    Updated?.Invoke(job);
                }
            },
        };
        try
        {
            Log.Info($"Starting {job.Label}");
            switch (job.Kind)
            {
                case "app": await Catalog.Find(job.Key).Install(ctx); break;
                case "pkgs": job.Phase = "pkg"; await EditorPackages.InstallAsync(job.Key, ctx); break;
                case "winget": await Hardware.InstallWingetAsync(job.Target!, ctx); break;
                case "wu": await Hardware.InstallWindowsUpdateAsync(job.Target!, ctx); break;
            }
            job.State = "done"; job.P = 100;
            Log.Ok($"{job.Label} installed");
        }
        catch (OperationCanceledException)
        {
            job.State = "cancelled";
            Log.Warn($"{job.Label} cancelled");
        }
        catch (Exception ex)
        {
            job.State = "failed"; job.Error = ex.Message;
            Log.Error($"{job.Label} failed", ex);
        }
        Updated?.Invoke(job);
    }
}
