using System.Security.Cryptography;
using System.Text;
using ImageMagick;
using MediaXViewer.Conversion;

namespace MediaXViewer.Tests;

public class ConversionTests
{
    private const string TakenText = "2026:03:14 09:26:53";
    private static readonly DateTime Taken = new(2026, 3, 14, 9, 26, 53);

    /// <summary>
    /// Writes an iPhone-like JPEG. Magick.NET 15 has no built-in Display P3 profile, so
    /// <paramref name="displayP3"/> tags the picture with the built-in Adobe RGB (1998) profile, which
    /// exercises the same "wide-gamut profile → sRGB" path.
    /// </summary>
    private static string MakePhoto(TempFolder tmp, string name, int w, int h, ushort orientation = 1,
        bool withGps = true, bool withXmp = true, bool displayP3 = false, string? dateTaken = TakenText)
    {
        var path = tmp.File(name);
        using var img = ImagingTests.MakePicture((uint)w, (uint)h);
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Make, "Apple");
        exif.SetValue(ExifTag.Model, "iPhone 15");
        exif.SetValue(ExifTag.Orientation, orientation);
        if (dateTaken is not null) exif.SetValue(ExifTag.DateTimeOriginal, dateTaken);
        if (withGps)
        {
            exif.SetValue(ExifTag.GPSLatitudeRef, "N");
            exif.SetValue(ExifTag.GPSLatitude, new[] { new Rational(11, 1), new Rational(33, 1), new Rational(0, 1) });
            exif.SetValue(ExifTag.GPSLongitudeRef, "E");
            exif.SetValue(ExifTag.GPSLongitude, new[] { new Rational(104, 1), new Rational(55, 1), new Rational(0, 1) });
        }
        img.SetProfile(exif);
        if (withXmp)
        {
            var xmp = "<?xpacket begin='\uFEFF' id='W5M0MpCehiHzreSzNTczkc9d'?><x:xmpmeta xmlns:x='adobe:ns:meta/'>" +
                      "<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description xmlns:exif='http://ns.adobe.com/exif/1.0/' " +
                      "exif:GPSLatitude='11,33.0N'/></rdf:RDF></x:xmpmeta><?xpacket end='w'?>";
            img.SetProfile(new XmpProfile(Encoding.UTF8.GetBytes(xmp)));
        }
        if (displayP3) img.SetProfile(ColorProfiles.AdobeRGB1998);
        img.Orientation = (Orientation)orientation;
        img.Quality = 92;
        using (var fs = File.Create(path)) img.Write(fs, MagickFormat.Jpeg);
        return path;
    }

    private static MagickImage OpenOutput(string path) => new(File.ReadAllBytes(path));

    private static ConvertResult Run(string source, ConvertOptions? options = null)
    {
        var folder = Path.Combine(Path.GetDirectoryName(source)!, ConvertOptions.DefaultFolderName);
        var result = PhotoConverter.Convert(source, options ?? ConvertOptions.Telegram, folder);
        Assert.True(result.Ok, result.Error);
        return result;
    }

    [Fact]
    public void Telegram_preset_resizes_long_side_to_2560()
    {
        using var tmp = new TempFolder();
        var src = MakePhoto(tmp, "big.jpg", 4032, 3024);
        var result = Run(src);
        using var img = OpenOutput(result.Output!);
        Assert.Equal(2560u, img.Width);
        Assert.Equal(1920u, img.Height);
        Assert.Equal(".jpg", Path.GetExtension(result.Output!));
        Assert.Equal(Path.Combine(tmp.PathName, "Converted"), Path.GetDirectoryName(result.Output!));
    }

    [Fact]
    public void Never_upscales_small_photos()
    {
        using var tmp = new TempFolder();
        var result = Run(MakePhoto(tmp, "small.jpg", 1200, 900));
        using var img = OpenOutput(result.Output!);
        Assert.Equal(1200u, img.Width);
        Assert.Equal(900u, img.Height);
    }

    [Fact]
    public void Applies_orientation_and_resets_tag()
    {
        using var tmp = new TempFolder();
        var result = Run(MakePhoto(tmp, "rot.jpg", 400, 300, orientation: 6));
        using var img = OpenOutput(result.Output!);
        Assert.Equal(300u, img.Width);
        Assert.Equal(400u, img.Height);
        var o = img.GetExifProfile()?.GetValue(ExifTag.Orientation)?.Value;
        Assert.True(o is null or 1, $"orientation was {o}");
    }

    [Fact]
    public void Removes_gps_xmp_and_keeps_date_and_camera()
    {
        using var tmp = new TempFolder();
        var result = Run(MakePhoto(tmp, "p.jpg", 800, 600));
        using var img = OpenOutput(result.Output!);
        var exif = img.GetExifProfile();
        Assert.NotNull(exif);
        Assert.Null(exif!.GetValue(ExifTag.GPSLatitude));
        Assert.Null(exif.GetValue(ExifTag.GPSLongitude));
        Assert.Null(img.GetXmpProfile());
        Assert.Equal(TakenText, exif.GetValue(ExifTag.DateTimeOriginal)?.Value);
        Assert.Equal("Apple", exif.GetValue(ExifTag.Make)?.Value);
        Assert.Equal("iPhone 15", exif.GetValue(ExifTag.Model)?.Value);
    }

    [Fact]
    public void Keep_location_option_keeps_gps()
    {
        using var tmp = new TempFolder();
        var options = ConvertOptions.Telegram with { RemoveLocation = false };
        var result = Run(MakePhoto(tmp, "p.jpg", 800, 600), options);
        using var img = OpenOutput(result.Output!);
        Assert.NotNull(img.GetExifProfile()?.GetValue(ExifTag.GPSLatitude));
    }

    [Fact]
    public void File_date_is_date_taken()
    {
        using var tmp = new TempFolder();
        var result = Run(MakePhoto(tmp, "p.jpg", 800, 600));
        Assert.Equal(Taken, File.GetLastWriteTime(result.Output!));
    }

    [Fact]
    public void No_exif_date_falls_back_to_source_modified_time()
    {
        using var tmp = new TempFolder();
        var src = MakePhoto(tmp, "nodate.jpg", 800, 600, dateTaken: null);
        var modified = new DateTime(2025, 1, 2, 3, 4, 5);
        File.SetLastWriteTime(src, modified);
        var result = Run(src);
        Assert.Equal(modified, File.GetLastWriteTime(result.Output!));
    }

    [Fact]
    public void Jpeg_quality_is_85()
    {
        using var tmp = new TempFolder();
        var result = Run(MakePhoto(tmp, "p.jpg", 800, 600));
        using var img = OpenOutput(result.Output!);
        Assert.Equal(85u, img.Quality);
    }

    [Fact]
    public void Display_p3_is_converted_to_srgb()
    {
        using var tmp = new TempFolder();
        var result = Run(MakePhoto(tmp, "wide.jpg", 800, 600, displayP3: true));
        using var img = OpenOutput(result.Output!);
        Assert.Equal(ColorSpace.sRGB, img.ColorSpace);
        var profile = img.GetColorProfile();
        Assert.True(profile is null || (profile.Description ?? "").Contains("sRGB", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Unique_path_adds_counter()
    {
        using var tmp = new TempFolder();
        tmp.Touch("a.jpg");
        tmp.Touch("a (2).jpg");
        var path = OutputNaming.UniquePath(tmp.PathName, "a", ".jpg");
        Assert.EndsWith("a (3).jpg", path);
    }

    [Fact]
    public void Converting_twice_keeps_both_outputs()
    {
        using var tmp = new TempFolder();
        var src = MakePhoto(tmp, "p.jpg", 800, 600);
        var first = Run(src);
        var second = Run(src);
        Assert.NotEqual(first.Output, second.Output);
        Assert.True(File.Exists(first.Output!));
        Assert.EndsWith("p (2).jpg", second.Output!);
    }

    [Fact]
    public void Original_is_unchanged()
    {
        using var tmp = new TempFolder();
        var src = MakePhoto(tmp, "p.jpg", 800, 600);
        var before = SHA256.HashData(File.ReadAllBytes(src));
        Run(src);
        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(src)));
    }

    [Fact]
    public void Khmer_and_long_names_are_kept()
    {
        using var tmp = new TempFolder();
        var name = string.Concat(Enumerable.Repeat("រូបថត_ថ្ងៃខួបកំណើត_", 20))[..180];
        var src = MakePhoto(tmp, name + ".jpg", 400, 300);
        var result = Run(src);
        Assert.Equal(name, Path.GetFileNameWithoutExtension(result.Output!));
    }

    [Fact]
    public void Failure_reports_error_without_output()
    {
        using var tmp = new TempFolder();
        var bad = tmp.File("broken.jpg");
        File.WriteAllText(bad, "not an image");
        var folder = Path.Combine(tmp.PathName, "Converted");
        var result = PhotoConverter.Convert(bad, ConvertOptions.Telegram, folder);
        Assert.False(result.Ok);
        Assert.Null(result.Output);
        Assert.False(Directory.Exists(folder) && Directory.GetFiles(folder).Length > 0);
    }

    [Fact]
    public void Cancellation_throws_and_writes_nothing()
    {
        using var tmp = new TempFolder();
        var src = MakePhoto(tmp, "p.jpg", 800, 600);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var folder = Path.Combine(tmp.PathName, "Converted");
        Assert.Throws<OperationCanceledException>(() => PhotoConverter.Convert(src, ConvertOptions.Telegram, folder, cts.Token));
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void Write_failure_removes_partial_file_and_does_not_retry()
    {
        using var tmp = new TempFolder();
        int calls = 0;
        Assert.Throws<IOException>(() => PhotoConverter.WriteUnique(tmp.PathName, "a", ".jpg", fs =>
        {
            calls++;
            fs.WriteByte(1);
            throw new IOException("disk full");
        }));
        Assert.Equal(1, calls);
        Assert.Empty(Directory.GetFiles(tmp.PathName));
    }

    [Fact]
    public void Name_collision_retries_with_next_name_without_overwriting()
    {
        using var tmp = new TempFolder();
        var existing = tmp.File("a.jpg");
        File.WriteAllText(existing, "original");
        int picks = 0;
        // First pick returns a name that already exists (simulating a race), then the real next free name.
        var path = PhotoConverter.WriteUnique(tmp.PathName, "a", ".jpg", fs => fs.WriteByte(7),
            (f, b, e) => picks++ == 0 ? existing : OutputNaming.UniquePath(f, b, e));
        Assert.EndsWith("a (2).jpg", path);
        Assert.Equal("original", File.ReadAllText(existing));
        Assert.Equal(new byte[] { 7 }, File.ReadAllBytes(path));
        Assert.Equal(2, picks);
    }

    [SkippableFact]
    public void Converts_real_heic_sample()
    {
        var folder = Environment.GetEnvironmentVariable("MEDIAX_SAMPLES") ?? Path.Combine(AppContext.BaseDirectory, "samples");
        var sample = Path.Combine(folder, "example.heic");
        var ci = string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
        if (!File.Exists(sample))
        {
            if (ci) Assert.Fail("No HEIC sample found. Set MEDIAX_SAMPLES to a folder containing example.heic.");
            Skip.If(true, "No HEIC sample (set MEDIAX_SAMPLES).");
        }

        using var tmp = new TempFolder();
        var src = tmp.File("IMG_0001.HEIC");
        File.Copy(sample, src);
        var result = Run(src);
        using var img = OpenOutput(result.Output!);
        Assert.True(Math.Max(img.Width, img.Height) <= 2560);
        Assert.True(img.Width > 0);
    }
}
