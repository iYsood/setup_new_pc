using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace D7M.Core;

/// <summary>
/// Text the C# side shows to the user, from the same files as the UI: ui-src/locales/&lt;language&gt;.json.
/// A key is looked up in the file's "host" group first, then among the UI's own strings. Log lines stay in English.
/// </summary>
public static class Txt
{
    /// <summary>The language in use. Each app points this at its settings.</summary>
    public static Func<string> Language { get; set; } = () => "en";

    private static readonly Dictionary<string, JsonElement?> Files = new();

    public static string T(string key, params object?[] args) => In(Language(), key, args);

    /// <summary>The text in one language. A string the language doesn't have falls back to English.</summary>
    public static string In(string lang, string key, params object?[] args)
    {
        var text = Find(lang, key) ?? Find("en", key) ?? key;
        return Regex.Replace(text, @"\{(\d+)\}", m => int.Parse(m.Groups[1].Value) is var i && i < args.Length ? args[i]?.ToString() ?? "" : "");
    }

    public static bool Rtl => Load(Language()) is { } f && f.GetProperty("_meta").GetProperty("dir").GetString() == "rtl";

    /// <summary>An exception's message for the user: translated when D7M wrote it, as it came when Windows, .NET or a tool did.</summary>
    public static string Of(Exception ex) => ex is AppError e ? T(e.Key, e.Args) : ex.Message;

    private static string? Find(string lang, string key)
    {
        if (Load(lang) is not { } f) return null;
        if (f.TryGetProperty("host", out var host) && host.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String) return v.GetString();
        return f.TryGetProperty(key, out v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }

    private static JsonElement? Load(string lang)
    {
        lock (Files)
        {
            if (Files.TryGetValue(lang, out var f)) return f;
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream($"locales/{lang}.json");
            if (s != null) { using var doc = JsonDocument.Parse(s); f = doc.RootElement.Clone(); }
            return Files[lang] = f;
        }
    }
}

/// <summary>An error D7M explains to the user. Message is English, for the log; <see cref="Txt.Of"/> gives the user's language.</summary>
public sealed class AppError(string key, params object?[] args) : Exception(Txt.In("en", key, args))
{
    public string Key { get; } = key;
    public object?[] Args { get; } = args;
}
