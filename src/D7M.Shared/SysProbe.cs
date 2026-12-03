namespace D7M.Core;

// Facts about this PC that decide which operating systems it can run well.
// Shared by the Windows and Linux hosts; the UI (systems.js) turns them into recommendations.

public record DiskInfo(string Name, double SizeGb, bool? Ssd, bool Nvme, bool System, string? PartStyle);

public record GpuInfo(string Name, string Vendor);

public record SysProbe(
    string Platform,        // "windows" | "linux"
    string Os,              // running OS, e.g. "Windows 11 Pro 26H2" or "Ubuntu 26.04 LTS"
    string Arch,            // "x64" | "arm64" | "x86"
    string Cpu,
    string CpuVendor,
    int Cores,
    int Threads,
    double Ghz,
    bool? Virt,             // hardware virtualization on (VT-x / AMD-V); null when unknown
    double RamGb,
    string Firmware,        // "uefi" | "bios" | "unknown"
    bool? SecureBoot,       // on / off; null when unknown
    string? Tpm,            // "2.0", "1.2" or null when none was found
    List<GpuInfo> Gpus,
    List<DiskInfo> Disks,
    double SystemFreeGb,
    string Board,
    bool InVm);

public static class SysText
{
    public static string GpuVendor(string name) =>
        name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || name.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ? "nvidia" :
        name.Contains("AMD", StringComparison.OrdinalIgnoreCase) || name.Contains("Radeon", StringComparison.OrdinalIgnoreCase) || name.Contains("ATI ", StringComparison.OrdinalIgnoreCase) ? "amd" :
        name.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? "intel" :
        name.Contains("Adreno", StringComparison.OrdinalIgnoreCase) || name.Contains("Qualcomm", StringComparison.OrdinalIgnoreCase) ? "qualcomm" : "other";

    public static bool LooksVirtual(string s) =>
        new[] { "VMware", "VirtualBox", "Virtual Machine", "KVM", "QEMU", "Hyper-V", "Parallels", "Xen", "innotek", "Bochs" }
            .Any(x => s.Contains(x, StringComparison.OrdinalIgnoreCase));
}
