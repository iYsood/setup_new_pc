using System.Management;
using System.Runtime.InteropServices;

namespace D7M.Core;

public record HwInfo(string Cpu, string CpuVendor, List<string> Gpus, string Board, string BoardVendor, string Ram, string Os, string OsBuild, List<string> MissingDrivers);

public record DriverItem(string Id, string Kind, string Device, string Tool, string Icon, string Method, string? Target, bool Installed, string? Version, double SizeMb, string? Url = null);

public static class Hardware
{
    private static List<ManagementObject> Q(string wql)
    {
        try { using var s = new ManagementObjectSearcher(wql); return s.Get().Cast<ManagementObject>().ToList(); }
        catch { return new(); }
    }
    private static string S(ManagementObject o, string p) => (o[p]?.ToString() ?? "").Trim();

    public static HwInfo Scan()
    {
        var cpu = Q("SELECT Name, Manufacturer FROM Win32_Processor").FirstOrDefault();
        var gpus = Q("SELECT Name, AdapterRAM FROM Win32_VideoController").Select(g => S(g, "Name"))
            .Where(n => n.Length > 0 && !n.Contains("Basic Display", StringComparison.OrdinalIgnoreCase) && !n.Contains("Virtual", StringComparison.OrdinalIgnoreCase)).ToList();
        var board = Q("SELECT Manufacturer, Product FROM Win32_BaseBoard").FirstOrDefault();
        var mem = Q("SELECT Capacity, Speed, SMBIOSMemoryType FROM Win32_PhysicalMemory");
        long bytes = mem.Sum(m => Convert.ToInt64(m["Capacity"] ?? 0L));
        var speed = mem.Select(m => Convert.ToInt32(m["Speed"] ?? 0)).DefaultIfEmpty(0).Max();
        var type = mem.Select(m => Convert.ToInt32(m["SMBIOSMemoryType"] ?? 0)).DefaultIfEmpty(0).Max() switch { 34 => "DDR5", 26 => "DDR4", 24 => "DDR3", _ => "RAM" };
        var os = Q("SELECT Caption, BuildNumber FROM Win32_OperatingSystem").FirstOrDefault();
        var display = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion", "") as string;
        var ubr = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR", 0);
        var missing = Q("SELECT Name, DeviceID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode = 28")
            .Select(p => S(p, "Name").Length > 0 ? S(p, "Name") : S(p, "DeviceID")).ToList();
        var boardVendor = board == null ? "" : S(board, "Manufacturer");
        return new HwInfo(
            cpu == null ? "Unknown CPU" : S(cpu, "Name"),
            cpu == null ? "" : S(cpu, "Manufacturer"),
            gpus,
            board == null ? "Unknown" : $"{Short(boardVendor)} {S(board, "Product")}".Trim(),
            boardVendor,
            $"{Math.Round(bytes / 1073741824.0)} GB {type}{(speed > 0 ? "-" + speed : "")}",
            (os == null ? "Windows" : S(os, "Caption").Replace("Microsoft ", "")) + (string.IsNullOrEmpty(display) ? "" : " " + display),
            os == null ? "" : $"{S(os, "BuildNumber")}.{ubr}",
            missing);
    }

    private static string Short(string vendor) =>
        vendor.Contains("Micro-Star", StringComparison.OrdinalIgnoreCase) ? "MSI" :
        vendor.Contains("ASUSTeK", StringComparison.OrdinalIgnoreCase) ? "ASUS" :
        vendor.Contains("Gigabyte", StringComparison.OrdinalIgnoreCase) ? "GIGABYTE" :
        vendor.Contains("ASRock", StringComparison.OrdinalIgnoreCase) ? "ASRock" :
        vendor.StartsWith("Dell", StringComparison.OrdinalIgnoreCase) ? "Dell" :
        vendor.StartsWith("Lenovo", StringComparison.OrdinalIgnoreCase) ? "Lenovo" :
        vendor.Contains("Hewlett", StringComparison.OrdinalIgnoreCase) ? "HP" : vendor;

