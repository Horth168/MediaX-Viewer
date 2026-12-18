using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;
using MediaXViewer.Core;

namespace MediaXViewer.Imaging;

/// <summary>A decoded, frozen image (one frame, or several for animations).</summary>
public sealed class DecodedImage
{
    public DecodedImage(IReadOnlyList<BitmapSource> frames, IReadOnlyList<TimeSpan> delays, int originalWidth, int originalHeight, string decoder)
    {
        Frames = frames;
        Delays = delays;
        OriginalWidth = originalWidth;
        OriginalHeight = originalHeight;
        Decoder = decoder;
    }

    public IReadOnlyList<BitmapSource> Frames { get; }
    public IReadOnlyList<TimeSpan> Delays { get; }
    public BitmapSource First => Frames[0];
    public bool IsAnimated => Frames.Count > 1;

    /// <summary>Size of the image as stored in the file, after EXIF orientation.</summary>
    public int OriginalWidth { get; }
    public int OriginalHeight { get; }

    /// <summary>True when the bitmap was downscaled to stay within the memory budget.</summary>
    public bool IsDownscaled => First.PixelWidth < OriginalWidth || First.PixelHeight < OriginalHeight;

    public string Decoder { get; }

    public long EstimatedBytes => Frames.Sum(f => (long)f.PixelWidth * f.PixelHeight * 4);
}

public sealed class MediaDecodeException : Exception
{
    public MediaDecodeException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// Decodes images. Common formats (JPEG, PNG, BMP, TIFF, ICO) go through the Windows Imaging Component
/// for speed; HEIC/HEIF (libheif + libde265), AVIF, WebP and animated GIF go through ImageMagick, which
/// is bundled with the app, so no Windows Store codec extension is needed.
/// </summary>
public static class ImageLoader
{
    /// <summary>Largest bitmap kept in memory for the main view (~80 megapixels, 320 MB).</summary>
    public const long MaxViewPixels = 80_000_000;
    private const int MaxAnimationFrames = 600;

    static ImageLoader()
    {
        try
        {
            ResourceLimits.Memory = 2UL * 1024 * 1024 * 1024;
        }
        catch (Exception)
        {
            // Older Magick versions / not critical.
        }
    }

