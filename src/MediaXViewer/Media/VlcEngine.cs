using LibVLCSharp.Shared;
using MediaXViewer.Core;

namespace MediaXViewer.Media;

/// <summary>
/// Owns the shared libVLC instance. libVLC (bundled, LGPL) decodes video and audio with its
/// FFmpeg-based libavcodec module, so HEVC/H.265, H.264, AAC, FLAC, Opus etc. work without any
/// Windows codec extension or other installed media player.
/// </summary>
public static class VlcEngine
{
    private static readonly Lazy<Task<LibVLC>> Instance = new(() => Task.Run(Create), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Starts loading libVLC in the background (plugin scan takes a moment on first run).</summary>
    public static void Warmup() => _ = Instance.Value;

    public static Task<LibVLC> GetAsync() => Instance.Value;

    public static bool IsLoaded => Instance.IsValueCreated && Instance.Value.IsCompletedSuccessfully;

    public static string? LoadError { get; private set; }

    private static LibVLC Create()
    {
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var dir = Path.Combine(AppContext.BaseDirectory, "libvlc", "win-x64");
            if (Directory.Exists(dir)) LibVLCSharp.Shared.Core.Initialize(dir);
            else LibVLCSharp.Shared.Core.Initialize();

            var lib = new LibVLC(
                "--no-video-title-show",
                "--no-snapshot-preview",
                "--no-stats",
                "--no-osd",
                "--avcodec-hw=any",
                "--quiet");
            Log.Info($"libVLC {lib.Version} loaded in {sw.ElapsedMilliseconds} ms");
            return lib;
        }
        catch (Exception ex)
        {
            LoadError = ex.Message;
            Log.Error("libVLC could not be loaded", ex);
            throw;
        }
    }

    public static bool GeneratePluginCache()
    {
        try
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "libvlc", "win-x64");
            LibVLCSharp.Shared.Core.Initialize(dir);
            using var lib = new LibVLC("--reset-plugins-cache", "--quiet");
            var cache = Path.Combine(dir, "plugins", "plugins.dat");
            Log.Info("Plugin cache generated: " + File.Exists(cache));
            return File.Exists(cache);
        }
        catch (Exception ex)
        {
            Log.Error("Plugin cache generation failed", ex);
            return false;
        }
    }

    /// <summary>
    /// Releases a libVLC object a moment later. Disposing a Media immediately after its parse
    /// completes races with libVLC's preparser thread and can crash the process (seen with libVLC
    /// 3.0.24 / LibVLCSharp 3.10), so release is deferred.
    /// </summary>
    public static void DisposeLater(IDisposable? obj, int delayMs = 1500)
    {
        if (obj is null) return;
        _ = Task.Delay(delayMs).ContinueWith(_ =>
        {
            try { obj.Dispose(); }
            catch (Exception ex) { Log.Warn("Deferred libVLC release failed: " + ex.Message); }
        }, TaskScheduler.Default);
    }

    public static string FourCC(uint codec)
    {
        if (codec == 0) return "";
        var chars = new[]
        {
            (char)(codec & 0xFF), (char)((codec >> 8) & 0xFF), (char)((codec >> 16) & 0xFF), (char)((codec >> 24) & 0xFF),
        };
        return new string(chars).Trim('\0', ' ');
    }
}
