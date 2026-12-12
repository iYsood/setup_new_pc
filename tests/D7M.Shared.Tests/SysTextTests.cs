using D7M.Core;

namespace D7M.Shared.Tests;

public class SysTextTests
{
    [Theory]
    [InlineData("NVIDIA GeForce RTX 5080", "nvidia")]
    [InlineData("GeForce GTX 1050 Ti", "nvidia")]
    [InlineData("AMD Radeon RX 9070 XT", "amd")]
    [InlineData("Advanced Micro Devices, Inc. [AMD/ATI] Navi 31", "amd")]
    [InlineData("Intel(R) UHD Graphics 770", "intel")]
    [InlineData("Qualcomm(R) Adreno(TM) X1-85 GPU", "qualcomm")]
    [InlineData("Microsoft Basic Display Adapter", "other")]
    [InlineData("", "other")]
    public void GpuVendor(string name, string vendor) => Assert.Equal(vendor, SysText.GpuVendor(name));

    [Theory]
    [InlineData("VMware Virtual Platform", true)]
    [InlineData("innotek GmbH VirtualBox", true)]
    [InlineData("Microsoft Corporation Virtual Machine", true)]
    [InlineData("QEMU Standard PC (Q35 + ICH9, 2009)", true)]
    [InlineData("MSI MAG Z790 TOMAHAWK MAX WIFI", false)]
    [InlineData("Dell Inc. XPS 13 9350", false)]
    public void LooksVirtual(string board, bool vm) => Assert.Equal(vm, SysText.LooksVirtual(board));

    [Fact]
    public void CpuFeaturesReadsWhatEveryX64CpuHas()
    {
        var f = CpuFeatures.Read();
        if (!System.Runtime.Intrinsics.X86.X86Base.IsSupported) { Assert.Null(f); return; }
        Assert.NotNull(f);
        // Every 64-bit x86 CPU has PAE, SSE2 and LAHF; NX can be off in the BIOS, and CX16 is only missing on the first Athlon 64s.
        foreach (var x in new[] { "pae", "sse2", "lahf" }) Assert.Contains(x, f);
        Assert.All(f, x => Assert.Contains(x, new[] { "pae", "nx", "sse2", "cx16", "lahf", "sse4.2", "popcnt" }));
    }
}
