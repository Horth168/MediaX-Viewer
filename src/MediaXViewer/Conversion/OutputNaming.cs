namespace MediaXViewer.Conversion;

public static class OutputNaming
{
    /// <summary>First free path of the form <c>base.ext</c>, <c>base (2).ext</c>, <c>base (3).ext</c>…</summary>
    public static string UniquePath(string folder, string baseName, string extension)
    {
        var path = Path.Combine(folder, baseName + extension);
        for (int n = 2; File.Exists(path); n++)
        {
            path = Path.Combine(folder, $"{baseName} ({n}){extension}");
        }
        return path;
    }
}
