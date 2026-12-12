using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace D7M.Core;

/// <summary>Reads what decides which OS this PC can run: firmware, Secure Boot, TPM, CPU, RAM, disks, GPU.</summary>
public static class SysCheck
{
    private static List<ManagementObject> Q(string wql, string scope = @"root\cimv2")
    {
        try { using var s = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(wql)); return s.Get().Cast<ManagementObject>().ToList(); }
        catch { return new(); }
    }
    private static string S(ManagementObject o, string p) { try { return (o[p]?.ToString() ?? "").Trim(); } catch { return ""; } }
    private static long L(ManagementObject o, string p) { try { return Convert.ToInt64(o[p] ?? 0L); } catch { return 0; } }

    public static SysProbe Probe()
    {
        var hw = Hardware.Scan();
        var cpu = Q("SELECT NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, VirtualizationFirmwareEnabled, Architecture FROM Win32_Processor");
        var cs = Q("SELECT Manufacturer, Model, HypervisorPresent, TotalPhysicalMemory FROM Win32_ComputerSystem").FirstOrDefault();
        int cores = cpu.Sum(c => (int)L(c, "NumberOfCores")), threads = cpu.Sum(c => (int)L(c, "NumberOfLogicalProcessors"));
        var ghz = cpu.Select(c => L(c, "MaxClockSpeed")).DefaultIfEmpty(0).Max() / 1000.0;
        var hyper = cs != null && S(cs, "HypervisorPresent").Equals("True", StringComparison.OrdinalIgnoreCase);
        bool? virt = cpu.Count == 0 ? null : hyper || cpu.Any(c => S(c, "VirtualizationFirmwareEnabled").Equals("True", StringComparison.OrdinalIgnoreCase));
        var arch = RuntimeInformation.OSArchitecture switch { Architecture.Arm64 => "arm64", Architecture.X86 => "x86", _ => "x64" };

        long ram = Q("SELECT Capacity FROM Win32_PhysicalMemory").Sum(m => L(m, "Capacity"));
        if (ram == 0 && cs != null) ram = L(cs, "TotalPhysicalMemory");

        var firmware = "unknown";
        try { if (GetFirmwareType(out var ft)) firmware = ft == 2 ? "uefi" : ft == 1 ? "bios" : "unknown"; } catch { }

        bool? secureBoot = null;
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
            if (k?.GetValue("UEFISecureBootEnabled") is int sb) secureBoot = sb == 1;
            else if (firmware == "bios") secureBoot = false;
        }
        catch { }

        string? tpm = null;
        var t = Q("SELECT SpecVersion, IsEnabled_InitialValue FROM Win32_Tpm", @"root\cimv2\Security\MicrosoftTpm").FirstOrDefault();
        if (t != null)
        {
            var spec = S(t, "SpecVersion").Split(',')[0].Trim();   // "2.0, 0, 1.59"
            tpm = spec.Length > 0 ? spec : "unknown";
        }

        var disks = new List<DiskInfo>();
        var parts = Q("SELECT Number, PartitionStyle, IsBoot, IsSystem FROM MSFT_Disk", @"root\Microsoft\Windows\Storage")
            .ToDictionary(d => S(d, "Number"), d => d);
        foreach (var p in Q("SELECT DeviceId, FriendlyName, Size, MediaType, BusType FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage"))
        {
            var bus = (int)L(p, "BusType");
            if (bus == 7) continue; // USB sticks are not install targets
            var media = (int)L(p, "MediaType");
            parts.TryGetValue(S(p, "DeviceId"), out var d);
            var style = d == null ? null : (int)L(d, "PartitionStyle") switch { 1 => "mbr", 2 => "gpt", _ => null };
            var system = d != null && (S(d, "IsBoot") == "True" || S(d, "IsSystem") == "True");
            disks.Add(new DiskInfo(S(p, "FriendlyName"), Math.Round(L(p, "Size") / 1e9), media switch { 4 or 5 => true, 3 => false, _ => bus == 17 ? true : null },
                bus == 17, system, style));
        }
        if (disks.Count == 0)
            foreach (var d in Q("SELECT Model, Size, InterfaceType, MediaType FROM Win32_DiskDrive"))
                if (S(d, "InterfaceType") != "USB")
                    disks.Add(new DiskInfo(S(d, "Model"), Math.Round(L(d, "Size") / 1e9), null, S(d, "Model").Contains("NVMe", StringComparison.OrdinalIgnoreCase), false, null));
        disks = disks.OrderByDescending(d => d.System).ThenByDescending(d => d.SizeGb).ToList();

        double free = 0;
        try { free = Math.Round(new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace / 1e9); } catch { }

        var model = cs == null ? "" : S(cs, "Manufacturer") + " " + S(cs, "Model");
        return new SysProbe("windows", hw.Os, arch, hw.Cpu, hw.CpuVendor, cores, threads, Math.Round(ghz, 1), virt,
            Math.Round(ram / 1073741824.0), firmware, secureBoot, tpm,
            hw.Gpus.Select(g => new GpuInfo(g, SysText.GpuVendor(g))).ToList(), disks, free, hw.Board,
            SysText.LooksVirtual(model) || SysText.LooksVirtual(hw.Board), CpuFeatures.Read());
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetFirmwareType(out int firmwareType);
}
