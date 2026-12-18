using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LibVLCSharp.Shared;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace MediaXViewer.Media;

/// <summary>
/// Grabs one decoded frame from a video with libVLC's memory output (no window), used for thumbnails
/// of videos Windows itself cannot thumbnail (e.g. HEVC without the Store extension, MKV, WebM).
/// </summary>
public sealed class VideoFrameGrabber : IDisposable
{
    private readonly MediaPlayer.LibVLCVideoFormatCb _format;
    private readonly MediaPlayer.LibVLCVideoCleanupCb _cleanup;
    private readonly MediaPlayer.LibVLCVideoLockCb _lock;
    private readonly MediaPlayer.LibVLCVideoUnlockCb _unlock;
    private readonly MediaPlayer.LibVLCVideoDisplayCb _display;
    private readonly int _maxSize;
    private readonly TaskCompletionSource<bool> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IntPtr _buffer;
    private int _width, _height, _pitch;
    private int _frames;
    private int _targetWidth, _targetHeight;
    private int _framesWanted = 1;

    private VideoFrameGrabber(int maxSize)
    {
        _maxSize = maxSize;
        _format = OnFormat;
        _cleanup = OnCleanup;
        _lock = OnLock;
        _unlock = (_, _, _) => { };
        _display = OnDisplay;
    }

    public static async Task<BitmapSource?> GrabAsync(string path, int maxSize, CancellationToken ct)
    {
        var lib = await VlcEngine.GetAsync().ConfigureAwait(false);
        using var grabber = new VideoFrameGrabber(maxSize);
        return await grabber.RunAsync(lib, path, ct).ConfigureAwait(false);
    }

    private async Task<BitmapSource?> RunAsync(LibVLC lib, string path, CancellationToken ct)
    {
        var media = new LibVLCSharp.Shared.Media(lib, path, FromType.FromPath);
        try
        {
            return await GrabFromAsync(media, ct).ConfigureAwait(false);
        }
        finally
        {
            VlcEngine.DisposeLater(media, 3000);
        }
    }

    private async Task<BitmapSource?> GrabFromAsync(LibVLCSharp.Shared.Media media, CancellationToken ct)
    {
        await media.Parse(MediaParseOptions.ParseLocal, 3000, ct).ConfigureAwait(false);
        var duration = media.Duration;

        // Target size from the real (visible) picture size; libVLC's format callback reports
        // codec-aligned buffer sizes (e.g. 640x384 for 640x360) which would distort the thumbnail.
        var vt = media.Tracks.FirstOrDefault(t => t.TrackType == TrackType.Video);
        if (vt.TrackType == TrackType.Video && vt.Data.Video.Width > 0 && vt.Data.Video.Height > 0)
        {
            double w = vt.Data.Video.Width, h = vt.Data.Video.Height;
            if (vt.Data.Video.SarNum > 0 && vt.Data.Video.SarDen > 0) w = w * vt.Data.Video.SarNum / vt.Data.Video.SarDen;
            if (vt.Data.Video.Orientation is VideoOrientation.LeftBottom or VideoOrientation.RightTop
                or VideoOrientation.LeftTop or VideoOrientation.RightBottom)
            {
                (w, h) = (h, w);
            }
            var s = Math.Min(1.0, _maxSize / Math.Max(w, h));
            _targetWidth = Math.Max(2, (int)Math.Round(w * s));
            _targetHeight = Math.Max(2, (int)Math.Round(h * s));
        }
        else
        {
            // Containers such as MPEG-PS only expose tracks during playback: ask TagLib for the size.
            try
            {
                using var tf = TagLib.File.Create(new Uri(media.Mrl).LocalPath);
                int w = tf.Properties?.VideoWidth ?? 0, h = tf.Properties?.VideoHeight ?? 0;
                if (w > 0 && h > 0)
                {
                    var s = Math.Min(1.0, _maxSize / (double)Math.Max(w, h));
                    _targetWidth = Math.Max(2, (int)Math.Round(w * s));
                    _targetHeight = Math.Max(2, (int)Math.Round(h * s));
                }
            }
            catch (Exception)
            {
                // Size comes from the decoder instead.
            }
        }
        media.AddOption(":no-audio");
        media.AddOption(":no-spu");
        media.AddOption(":avcodec-hw=none");
        if (duration > 4000)
        {
            // Skip black lead-in frames.
            var start = Math.Min(duration * 0.15 / 1000.0, 5.0);
            media.AddOption(":start-time=" + start.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            _framesWanted = 2;
        }

        var player = new MediaPlayer(media);
        try
        {
            return await PlayOneFrameAsync(player, ct).ConfigureAwait(false);
        }
        finally
        {
            VlcEngine.DisposeLater(player, 1500);
        }
    }

    private async Task<BitmapSource?> PlayOneFrameAsync(MediaPlayer player, CancellationToken ct)
    {
        player.SetVideoFormatCallbacks(_format, _cleanup);
        player.SetVideoCallbacks(_lock, _unlock, _display);
        player.EncounteredError += (_, _) => _done.TrySetResult(false);
        player.EndReached += (_, _) => _done.TrySetResult(_frames > 0);
        if (!player.Play()) return null;

        var finished = await Task.WhenAny(_done.Task, Task.Delay(8000, ct)).ConfigureAwait(false);
        var ok = finished == _done.Task && _done.Task.Result;
        // Stop must never be called from a libVLC callback thread; we are on a pool thread here.
        await Task.Run(player.Stop).ConfigureAwait(false);

        if (!ok || _buffer == IntPtr.Zero || _width == 0) return null;
        var bmp = BitmapSource.Create(_width, _height, 96, 96, PixelFormats.Bgr32, null, _buffer, _pitch * _height, _pitch);
        bmp.Freeze();
        return bmp;
    }

    private uint OnFormat(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
    {
        Marshal.Copy(Encoding.ASCII.GetBytes("RV32"), 0, chroma, 4);
        double w = width, h = height;
        if (w <= 0 || h <= 0) return 0;
        if (_targetWidth > 0)
        {
            _width = _targetWidth;
            _height = _targetHeight;
        }
        else
        {
            var scale = Math.Min(1.0, _maxSize / Math.Max(w, h));
            _width = Math.Max(2, (int)(w * scale));
            _height = Math.Max(2, (int)(h * scale));
        }
        _pitch = _width * 4;
        width = (uint)_width;
        height = (uint)_height;
        pitches = (uint)_pitch;
        lines = (uint)_height;
        if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
        _buffer = Marshal.AllocHGlobal(_pitch * _height);
        return 1;
    }

    private void OnCleanup(ref IntPtr opaque) { }

    private IntPtr OnLock(IntPtr opaque, IntPtr planes)
    {
        Marshal.WriteIntPtr(planes, _buffer);
        return IntPtr.Zero;
    }

    private void OnDisplay(IntPtr opaque, IntPtr picture)
    {
        // The first displayed frame after a seek can be a partially decoded one; take the second.
        if (Interlocked.Increment(ref _frames) >= _framesWanted) _done.TrySetResult(true);
    }

    public void Dispose()
    {
        if (_buffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_buffer);
            _buffer = IntPtr.Zero;
        }
    }
}
