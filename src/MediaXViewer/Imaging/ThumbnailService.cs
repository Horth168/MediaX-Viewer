using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MediaXViewer.Core;
using MediaXViewer.Media;

namespace MediaXViewer.Imaging;

/// <summary>
/// Background thumbnail generation with a disk cache (%LOCALAPPDATA%\MediaXViewer\thumbs) and an
/// in-memory LRU. Requests are processed newest-first so the thumbnails the user is looking at appear
/// before ones that scrolled away.
/// </summary>
public sealed class ThumbnailService : IDisposable
{
    public const int ThumbSize = 176;
    private const int MaxInMemory = 500;
    private const int WorkerCount = 3;

    private readonly Dispatcher _dispatcher;
    private readonly object _gate = new();
    private readonly LinkedList<MediaItem> _pending = new();
    private readonly HashSet<MediaItem> _pendingSet = new();
    private readonly LinkedList<MediaItem> _loaded = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _videoGate = new(1);
    private int _generation;

    public ThumbnailService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        MediaItem.ThumbnailRequested = Enqueue;
        for (int i = 0; i < WorkerCount; i++)
        {
            var t = new Thread(WorkerLoop) { IsBackground = true, Name = "Thumbnail worker " + i, Priority = ThreadPriority.BelowNormal };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
    }

    public static string CacheFolder => AppPaths.ThumbnailCacheFolder;

    /// <summary>Drops queued work (call when the browsing list changes).</summary>
    public void CancelPending()
    {
        List<MediaItem> dropped;
        lock (_gate)
        {
            _generation++;
            dropped = _pending.ToList();
            _pending.Clear();
            _pendingSet.Clear();
        }
        // Allow them to be requested again if they become visible later.
        foreach (var item in dropped) item.ResetThumbnail();
    }

    public void Enqueue(MediaItem item)
    {
        lock (_gate)
        {
            if (_pendingSet.Add(item))
            {
                _pending.AddFirst(item);
                _signal.Release();
            }
        }
    }

    private void WorkerLoop()
    {
        var token = _cts.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                _signal.Wait(token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            MediaItem? item;
            int generation;
            lock (_gate)
            {
                item = _pending.First?.Value;
                if (item is null) continue;
                _pending.RemoveFirst();
                _pendingSet.Remove(item);
                generation = _generation;
            }

            BitmapSource? thumb = null;
            try
            {
                thumb = GetOrCreate(item, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Log.Info($"Thumbnail failed for {item.Path}: {ex.Message}");
            }

            _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (generation != _generation && thumb is null) return;
                item.SetThumbnail(thumb);
                if (thumb is not null) TrackLoaded(item);
            });
        }
    }

    private void TrackLoaded(MediaItem item)
    {
        _loaded.Remove(item);
        _loaded.AddFirst(item);
        while (_loaded.Count > MaxInMemory)
        {
            var old = _loaded.Last!.Value;
            _loaded.RemoveLast();
            old.ResetThumbnail();
        }
    }

    internal static string CacheKey(string path, long size, DateTime modified)
    {
        var data = Encoding.UTF8.GetBytes($"{path.ToLowerInvariant()}|{size}|{modified.ToUniversalTime().Ticks}|{ThumbSize}");
        return Convert.ToHexString(SHA1.HashData(data));
    }

    private BitmapSource? GetOrCreate(MediaItem item, CancellationToken ct)
    {
        if (!File.Exists(item.Path)) return null;
        item.Refresh();
        var key = CacheKey(item.Path, item.Size, item.Modified);
        var cacheFile = Path.Combine(CacheFolder, key[..2], key + ".jpg");

        if (File.Exists(cacheFile))
        {
            try
            {
                return LoadJpeg(cacheFile);
            }
            catch (Exception)
            {
                TryDelete(cacheFile);
            }
        }

        var thumb = Create(item, ct);
        if (thumb is not null)
        {
            SaveJpeg(thumb, cacheFile);
        }
        return thumb;
    }

    private BitmapSource? Create(MediaItem item, CancellationToken ct)
    {
        switch (item.Kind)
        {
            case MediaKind.Image:
                if (item.Extension is ".heic" or ".heif" or ".avif")
                {
                    // Windows' own HEIF thumbnailer (if the extension is installed) is the fastest route.
                    var shell = ShellThumbnail.TryGet(item.Path, ThumbSize);
                    if (shell is not null) return Downscale(shell);
                }
                return ImageLoader.LoadThumbnail(item.Path, ThumbSize, ct);

            case MediaKind.Video:
            {
                var shell = ShellThumbnail.TryGet(item.Path, ThumbSize);
                if (shell is not null) return Downscale(shell);
                _videoGate.Wait(ct);
                try
                {
                    return VideoFrameGrabber.GrabAsync(item.Path, ThumbSize, ct).GetAwaiter().GetResult();
                }
                finally
                {
                    _videoGate.Release();
                }
            }

            case MediaKind.Audio:
            {
                try
                {
                    using var file = TagLib.File.Create(item.Path);
                    var pic = file.Tag.Pictures?.FirstOrDefault();
                    if (pic?.Data?.Data is { Length: > 0 } bytes)
                    {
                        var art = MediaInfoReader.DecodeArtwork(bytes, ThumbSize);
                        if (art is not null) return art;
                    }
                }
                catch (Exception)
                {
                    // No tags.
                }
                return null;
            }
        }
        return null;
    }

    private static BitmapSource Downscale(BitmapSource src)
    {
        var max = Math.Max(src.PixelWidth, src.PixelHeight);
        if (max <= ThumbSize) return src;
        var s = ThumbSize / (double)max;
        var t = new TransformedBitmap(src, new System.Windows.Media.ScaleTransform(s, s));
        var wb = new WriteableBitmap(t);
        wb.Freeze();
        return wb;
    }

    private static BitmapSource LoadJpeg(string file)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bi.UriSource = new Uri(file);
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    private static void SaveJpeg(BitmapSource bmp, string file)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var enc = new JpegBitmapEncoder { QualityLevel = 85 };
            enc.Frames.Add(BitmapFrame.Create(bmp));
            var tmp = file + "." + Environment.CurrentManagedThreadId + ".tmp";
            using (var fs = File.Create(tmp)) enc.Save(fs);
            File.Move(tmp, file, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Info("Could not write thumbnail cache: " + ex.Message);
        }
    }

    private static void TryDelete(string file)
    {
        try { File.Delete(file); } catch (Exception) { }
    }

    public static long CacheSizeBytes()
    {
        try
        {
            if (!Directory.Exists(CacheFolder)) return 0;
            return new DirectoryInfo(CacheFolder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        }
        catch (Exception)
        {
            return 0;
        }
    }

    public void ClearCache(IEnumerable<MediaItem> currentItems)
    {
        CancelPending();
        try
        {
            if (Directory.Exists(CacheFolder)) Directory.Delete(CacheFolder, recursive: true);
        }
        catch (Exception ex)
        {
            Log.Warn("Could not clear thumbnail cache: " + ex.Message);
        }
        _loaded.Clear();
        foreach (var i in currentItems) i.ResetThumbnail();
    }

    public void Dispose()
    {
        _cts.Cancel();
        MediaItem.ThumbnailRequested = null;
    }
}
