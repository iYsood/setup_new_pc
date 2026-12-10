using System.Text;
using System.Text.Json;

namespace D7M.Core;

public class Job
{
    public required string Key { get; init; }          // app id or driver id; the UI card it belongs to
    public required string Kind { get; init; }         // app | pkgs | winget | wu | vendor | wuall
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
    public DateTime? Started { get; set; }
    public DateTime? Ended { get; set; }
    internal CancellationTokenSource Cts { get; } = new();
    internal DateTime LastSent;
}

public record ReportItem(string Label, string State, string? Error, int Seconds);
public record BatchReport(DateTime Started, DateTime Ended, List<ReportItem> Items, string File, bool Unattended);

public static class InstallEngine
{
    private static readonly object Gate = new();
    private static readonly List<Job> Batch = new();
    private static bool _running, _paused;
    private static DateTime _batchStart;
    public static bool Unattended { get; set; }
    public static bool Paused => _paused;

    public static event Action<Job>? Updated;
    public static event Action<Job>? Finished;
    public static event Action? QueueChanged;
    public static event Action<BatchReport>? BatchDone;
    public static event Action<int>? RebootScheduled;

    public static List<Job> Snapshot() { lock (Gate) return Batch.ToList(); }
    public static bool AnyLive() { lock (Gate) return Batch.Any(j => j.State is "queued" or "active"); }

    public static void Enqueue(Job job)
    {
        lock (Gate)
        {
            if (Batch.Any(j => j.Key == job.Key && j.State is "queued" or "active")) return;
            if (!_running && !_paused)
            {
                Batch.RemoveAll(j => j.State is "done" or "failed" or "cancelled");
                if (!Batch.Any()) _batchStart = DateTime.Now;
            }
            Batch.Add(job);
            Log.Info($"Queued {job.Label}");
            if (!_running && !_paused) { _running = true; _ = Task.Run(WorkAsync); }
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

    /// <summary>Called when the user cancels a scheduled restart: carry on without restarting.</summary>
    public static void ContinueWithoutReboot()
    {
        Reboot.Abort();
        Resume.Clear();
        lock (Gate)
        {
            _paused = false;
            if (!_running && Batch.Any(j => j.State == "queued")) { _running = true; _ = Task.Run(WorkAsync); }
        }
        Log.Warn("Restart cancelled; continuing the queue without restarting");
        QueueChanged?.Invoke();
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
                job.Started = DateTime.Now;
            }
            QueueChanged?.Invoke();
            var reboot = await RunAsync(job);
            job.Ended = DateTime.Now;
            Finished?.Invoke(job);
            QueueChanged?.Invoke();

            bool more;
            lock (Gate) more = Batch.Any(j => j.State == "queued");
            if (Unattended && more && (reboot || Reboot.Pending()))
            {
                List<Job> rest;
                lock (Gate) { rest = Batch.Where(j => j.State == "queued").ToList(); _paused = true; _running = false; }
                Resume.Save(rest);
                Reboot.Schedule(60);
                Log.Warn($"A restart is needed. Windows restarts in 60 seconds and D7M continues with {rest.Count} more item(s) after you sign in.");
                RebootScheduled?.Invoke(60);
                return;
            }
        }
        FinishBatch();
    }

    private static void FinishBatch()
    {
        List<Job> jobs;
        lock (Gate) jobs = Batch.ToList();
        if (jobs.Count == 0) return;
        var items = jobs.Select(j => new ReportItem(j.Label, j.State, j.Error,
            j.Started != null && j.Ended != null ? (int)(j.Ended.Value - j.Started.Value).TotalSeconds : 0)).ToList();
        var file = Path.Combine(Paths.Logs, $"report-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        var sb = new StringBuilder();
        sb.AppendLine($"D7M Services install report · {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine(new string('-', 60));
        foreach (var i in items)
            sb.AppendLine($"{(i.State == "done" ? "OK  " : i.State == "failed" ? "FAIL" : i.State.ToUpperInvariant()),-9} {i.Label,-32} {i.Seconds,5}s{(i.Error != null ? "  " + i.Error : "")}");
        sb.AppendLine(new string('-', 60));
        sb.AppendLine($"{items.Count(i => i.State == "done")} installed, {items.Count(i => i.State == "failed")} failed, {(int)(DateTime.Now - _batchStart).TotalMinutes} min");
        try { File.WriteAllText(file, sb.ToString()); } catch { }
        var report = new BatchReport(_batchStart, DateTime.Now, items, file, Unattended);
        if (Unattended) { Resume.Clear(); Reboot.DeleteTask(); }
        Unattended = false;
        Log.Info($"Queue finished: {items.Count(i => i.State == "done")} installed, {items.Count(i => i.State == "failed")} failed");
        BatchDone?.Invoke(report);
    }

    /// <summary>Runs one job. Returns true when the installer asked for a restart.</summary>
    private static async Task<bool> RunAsync(Job job)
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
                case "winget": await Winget.InstallAsync(job.Target!, ctx); break;
                case "wu": await Hardware.InstallWindowsUpdateAsync(job.Target!, ctx); break;
                case "vendor": await DriverAuto.RunVendorAsync(job.Target!, ctx); break;
                case "wuall": await Hardware.InstallAllWindowsUpdateAsync(ctx); break;
            }
            job.State = "done"; job.P = 100;
            Log.Ok($"{job.Label} installed{(ctx.RebootNeeded ? " (restart needed)" : "")}");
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
        return ctx.RebootNeeded;
    }
}
