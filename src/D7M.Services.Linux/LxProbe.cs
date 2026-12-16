using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using D7M.Core;

namespace D7M.Linux;

/// <summary>The same facts as the Windows probe, read from /proc, /sys, lsblk and lspci.</summary>
public static class LxProbe
{
    private static string R(string path) { try { return File.Exists(path) ? File.ReadAllText(path).Trim() : ""; } catch { return ""; } }

    public static async Task<SysProbe> ProbeAsync()
    {
        var cpuinfo = R("/proc/cpuinfo");
        string Field(string name) => Regex.Match(cpuinfo, $@"^{name}\s*:\s*(.+)$", RegexOptions.Multiline).Groups[1].Value.Trim();
        var cpu = Field("model name");
        if (cpu.Length == 0) cpu = Field("Hardware") is { Length: > 0 } h ? h : (await Sh.Out("lscpu")).Split('\n').FirstOrDefault(l => l.StartsWith("Model name"))?.Split(':', 2)[1].Trim() ?? Txt.T("unknownCpu");
        var vendor = Field("vendor_id");
        var threads = Environment.ProcessorCount;
        var cores = Regex.Matches(cpuinfo, @"^physical id\s*:\s*(\d+)[\s\S]*?^core id\s*:\s*(\d+)", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value + ":" + m.Groups[2].Value).Distinct().Count();
        if (cores == 0) cores = threads;
        var flags = Field("flags");
        bool? virt = flags.Length == 0 ? null : Regex.IsMatch(flags, @"\b(vmx|svm)\b");
        double ghz = 0;
        if (double.TryParse(R("/sys/devices/system/cpu/cpu0/cpufreq/cpuinfo_max_freq"), out var khz)) ghz = Math.Round(khz / 1e6, 1);
        else if (double.TryParse(Field("cpu MHz"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var mhz)) ghz = Math.Round(mhz / 1000, 1);

        var memKb = Regex.Match(R("/proc/meminfo"), @"MemTotal:\s+(\d+)").Groups[1].Value;
        var ramGb = double.TryParse(memKb, out var kb) ? Math.Round(kb / 1048576.0) : 0;

        var uefi = Directory.Exists("/sys/firmware/efi");
        bool? sb = null;
        if (uefi)
        {
            try
            {
                var f = Directory.GetFiles("/sys/firmware/efi/efivars", "SecureBoot-*").FirstOrDefault();
                if (f != null) { var b = File.ReadAllBytes(f); sb = b.Length > 0 && b[^1] == 1; }
            }
            catch { }
            if (sb == null)
            {
                var m = await Sh.Out("mokutil", "--sb-state");
                if (m.Length > 0) sb = m.Contains("enabled", StringComparison.OrdinalIgnoreCase);
            }
        }
        else sb = false;

        string? tpm = null;
        if (Directory.Exists("/sys/class/tpm/tpm0"))
        {
            var major = R("/sys/class/tpm/tpm0/tpm_version_major");
            tpm = major == "2" ? "2.0" : major == "1" ? "1.2" : Directory.Exists("/sys/class/tpm/tpm0/device") ? "2.0" : "unknown";
        }

        var gpus = new List<GpuInfo>();
        foreach (var l in (await Sh.Out("lspci")).Split('\n'))
        {
            var m = Regex.Match(l, @"(?:VGA compatible controller|3D controller|Display controller):\s*(.+)$");
            if (!m.Success) continue;
            var name = Regex.Replace(m.Groups[1].Value, @"\s*\(rev [0-9a-f]+\)$", "");
            var bracket = Regex.Match(name, @"\[(.+?)\](?!.*\[)");   // "NVIDIA Corporation AD103 [GeForce RTX 4080]" -> keep the marketing name
            var gv = SysText.GpuVendor(name);
            var prefix = gv switch { "nvidia" => "NVIDIA", "amd" => "AMD", "intel" => "Intel", _ => Regex.Match(name, @"^(\w+)").Value };
            var nice = bracket.Success && !bracket.Groups[1].Value.Contains('/') ? $"{prefix} {bracket.Groups[1].Value}" : name.Replace("Corporation", "");
            gpus.Add(new GpuInfo(Regex.Replace(nice, @"\s+", " ").Trim(), gv));
        }

        var disks = new List<DiskInfo>();
        try
        {
            var (code, json) = await Sh.RunAsync("lsblk", "-J", "-b", "-o", "NAME,SIZE,ROTA,TRAN,MODEL,TYPE,PTTYPE,MOUNTPOINTS");
            if (code != 0) (code, json) = await Sh.RunAsync("lsblk", "-J", "-b", "-o", "NAME,SIZE,ROTA,TRAN,MODEL,TYPE,PTTYPE,MOUNTPOINT");
            if (code == 0)
            {
                using var doc = JsonDocument.Parse(json);
                foreach (var d in doc.RootElement.GetProperty("blockdevices").EnumerateArray())
                {
                    if (S(d, "type") != "disk") continue;
                    var tran = S(d, "tran");
                    if (tran == "usb" || S(d, "name").StartsWith("zram") || S(d, "name").StartsWith("loop")) continue;
                    var size = d.TryGetProperty("size", out var s) ? (s.ValueKind == JsonValueKind.Number ? s.GetDouble() : double.TryParse(s.GetString(), out var sv) ? sv : 0) : 0;
                    bool? rota = d.TryGetProperty("rota", out var r) ? r.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => r.GetString() == "1", _ => null } : null;
                    var system = HasRoot(d);
                    var model = S(d, "model");
                    disks.Add(new DiskInfo(model.Length > 0 ? model : S(d, "name"), Math.Round(size / 1e9), rota == null ? null : !rota, tran == "nvme" || S(d, "name").StartsWith("nvme"),
                        system, S(d, "pttype") is "gpt" or "dos" ? (S(d, "pttype") == "dos" ? "mbr" : "gpt") : null));
                }
            }
        }
        catch (Exception ex) { Log.Warn("lsblk failed: " + ex.Message); }
        disks = disks.OrderByDescending(d => d.System).ThenByDescending(d => d.SizeGb).ToList();

        double free = 0;
        try { free = Math.Round(new DriveInfo("/").AvailableFreeSpace / 1e9); } catch { }

        var boardVendor = R("/sys/class/dmi/id/board_vendor");
        var board = $"{boardVendor} {R("/sys/class/dmi/id/board_name")}".Trim();
        var product = $"{R("/sys/class/dmi/id/sys_vendor")} {R("/sys/class/dmi/id/product_name")}";
        var inVm = SysText.LooksVirtual(product) || (await Sh.Out("systemd-detect-virt") is { Length: > 0 } v && v != "none");

        var arch = RuntimeInformation.OSArchitecture switch { Architecture.Arm64 => "arm64", Architecture.X86 => "x86", _ => "x64" };
        return new SysProbe("linux", Distro.Pretty, arch, cpu, vendor, cores, threads, ghz, virt, ramGb, uefi ? "uefi" : "bios", sb, tpm,
            gpus, disks, free, board.Length > 0 ? board : "Unknown", inVm, CpuFeatures.Read());
    }

    private static string S(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static bool HasRoot(JsonElement d)
    {
        if (d.TryGetProperty("mountpoint", out var mp) && mp.ValueKind == JsonValueKind.String && mp.GetString() == "/") return true;
        if (d.TryGetProperty("mountpoints", out var mps) && mps.ValueKind == JsonValueKind.Array && mps.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == "/")) return true;
        return d.TryGetProperty("children", out var ch) && ch.ValueKind == JsonValueKind.Array && ch.EnumerateArray().Any(HasRoot);
    }
}