    private static bool Has(string name) => Reg.Uninstalls().Any(u => u.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
    private static string? Ver(string name) => Reg.Uninstalls().FirstOrDefault(u => u.Name.Contains(name, StringComparison.OrdinalIgnoreCase))?.Version;

    /// <summary>Official tools for this PC's parts. Method is "winget" (installed by D7M) or "web" (opens the vendor's page).</summary>
    public static List<DriverItem> Recommend(HwInfo hw)
    {
        var list = new List<DriverItem>();
        foreach (var g in hw.Gpus)
        {
            if (g.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                list.Add(new DriverItem("gpu-nvidia", "gpu", g, "NVIDIA App", "ti-device-desktop", "winget", "XP8CLZL93F5Z4P", Has("NVIDIA app"), Ver("NVIDIA app"), 150));
            else if (g.Contains("AMD", StringComparison.OrdinalIgnoreCase) || g.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
                list.Add(new DriverItem("gpu-amd", "gpu", g, "AMD Software: Adrenalin Edition", "ti-device-desktop", "web", null, Has("AMD Software"), Ver("AMD Software"), 0, "https://www.amd.com/en/support/download/drivers.html"));
            else if (g.Contains("Intel", StringComparison.OrdinalIgnoreCase))
                list.Add(new DriverItem("gpu-intel", "gpu", g, "Intel Driver & Support Assistant", "ti-device-desktop", "winget", "Intel.IntelDriverAndSupportAssistant", Has("Driver & Support Assistant"), Ver("Driver & Support Assistant"), 30));
        }
        if (hw.CpuVendor.Contains("AMD", StringComparison.OrdinalIgnoreCase))
            list.Add(new DriverItem("cpu-amd", "cpu", hw.Cpu, "AMD Chipset Drivers", "ti-cpu", "web", null, Has("AMD Chipset Software"), Ver("AMD Chipset Software"), 0, "https://www.amd.com/en/support/download/drivers.html"));
        else if (hw.CpuVendor.Contains("Intel", StringComparison.OrdinalIgnoreCase) && !list.Any(d => d.Id == "gpu-intel"))
            list.Add(new DriverItem("cpu-intel", "cpu", hw.Cpu, "Intel Driver & Support Assistant", "ti-cpu", "winget", "Intel.IntelDriverAndSupportAssistant", Has("Driver & Support Assistant"), Ver("Driver & Support Assistant"), 30));

        var bv = hw.BoardVendor;
        if (bv.Contains("Micro-Star", StringComparison.OrdinalIgnoreCase) || bv.StartsWith("MSI", StringComparison.OrdinalIgnoreCase))
            list.Add(new DriverItem("board-msi", "board", hw.Board, "MSI Center", "ti-layout-board", "winget", "MSI.MSICenter", Has("MSI Center"), Ver("MSI Center"), 400));
        else if (bv.Contains("ASUS", StringComparison.OrdinalIgnoreCase))
            list.Add(new DriverItem("board-asus", "board", hw.Board, "Armoury Crate", "ti-layout-board", "winget", "Asus.ArmouryCrate", Has("Armoury Crate"), Ver("Armoury Crate"), 300));
        else if (bv.Contains("Gigabyte", StringComparison.OrdinalIgnoreCase))
            list.Add(new DriverItem("board-gigabyte", "board", hw.Board, "GIGABYTE Control Center", "ti-layout-board", "web", null, Has("GIGABYTE Control Center"), Ver("GIGABYTE Control Center"), 0, "https://www.gigabyte.com/Support/Consumer/Download"));
        else if (bv.Contains("ASRock", StringComparison.OrdinalIgnoreCase))
            list.Add(new DriverItem("board-asrock", "board", hw.Board, "ASRock support downloads", "ti-layout-board", "web", null, false, null, 0, "https://www.asrock.com/support/index.asp"));
        // Laptops and prebuilt PCs: the maker's own update tool covers every driver of the model.
        else if (bv.StartsWith("Dell", StringComparison.OrdinalIgnoreCase))
            list.Add(new DriverItem("pc-dell", "pc", hw.Board, "Dell Command | Update", "ti-device-laptop", "winget", "Dell.CommandUpdate", Has("Dell Command | Update"), Ver("Dell Command | Update"), 35));
        else if (bv.StartsWith("Lenovo", StringComparison.OrdinalIgnoreCase))
            list.Add(new DriverItem("pc-lenovo", "pc", hw.Board, "Lenovo System Update", "ti-device-laptop", "winget", "Lenovo.SystemUpdate", Has("Lenovo System Update"), Ver("Lenovo System Update"), 10));
        else if (bv.Equals("HP", StringComparison.OrdinalIgnoreCase) || bv.StartsWith("HP ", StringComparison.OrdinalIgnoreCase) || bv.Contains("Hewlett", StringComparison.OrdinalIgnoreCase))
            list.Add(new DriverItem("pc-hp", "pc", hw.Board, "HP Support Assistant", "ti-device-laptop", "winget", "HP.SupportAssistant", Has("HP Support Assistant"), Ver("HP Support Assistant"), 60));
        else if (bv.StartsWith("Acer", StringComparison.OrdinalIgnoreCase))
            list.Add(new DriverItem("pc-acer", "pc", hw.Board, "Acer drivers and manuals", "ti-device-laptop", "web", null, false, null, 0, "https://www.acer.com/support/drivers-and-manuals"));
        return list;
    }

    public static Task InstallWingetAsync(string id, InstallCtx ctx) => Winget.InstallAsync(id, ctx);

    // ---------- Windows Update drivers ----------
    public record WuDriver(string Id, string Title, string? Class, double SizeMb);
    private static readonly Dictionary<string, object> WuCache = new();

    public static Task<List<WuDriver>> SearchWindowsUpdateAsync() => Sta(() =>
    {
        var list = new List<WuDriver>();
        dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
        dynamic searcher = session.CreateUpdateSearcher();
        searcher.Online = true;
        dynamic result = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
        lock (WuCache) WuCache.Clear();
        for (int i = 0; i < result.Updates.Count; i++)
        {
            dynamic u = result.Updates.Item(i);
            string id = u.Identity.UpdateID;
            lock (WuCache) WuCache[id] = u;
            string? cls = null;
            try { cls = u.DriverClass; } catch { }
            double size = 0;
            try { size = Convert.ToDouble(u.MaxDownloadSize) / 1048576.0; } catch { }
            list.Add(new WuDriver(id, (string)u.Title, cls, size));
        }
        return list;
    });

    public static Task InstallWindowsUpdateAsync(string updateId, InstallCtx ctx) => Sta(() =>
    {
        dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
        dynamic searcher = session.CreateUpdateSearcher();
        dynamic found = searcher.Search($"UpdateID='{updateId.Replace("'", "")}'");
        if (found.Updates.Count == 0) throw new Exception("This driver is no longer offered by Windows Update");
        object u = found.Updates.Item(0);
        dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!)!;
        coll.Add(u);
        ctx.Report("download", 10, "Windows Update", 0, 0, 0);
        dynamic dl = session.CreateUpdateDownloader();
        dl.Updates = coll;
        dynamic dr = dl.Download();
        ctx.Install(40, "Windows Update");
        dynamic inst = session.CreateUpdateInstaller();
        inst.Updates = coll;
        dynamic ir = inst.Install();
        int rc = ir.ResultCode; // 2 = succeeded, 3 = succeeded with errors
        if (rc != 2 && rc != 3) throw new Exception($"Windows Update result code {rc}");
        ctx.Install(100, null);
        return true;
    });

    /// <summary>Hands-free: searches again when the job runs (after the maker's tool) and installs every driver offered.</summary>
    public static Task InstallAllWindowsUpdateAsync(InstallCtx ctx) => Sta(() =>
    {
        ctx.Install(2, "Windows Update");
        dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
        dynamic searcher = session.CreateUpdateSearcher();
        searcher.Online = true;
        dynamic found = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
        int n = found.Updates.Count;
        if (n == 0) { Log.Info("Windows Update has no driver updates for this PC"); ctx.Install(100, null); return true; }
        dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!)!;
        for (int i = 0; i < n; i++) coll.Add(found.Updates.Item(i));
        Log.Info($"Windows Update: installing {n} driver(s)");
        ctx.Install(10, $"Windows Update · {n}");
        dynamic dl = session.CreateUpdateDownloader();
        dl.Updates = coll;
        dl.Download();
        ctx.Install(45, $"Windows Update · {n}");
        dynamic inst = session.CreateUpdateInstaller();
        inst.Updates = coll;
        dynamic ir = inst.Install();
        int rc = ir.ResultCode; // 2 = succeeded, 3 = succeeded with errors
        if ((bool)ir.RebootRequired) ctx.RebootNeeded = true;
        if (rc != 2 && rc != 3) throw new Exception($"Windows Update result code {rc}");
        ctx.Install(100, null);
        return true;
    });

    private static Task<T> Sta<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>();
        var t = new Thread(() =>
        {
            try { tcs.SetResult(f()); } catch (Exception ex) { tcs.SetException(ex is COMException c ? new Exception($"Windows Update error 0x{c.HResult:X8}") : ex); }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        return tcs.Task;
    }
}
