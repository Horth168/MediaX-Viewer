using System.Diagnostics;

namespace MediaXViewer.Core;

/// <summary>Tiny file logger (%LOCALAPPDATA%\MediaXViewer\logs\mediax.log, rotated at 1 MB).</summary>
public static class Log
{
    private static readonly object Gate = new();

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : message + Environment.NewLine + ex);

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
        Debug.WriteLine(line);
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogFolder);
                var file = Path.Combine(AppPaths.LogFolder, "mediax.log");
                var info = new FileInfo(file);
                if (info.Exists && info.Length > 1024 * 1024)
                {
                    File.Move(file, file + ".old", overwrite: true);
                }
                File.AppendAllText(file, line + Environment.NewLine);
            }
        }
        catch (Exception)
        {
            // Logging must never crash the viewer.
        }
    }
}
