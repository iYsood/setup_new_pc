using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace D7M.Core;

/// <summary>Restart detection and scheduling for hands-free mode.</summary>
public static class Reboot
{
    public const string TaskName = "D7M Services Resume";

    public static bool Pending()
    {
        bool Exists(string path)
        {
            try { using var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(path); return k != null; }
            catch { return false; }
        }
        return Exists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")
            || Exists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
    }

    public static void Schedule(int seconds)
    {
        var exe = Environment.ProcessPath!;
        var user = $"{Environment.UserDomainName}\\{Environment.UserName}";
        Shell.RunSync("schtasks.exe", $"/Create /TN \"{TaskName}\" /TR \"\\\"{exe}\\\" --resume\" /SC ONLOGON /RU \"{user}\" /IT /RL HIGHEST /F");
        Shell.RunSync("shutdown.exe", $"/r /t {seconds} /c \"D7M Services is restarting Windows to finish an installation. It continues after you sign in.\"");
    }

    public static void Now()
    {
        Shell.RunSync("shutdown.exe", "/a");
        Shell.RunSync("shutdown.exe", "/r /t 0");
    }

    public static void Abort()
    {
        Shell.RunSync("shutdown.exe", "/a");
        DeleteTask();
    }

    public static void DeleteTask() => Shell.RunSync("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F");
}

/// <summary>Queue saved across a restart. Encrypted for the current user because it can hold the MariaDB password.</summary>
public static class Resume
{
    private record Saved(string Key, string Kind, string Label, string? Target, string Options, bool HasPkgs);
    private static string File_ => Path.Combine(Paths.Data, "resume.bin");

    public static bool Exists => File.Exists(File_);

    public static void Save(IEnumerable<Job> jobs)
    {
        var list = jobs.Select(j => new Saved(j.Key, j.Kind, j.Label, j.Target, j.Options.ValueKind == JsonValueKind.Undefined ? "null" : j.Options.GetRawText(), j.HasPkgs)).ToList();
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(list));
        File.WriteAllBytes(File_, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
    }

    public static List<Job> Load()
    {
        try
        {
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(File_), null, DataProtectionScope.CurrentUser);
            var list = JsonSerializer.Deserialize<List<Saved>>(Encoding.UTF8.GetString(bytes)) ?? new();
            return list.Select(s => new Job
            {
                Key = s.Key, Kind = s.Kind, Label = s.Label, Target = s.Target, HasPkgs = s.HasPkgs,
                Options = JsonDocument.Parse(s.Options).RootElement.Clone(),
            }).ToList();
        }
        catch (Exception ex) { Log.Warn("Couldn't read the saved queue: " + ex.Message); return new(); }
    }

    public static void Clear() { try { File.Delete(File_); } catch { } }
}

/// <summary>Keeps Windows from sleeping while installs run.</summary>
public static class KeepAwake
{
    private const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x00000001;
    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
    private static bool _on;
    /// <summary>Call on the UI thread.</summary>
    public static void Set(bool on)
    {
        if (on == _on) return;
        _on = on;
        SetThreadExecutionState(on ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED : ES_CONTINUOUS);
    }
}

/// <summary>Small string protection helper for secrets kept in settings.</summary>
public static class Secret
{
    public static string Protect(string plain) =>
        string.IsNullOrEmpty(plain) ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser));
    public static string Unprotect(string? cipher)
    {
        if (string.IsNullOrEmpty(cipher)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(cipher), null, DataProtectionScope.CurrentUser)); }
        catch { return ""; }
    }
}