    public static DecodedImage Load(string path, CancellationToken ct = default)
    {
        if (!File.Exists(path)) throw new MediaDecodeException("The file no longer exists.");
        ct.ThrowIfCancellationRequested();

        Exception? first = null;
        if (!MediaFormats.UsesMagickDecoder(path))
        {
            try
            {
                return LoadWithWic(path, maxPixels: MaxViewPixels, thumbnailSize: 0);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                first = ex;
                Log.Warn($"WIC could not decode {path}: {ex.Message}; trying ImageMagick");
            }
        }

        ct.ThrowIfCancellationRequested();
        try
        {
            return LoadWithMagick(path, MaxViewPixels, thumbnailSize: 0, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new MediaDecodeException(FriendlyMessage(path, first ?? ex), ex);
        }
    }

    /// <summary>Decodes a small preview whose longest side is about <paramref name="size"/> pixels.</summary>
    public static BitmapSource LoadThumbnail(string path, int size, CancellationToken ct = default)
    {
        if (!MediaFormats.UsesMagickDecoder(path))
        {
            try
            {
                return LoadWithWic(path, maxPixels: MaxViewPixels, thumbnailSize: size).First;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log.Warn($"WIC thumbnail failed for {path}: {ex.Message}");
            }
        }
        return LoadWithMagick(path, MaxViewPixels, size, ct).First;
    }

    private static string FriendlyMessage(string path, Exception ex)
    {
        var ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        var msg = ex.Message;
        if (msg.Contains("no decode delegate", StringComparison.OrdinalIgnoreCase) ||
            msg.Contains("NoDecodeDelegate", StringComparison.OrdinalIgnoreCase))
        {
            return $"No decoder is available for this {ext} file.";
        }
        if (ex is OutOfMemoryException || msg.Contains("memory", StringComparison.OrdinalIgnoreCase))
        {
            return "The image is too large to decode with the available memory.";
        }
        return $"This {ext} file could not be decoded. It may be damaged or use an unsupported variant of the format.\n\nDetails: {msg}";
    }

    // ---------------------------------------------------------------- WIC

    internal static DecodedImage LoadWithWic(string path, long maxPixels, int thumbnailSize)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
        if (decoder.Frames.Count == 0) throw new MediaDecodeException("The file contains no image.");

        // ICO files contain several sizes: pick the largest one.
        BitmapFrame frame = decoder.Frames[0];
        if (decoder.Frames.Count > 1 && decoder is IconBitmapDecoder)
        {
            frame = decoder.Frames.OrderByDescending(f => f.PixelWidth * f.PixelHeight).ThenByDescending(f => f.Format.BitsPerPixel).First();
        }

        var orientation = ReadOrientation(frame);
        int w = frame.PixelWidth, h = frame.PixelHeight;
        bool swap = orientation is 5 or 6 or 7 or 8;
        int origW = swap ? h : w, origH = swap ? w : h;

        double scale = 1.0;
        if (thumbnailSize > 0)
        {
            scale = Math.Min(1.0, thumbnailSize / (double)Math.Max(w, h));
        }
        else if ((long)w * h > maxPixels)
        {
            scale = Math.Sqrt(maxPixels / (double)((long)w * h));
        }

        BitmapSource source;
        if (scale < 1.0 && decoder is JpegBitmapDecoder or PngBitmapDecoder or BmpBitmapDecoder or TiffBitmapDecoder)
        {
            // Let the codec decode at reduced size (much faster and lighter for JPEG).
            stream.Position = 0;
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bi.StreamSource = stream;
            if (w >= h) bi.DecodePixelWidth = Math.Max(1, (int)Math.Round(w * scale));
            else bi.DecodePixelHeight = Math.Max(1, (int)Math.Round(h * scale));
            bi.EndInit();
            source = bi;
        }
        else
        {
            source = frame;
            if (scale < 1.0)
            {
                source = new TransformedBitmap(source, new ScaleTransform(scale, scale));
            }
        }

        source = ApplyOrientation(source, orientation);
        source = Normalize(source);
        return new DecodedImage(new[] { source }, new[] { TimeSpan.Zero }, origW, origH, "Windows Imaging Component");
    }

