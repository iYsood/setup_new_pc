namespace D7M.Tests;

/// <summary>A throwaway folder laid out like an Apache or PHP install.</summary>
public sealed class TempDir : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("d7m-test-").FullName;

    public string Write(string rel, string text)
    {
        var p = Path.Combine(Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
        return p;
    }

    public string Read(string rel) => File.ReadAllText(Path.Combine(Root, rel));

    public void Dispose()
    {
        try { Directory.Delete(Root, true); } catch { }
    }
}
