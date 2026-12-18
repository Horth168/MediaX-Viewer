using ImageMagick;
using ImageMagick.Drawing;
using MediaXViewer.Imaging;
using Xunit.Abstractions;

namespace MediaXViewer.Tests;

public class ImagingTests
{
    private readonly ITestOutputHelper _out;

    public ImagingTests(ITestOutputHelper output) => _out = output;

    /// <summary>Synthetic, non-uniform test picture (gradient with a marker in the top-left corner).</summary>
    internal static MagickImage MakePicture(uint w, uint h)
    {
        var img = new MagickImage("gradient:#1E88E5-#8E24AA", w, h);
        img.Draw(new Drawables().FillColor(MagickColors.White).Rectangle(0, 0, w / 4.0, h / 4.0));
        return img;
    }

    [Theory]
    [InlineData("jpg", MagickFormat.Jpeg)]
    [InlineData("png", MagickFormat.Png)]
    [InlineData("bmp", MagickFormat.Bmp)]
    [InlineData("tif", MagickFormat.Tiff)]
    [InlineData("tiff", MagickFormat.Tiff)]
    [InlineData("webp", MagickFormat.WebP)]
    [InlineData("gif", MagickFormat.Gif)]
    [InlineData("avif", MagickFormat.Avif)]
    public void Decodes_common_formats(string ext, MagickFormat format)
    {
        using var tmp = new TempFolder();
        var file = tmp.File("sample." + ext);
        using (var img = MakePicture(320, 200)) img.Write(file, format);

        var decoded = ImageLoader.Load(file);
        Assert.Equal(320, decoded.OriginalWidth);
        Assert.Equal(200, decoded.OriginalHeight);
        Assert.Equal(320, decoded.First.PixelWidth);
        Assert.True(decoded.First.IsFrozen);
        _out.WriteLine($"{ext}: {decoded.Decoder}");
    }

    [Fact]
    public void Decodes_heic_with_libheif()
    {
        var heic = MagickNET.SupportedFormats.FirstOrDefault(f => f.Format == MagickFormat.Heic);
        Assert.NotNull(heic);
        Assert.True(heic!.SupportsReading, "HEIC decoding must be available");

        using var tmp = new TempFolder();
        var file = tmp.File("IMG_0001.HEIC");
        if (heic.SupportsWriting)
        {
            using var img = MakePicture(400, 300);
            img.Write(file, MagickFormat.Heic);
        }
        else
        {
            // ImageMagick ships without an HEVC encoder, so use a real HEIC sample:
            // set MEDIAX_SAMPLES to a folder containing example.heic (CI downloads libheif's example).
            var folder = Environment.GetEnvironmentVariable("MEDIAX_SAMPLES") ?? Path.Combine(AppContext.BaseDirectory, "samples");
            var sample = Path.Combine(folder, "example.heic");
            if (!File.Exists(sample))
            {
                Assert.Fail("No HEIC sample found. Set MEDIAX_SAMPLES to a folder containing example.heic " +
                            "(https://github.com/strukturag/libheif/raw/master/examples/example.heic).");
            }
            File.Copy(sample, file);
        }

        var decoded = ImageLoader.Load(file);
        Assert.True(decoded.OriginalWidth > 0);
        Assert.StartsWith("ImageMagick", decoded.Decoder);
        var thumb = ImageLoader.LoadThumbnail(file, 128);
        Assert.True(Math.Max(thumb.PixelWidth, thumb.PixelHeight) <= 128);
        _out.WriteLine($"HEIC decoded {decoded.OriginalWidth}x{decoded.OriginalHeight}");
    }

