using System.Security.Cryptography;
using System.Text;
using ImageMagick;
using ImageMagick.Drawing;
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
    internal static string MakePhoto(TempFolder tmp, string name, int w, int h, ushort orientation = 1,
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

    [Theory]
    [InlineData("png", MagickFormat.Png)]
    [InlineData("webp", MagickFormat.WebP)]
    public void Transparent_photo_gets_a_white_background_in_jpg(string ext, MagickFormat format)
    {
        using var tmp = new TempFolder();
        var src = tmp.File("clear." + ext);
        using (var img = new MagickImage(MagickColors.Transparent, 200, 100))
        {
            img.Draw(new Drawables().FillColor(MagickColors.Red).Rectangle(50, 25, 150, 75));
            using var fs = File.Create(src);
            img.Write(fs, format);
        }

        using var jpg = OpenOutput(Run(src).Output!);
        using (var pixels = jpg.GetPixels())
        {
            var corner = pixels.GetPixel(0, 0).ToColor()!;
            Assert.True(corner.R > 245 && corner.G > 245 && corner.B > 245, $"corner pixel was {corner}");
            var middle = pixels.GetPixel(100, 50).ToColor()!;
            Assert.True(middle.R > 200 && middle.G < 60 && middle.B < 60, $"middle pixel was {middle}");
        }

        // PNG output keeps the transparency.
        using var png = OpenOutput(Run(src, ConvertOptions.Telegram with { Format = OutputFormat.Png }).Output!);
        Assert.True(png.HasAlpha);
        using var pngPixels = png.GetPixels();
        Assert.Equal(0, pngPixels.GetPixel(0, 0).ToColor()!.A);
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

public class ConvertJobTests
{
    private static ConvertOptions Opts => ConvertOptions.Telegram;

    private sealed class SyncProgress(Action<ConvertProgress> onReport) : IProgress<ConvertProgress>
    {
        public void Report(ConvertProgress value) => onReport(value);
    }

    [Fact]
    public async Task Converts_all_and_reports_progress()
    {
        using var tmp = new TempFolder();
        var files = Enumerable.Range(1, 5).Select(i => ConversionTests.MakePhoto(tmp, $"p{i}.jpg", 400, 300)).ToList();
        var reports = new List<ConvertProgress>();
        var summary = await ConvertJob.RunAsync(files, Opts, new SyncProgress(p => { lock (reports) reports.Add(p); }), CancellationToken.None);
        Assert.Equal(5, summary.Converted);
        Assert.False(summary.Cancelled);
        Assert.Null(summary.BlockedMessage);
        Assert.Equal(files, summary.Results.Select(r => r.Source).ToList()); // input order
        Assert.Equal(5, reports[^1].Done);
        Assert.Equal(5, reports[^1].Total);
    }

    [Fact]
    public async Task Bad_file_is_skipped_others_convert()
    {
        using var tmp = new TempFolder();
        var files = Enumerable.Range(1, 3).Select(i => ConversionTests.MakePhoto(tmp, $"p{i}.jpg", 400, 300)).ToList();
        files.Add(tmp.Touch("bad.heic", size: 0));
        var junk = tmp.File("broken.heic");
        File.WriteAllBytes(junk, new Random(1).GetItems(new byte[] { 1, 2, 3, 4, 5, 6, 7 }, 4096));
        files.Add(junk);
        var summary = await ConvertJob.RunAsync(files, Opts, null, CancellationToken.None);
        Assert.Equal(3, summary.Converted);
        Assert.Equal(2, summary.Skipped);
        Assert.All(summary.Results.Where(r => !r.Ok), r => Assert.False(string.IsNullOrWhiteSpace(r.Error)));
    }

    [Fact]
    public async Task Second_run_never_overwrites()
    {
        using var tmp = new TempFolder();
        var src = ConversionTests.MakePhoto(tmp, "a.jpg", 400, 300);
        var first = await ConvertJob.RunAsync([src], Opts, null, CancellationToken.None);
        var firstOut = first.Outputs.Single();
        var hash = SHA256.HashData(File.ReadAllBytes(firstOut));
        var second = await ConvertJob.RunAsync([src], Opts, null, CancellationToken.None);
        Assert.Equal("a.jpg", Path.GetFileName(firstOut));
        Assert.Equal("a (2).jpg", Path.GetFileName(second.Outputs.Single()));
        Assert.Equal(hash, SHA256.HashData(File.ReadAllBytes(firstOut)));
    }

    [Fact]
    public async Task Two_folders_get_their_own_Converted()
    {
        using var tmp = new TempFolder();
        Directory.CreateDirectory(tmp.File("x"));
        Directory.CreateDirectory(tmp.File("y"));
        var a = ConversionTests.MakePhoto(tmp, Path.Combine("x", "a.jpg"), 400, 300);
        var b = ConversionTests.MakePhoto(tmp, Path.Combine("y", "b.jpg"), 400, 300);
        var summary = await ConvertJob.RunAsync([a, b], Opts, null, CancellationToken.None);
        Assert.Equal(2, summary.Converted);
        Assert.True(File.Exists(Path.Combine(tmp.PathName, "x", "Converted", "a.jpg")));
        Assert.True(File.Exists(Path.Combine(tmp.PathName, "y", "Converted", "b.jpg")));
        Assert.Equal(2, summary.OutputFolders.Count);
        Assert.Contains(Path.Combine(tmp.PathName, "x", "Converted"), summary.OutputFolders);
        Assert.Contains(Path.Combine(tmp.PathName, "y", "Converted"), summary.OutputFolders);
    }

    [Fact]
    public async Task Cancel_keeps_finished_files()
    {
        using var tmp = new TempFolder();
        var files = Enumerable.Range(1, 16).Select(i => ConversionTests.MakePhoto(tmp, $"p{i}.jpg", 600, 400)).ToList();
        using var cts = new CancellationTokenSource();
        var summary = await ConvertJob.RunAsync(files, Opts, new SyncProgress(_ => cts.Cancel()), cts.Token);
        Assert.True(summary.Cancelled);
        Assert.NotEmpty(summary.Outputs);
        Assert.All(summary.Outputs, o => Assert.True(File.Exists(o)));
        var folder = Path.Combine(tmp.PathName, "Converted");
        Assert.All(Directory.GetFiles(folder, "*.jpg"), f => Assert.True(new FileInfo(f).Length > 0));
        Assert.Equal(summary.Outputs.Count, Directory.GetFiles(folder).Length);
    }

    [Fact]
    public async Task Unwritable_folder_is_blocked()
    {
        using var tmp = new TempFolder();
        var dir = Directory.CreateDirectory(tmp.File("ro"));
        var src = ConversionTests.MakePhoto(tmp, Path.Combine("ro", "a.jpg"), 400, 300);
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var rule = new System.Security.AccessControl.FileSystemAccessRule(user,
            System.Security.AccessControl.FileSystemRights.CreateFiles | System.Security.AccessControl.FileSystemRights.CreateDirectories |
            System.Security.AccessControl.FileSystemRights.WriteData | System.Security.AccessControl.FileSystemRights.AppendData,
            System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
            System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Deny);
        try
        {
            var acl = dir.GetAccessControl();
            acl.AddAccessRule(rule);
            dir.SetAccessControl(acl);
            var summary = await ConvertJob.RunAsync([src], Opts, null, CancellationToken.None);
            Assert.Equal(ConvertJob.NotOnPcMessage, summary.BlockedMessage);
            Assert.Empty(summary.Outputs);
            Assert.Equal(1, summary.Blocked);
        }
        finally
        {
            var acl = dir.GetAccessControl();
            acl.RemoveAccessRule(rule);
            dir.SetAccessControl(acl);
        }
        Assert.False(Directory.Exists(Path.Combine(dir.FullName, "Converted")));
    }

    [Fact]
    public async Task Unwritable_chosen_folder_asks_for_another_folder()
    {
        using var tmp = new TempFolder();
        var src = ConversionTests.MakePhoto(tmp, "a.jpg", 400, 300);
        var dir = Directory.CreateDirectory(tmp.File("ro out"));
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var rule = new System.Security.AccessControl.FileSystemAccessRule(user,
            System.Security.AccessControl.FileSystemRights.CreateFiles | System.Security.AccessControl.FileSystemRights.CreateDirectories |
            System.Security.AccessControl.FileSystemRights.WriteData | System.Security.AccessControl.FileSystemRights.AppendData,
            System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
            System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Deny);
        try
        {
            var acl = dir.GetAccessControl();
            acl.AddAccessRule(rule);
            dir.SetAccessControl(acl);
            var summary = await ConvertJob.RunAsync([src], Opts with { OutputFolder = dir.FullName }, null, CancellationToken.None);
            Assert.Equal($"Can't save to {dir.FullName}. Choose another folder in Convert.", summary.BlockedMessage);
            Assert.Empty(summary.Outputs);
            Assert.Equal(1, summary.Blocked);
        }
        finally
        {
            var acl = dir.GetAccessControl();
            acl.RemoveAccessRule(rule);
            dir.SetAccessControl(acl);
        }
    }

    [Fact]
    public async Task Missing_source_with_chosen_folder_still_says_copy_to_pc()
    {
        using var tmp = new TempFolder();
        var opts = Opts with { OutputFolder = tmp.File("out") };
        var summary = await ConvertJob.RunAsync([tmp.File("missing.heic")], opts, null, CancellationToken.None);
        Assert.Equal(ConvertJob.NotOnPcMessage, summary.BlockedMessage);
    }

    [Fact]
    public async Task Missing_path_is_blocked()
    {
        var summary = await ConvertJob.RunAsync([@"::{20D04FE0-3AEA-1069-A2D8-08002B30309D}\iPhone\DCIM\IMG_1.HEIC"], Opts, null, CancellationToken.None);
        Assert.Equal(ConvertJob.NotOnPcMessage, summary.BlockedMessage);
        Assert.Empty(summary.Results);
    }

    [Fact]
    public async Task Blocked_inputs_do_not_stop_the_others()
    {
        using var tmp = new TempFolder();
        var good = ConversionTests.MakePhoto(tmp, "a.jpg", 400, 300);
        var summary = await ConvertJob.RunAsync([good, tmp.File("missing.jpg")], Opts, null, CancellationToken.None);
        Assert.Equal(1, summary.Converted);
        Assert.Equal(1, summary.Blocked);
        Assert.Equal(ConvertJob.NotOnPcMessage, summary.BlockedMessage);
    }

    [Fact]
    public void Only_verb_types_from_explorer()
    {
        Assert.True(ConvertJob.IsVerbType("a.HEIC"));
        Assert.False(ConvertJob.IsVerbType("a.jpg"));
    }
}

public class DropTargetTests
{
    private static System.Runtime.InteropServices.ComTypes.IDataObject AsCom(System.Windows.DataObject data) =>
        (System.Runtime.InteropServices.ComTypes.IDataObject)data;

    [Fact]
    public void Reads_two_hundred_files_from_one_drop()
    {
        var paths = Enumerable.Range(1, 200).Select(i => $@"C:\Photos\Trip ទីក្រុង\IMG_{i:0000}.HEIC").ToArray();
        var data = new System.Windows.DataObject(System.Windows.DataFormats.FileDrop, paths);
        var files = ConvertDropTarget.ReadFileDrop(AsCom(data));
        Assert.NotNull(files);
        Assert.Equal(paths, files);
    }

    [Fact]
    public void Drop_without_file_paths_returns_null()
    {
        var data = new System.Windows.DataObject(System.Windows.DataFormats.Text, "IMG_0001.HEIC");
        Assert.Null(ConvertDropTarget.ReadFileDrop(AsCom(data)));
    }

    [Fact]
    public void Convert_switch_runs_without_main_window()
    {
        using var tmp = new TempFolder();
        var a = ConversionTests.MakePhoto(tmp, "a.jpg", 400, 300);
        var b = ConversionTests.MakePhoto(tmp, "b b.jpg", 300, 400);
        var exe = Path.Combine(AppContext.BaseDirectory, "MediaXViewer.exe");
        Assert.True(File.Exists(exe), exe);

        var start = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false };
        start.ArgumentList.Add("--convert");
        start.ArgumentList.Add(a);
        start.ArgumentList.Add(b);
        start.Environment["MEDIAX_NO_REVEAL"] = "1";
        using var process = System.Diagnostics.Process.Start(start)!;
        try
        {
            Assert.True(process.WaitForExit(60_000), "MediaXViewer --convert did not exit within 60 s");
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        Assert.Equal(0, process.ExitCode);
        Assert.True(File.Exists(Path.Combine(tmp.PathName, "Converted", "a.jpg")));
        Assert.True(File.Exists(Path.Combine(tmp.PathName, "Converted", "b b.jpg")));
    }
}