    private static int ReadOrientation(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata md)
            {
                foreach (var query in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}" })
                {
                    if (md.ContainsQuery(query) && md.GetQuery(query) is ushort o) return o;
                }
            }
        }
        catch (Exception)
        {
            // Metadata is optional.
        }
        return 1;
    }

    internal static BitmapSource ApplyOrientation(BitmapSource source, int orientation)
    {
        Transform? t = orientation switch
        {
            2 => new ScaleTransform(-1, 1),
            3 => new RotateTransform(180),
            4 => new ScaleTransform(1, -1),
            5 => new TransformGroup { Children = { new RotateTransform(90), new ScaleTransform(-1, 1) } },
            6 => new RotateTransform(90),
            7 => new TransformGroup { Children = { new RotateTransform(270), new ScaleTransform(-1, 1) } },
            8 => new RotateTransform(270),
            _ => null,
        };
        return t is null ? source : new TransformedBitmap(source, t);
    }

    /// <summary>Materialises the bitmap into a frozen Bgra32/Bgr32 bitmap that is safe to share across threads.</summary>
    private static BitmapSource Normalize(BitmapSource source)
    {
        var fmt = source.Format;
        BitmapSource converted = source;
        if (fmt != PixelFormats.Bgra32 && fmt != PixelFormats.Bgr32 && fmt != PixelFormats.Pbgra32)
        {
            converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        }
        // Copy pixels so the file stream can be closed.
        var wb = new WriteableBitmap(converted);
        wb.Freeze();
        return wb;
    }

    // ---------------------------------------------------------------- ImageMagick

    internal static DecodedImage LoadWithMagick(string path, long maxPixels, int thumbnailSize, CancellationToken ct)
    {
        var settings = new MagickReadSettings();
        if (thumbnailSize > 0 && Path.GetExtension(path).Equals(".jpg", StringComparison.OrdinalIgnoreCase))
        {
            settings.SetDefine(MagickFormat.Jpeg, "size", $"{thumbnailSize * 2}x{thumbnailSize * 2}");
        }

        var ext = Path.GetExtension(path).ToLowerInvariant();
        bool mayAnimate = thumbnailSize == 0 && ext is ".gif" or ".webp" or ".avif";

        if (mayAnimate)
        {
            using var collection = new MagickImageCollection();
            collection.Read(path, settings);
            ct.ThrowIfCancellationRequested();
            if (collection.Count > 1)
            {
                collection.Coalesce();
                var frames = new List<BitmapSource>();
                var delays = new List<TimeSpan>();
                int ow = (int)collection[0].Width, oh = (int)collection[0].Height;
                // Budget memory for long animations.
                long perFrame = (long)ow * oh;
                double scale = 1.0;
                long total = perFrame * Math.Min(collection.Count, MaxAnimationFrames);
                if (total > maxPixels / 2) scale = Math.Sqrt((maxPixels / 2.0) / total);

                foreach (var img in collection.Take(MaxAnimationFrames))
                {
                    ct.ThrowIfCancellationRequested();
                    if (scale < 1.0)
                    {
                        img.Resize(new MagickGeometry((uint)Math.Max(1, ow * scale), (uint)Math.Max(1, oh * scale)) { IgnoreAspectRatio = true });
                    }
                    frames.Add(ToBitmap(img));
                    // GIF delays are in 1/100 s; browsers treat <= 1 as 100 ms.
                    var ticks = img.AnimationDelay;
                    var perSecond = img.AnimationTicksPerSecond > 0 ? img.AnimationTicksPerSecond : 100;
                    var ms = ticks * 1000.0 / perSecond;
                    delays.Add(TimeSpan.FromMilliseconds(ms <= 10 ? 100 : ms));
                }
                return new DecodedImage(frames, delays, ow, oh, "ImageMagick " + collection[0].Format);
            }
            // Single frame: fall through to the regular path using the first image.
            var single = collection[0];
            return FromMagickImage((MagickImage)single.Clone(), maxPixels, thumbnailSize);
        }

        var image = new MagickImage(path, settings);
        ct.ThrowIfCancellationRequested();
        return FromMagickImage(image, maxPixels, thumbnailSize);
    }

    private static DecodedImage FromMagickImage(MagickImage image, long maxPixels, int thumbnailSize)
    {
        using (image)
        {
            var format = image.Format.ToString();
            image.AutoOrient();
            int ow = (int)image.Width, oh = (int)image.Height;
            if (thumbnailSize > 0)
            {
                if (Math.Max(ow, oh) > thumbnailSize)
                {
                    image.Thumbnail(new MagickGeometry((uint)thumbnailSize, (uint)thumbnailSize));
                }
            }
            else if ((long)ow * oh > maxPixels)
            {
                var s = Math.Sqrt(maxPixels / (double)((long)ow * oh));
                image.Resize(new MagickGeometry((uint)(ow * s), (uint)(oh * s)) { IgnoreAspectRatio = true });
            }
            return new DecodedImage(new[] { ToBitmap(image) }, new[] { TimeSpan.Zero }, ow, oh, "ImageMagick " + format);
        }
    }

    private static BitmapSource ToBitmap(IMagickImage<byte> image)
    {
        int w = (int)image.Width, h = (int)image.Height;
        // Convert to 8-bit sRGB BGRA.
        if (image.ColorSpace != ColorSpace.sRGB && image.ColorSpace != ColorSpace.RGB)
        {
            image.ColorSpace = ColorSpace.sRGB;
        }
        using var pixels = image.GetPixelsUnsafe();
        var bytes = pixels.ToByteArray(0, 0, (uint)w, (uint)h, "BGRA")
                    ?? throw new MediaDecodeException("Pixel data could not be read.");
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bytes, w * 4);
        bmp.Freeze();
        return bmp;
    }
}