    [Fact]
    public void Applies_exif_orientation()
    {
        using var tmp = new TempFolder();
        var file = tmp.File("rotated.jpg");
        using (var img = MakePicture(400, 200))
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Orientation, (ushort)6); // rotate 90° clockwise to display
            img.SetProfile(exif);
            img.Orientation = ImageMagick.Orientation.RightTop;
            img.Write(file, MagickFormat.Jpeg);
        }

        var decoded = ImageLoader.Load(file);
        Assert.Equal(200, decoded.OriginalWidth);
        Assert.Equal(400, decoded.OriginalHeight);
        Assert.Equal(200, decoded.First.PixelWidth);
        Assert.Equal(400, decoded.First.PixelHeight);
    }

    [Fact]
    public void Plays_animated_gif_frames_with_delays()
    {
        using var tmp = new TempFolder();
        var file = tmp.File("anim.gif");
        using (var frames = new MagickImageCollection())
        {
            foreach (var color in new[] { MagickColors.Red, MagickColors.Green, MagickColors.Blue })
            {
                var f = new MagickImage(color, 64, 48) { AnimationDelay = 20 };
                frames.Add(f);
            }
            frames.Write(file);
        }

        var decoded = ImageLoader.Load(file);
        Assert.True(decoded.IsAnimated);
        Assert.Equal(3, decoded.Frames.Count);
        Assert.All(decoded.Delays, d => Assert.Equal(200, d.TotalMilliseconds, 1));
    }

    [Fact]
    public void Picks_largest_icon_frame()
    {
        using var tmp = new TempFolder();
        var file = tmp.File("app.ico");
        using (var img = MakePicture(256, 256))
        {
            img.Settings.SetDefine(MagickFormat.Icon, "auto-resize", "256,48,16");
            img.Write(file, MagickFormat.Icon);
        }
        var decoded = ImageLoader.Load(file);
        Assert.Equal(256, decoded.First.PixelWidth);
    }

    [Fact]
    public void Downscales_huge_images_to_memory_budget()
    {
        using var tmp = new TempFolder();
        var file = tmp.File("huge.png");
        using (var img = new MagickImage(MagickColors.Gray, 12000, 8000)) img.Write(file, MagickFormat.Png);
        var decoded = ImageLoader.Load(file);
        Assert.Equal(12000, decoded.OriginalWidth);
        Assert.True((long)decoded.First.PixelWidth * decoded.First.PixelHeight <= ImageLoader.MaxViewPixels);
        Assert.True(decoded.IsDownscaled);
    }

    [Theory]
    [InlineData("broken.jpg")]
    [InlineData("broken.heic")]
    [InlineData("broken.png")]
    [InlineData("broken.webp")]
    public void Corrupt_files_raise_friendly_error(string name)
    {
        using var tmp = new TempFolder();
        var file = tmp.File(name);
        var junk = new byte[4096];
        new Random(42).NextBytes(junk);
        File.WriteAllBytes(file, junk);
        var ex = Assert.Throws<MediaDecodeException>(() => ImageLoader.Load(file));
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }

    [Fact]
    public void Missing_file_raises_friendly_error()
    {
        var ex = Assert.Throws<MediaDecodeException>(() => ImageLoader.Load(@"C:\does\not\exist.jpg"));
        Assert.Contains("no longer exists", ex.Message);
    }

    [Fact]
    public void Reads_exif_camera_data()
    {
        using var tmp = new TempFolder();
        var file = tmp.File("camera.jpg");
        using (var img = MakePicture(200, 100))
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Make, "Apple");
            exif.SetValue(ExifTag.Model, "iPhone 15 Pro");
            exif.SetValue(ExifTag.DateTimeOriginal, "2024:06:01 10:20:30");
            exif.SetValue(ExifTag.ISOSpeedRatings, new ushort[] { 100 });
            img.SetProfile(exif);
            img.Write(file, MagickFormat.Jpeg);
        }
        var entries = MetadataReader.ReadExif(file);
        Assert.Contains(entries, e => e.Label == "Camera" && e.Value.Contains("iPhone 15 Pro"));
        Assert.Contains(entries, e => e.Label == "Date taken");
    }
}
