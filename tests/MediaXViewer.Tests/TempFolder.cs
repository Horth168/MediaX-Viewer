namespace MediaXViewer.Tests;

/// <summary>A disposable temporary folder for test media (nothing is committed to the repository).</summary>
public sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        PathName = Path.Combine(Path.GetTempPath(), "MediaXViewerTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(PathName);
    }

    public string PathName { get; }

    public string File(string name) => Path.Combine(PathName, name);

    public string Touch(string name, DateTime? modified = null, int size = 1)
    {
        var p = File(name);
        System.IO.File.WriteAllBytes(p, new byte[size]);
        if (modified is { } m) System.IO.File.SetLastWriteTime(p, m);
        return p;
    }

    public void Dispose()
    {
        try { Directory.Delete(PathName, recursive: true); } catch (Exception) { }
    }
}
