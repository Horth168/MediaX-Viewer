using System.Reflection;

namespace MediaXViewer.Core;

public static class AppPaths
{
    public const string AppName = "MediaX Viewer";

    private static string? _dataFolderOverride;

    /// <summary>%LOCALAPPDATA%\MediaXViewer (settings, thumbnail cache, logs).</summary>
    public static string DataFolder => _dataFolderOverride ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MediaXViewer");

    public static string ThumbnailCacheFolder => Path.Combine(DataFolder, "thumbs");
    public static string LogFolder => Path.Combine(DataFolder, "logs");

    public static string AppFolder => AppContext.BaseDirectory;

    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "1.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    /// <summary>Used by tests to isolate settings and caches.</summary>
    internal static void OverrideDataFolder(string? folder) => _dataFolderOverride = folder;
}
