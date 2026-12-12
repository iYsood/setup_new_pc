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
    bool InVm,
    List<string>? CpuFlags = null);   // x86/x64 features older Windows versions need (see CpuFeatures); null on ARM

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

/// <summary>CPU features that decide which Windows a PC can run, read with CPUID (so it works the same on both hosts).
/// Windows 8, 8.1 and 10 refuse to install without PAE, NX and SSE2; their 64-bit editions also need CX16 and LAHF/SAHF;
/// Windows 11 24H2 and later need SSE4.2 and POPCNT. (PrefetchW is left out: Intel CPUs before Broadwell don't report
/// it, yet run 64-bit Windows 10.) NX turned off in the BIOS (XD/NX bit) reads as missing.</summary>
public static class CpuFeatures
{
    public static List<string>? Read()
    {
        if (!System.Runtime.Intrinsics.X86.X86Base.IsSupported) return null;
        var f = new List<string>();
        var (_, _, ecx1, edx1) = System.Runtime.Intrinsics.X86.X86Base.CpuId(1, 0);
        if ((edx1 & (1 << 6)) != 0) f.Add("pae");
        if ((edx1 & (1 << 26)) != 0) f.Add("sse2");
        if ((ecx1 & (1 << 13)) != 0) f.Add("cx16");
        if ((ecx1 & (1 << 20)) != 0) f.Add("sse4.2");
        if ((ecx1 & (1 << 23)) != 0) f.Add("popcnt");
        var (maxExt, _, _, _) = System.Runtime.Intrinsics.X86.X86Base.CpuId(unchecked((int)0x80000000), 0);
        if ((uint)maxExt >= 0x80000001)
        {
            var (_, _, ecx, edx) = System.Runtime.Intrinsics.X86.X86Base.CpuId(unchecked((int)0x80000001), 0);
            if ((edx & (1 << 20)) != 0) f.Add("nx");
            if ((ecx & 1) != 0) f.Add("lahf");
        }
        return f;
    }
}
