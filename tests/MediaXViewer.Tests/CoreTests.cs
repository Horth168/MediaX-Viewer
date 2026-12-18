using MediaXViewer.Core;
using MediaXViewer.Imaging;

namespace MediaXViewer.Tests;

public class MediaFormatsTests
{
    [Theory]
    [InlineData("a.heic", MediaKind.Image)]
    [InlineData("a.HEIF", MediaKind.Image)]
    [InlineData("a.jpg", MediaKind.Image)]
    [InlineData("a.JPEG", MediaKind.Image)]
    [InlineData("a.png", MediaKind.Image)]
    [InlineData("a.webp", MediaKind.Image)]
    [InlineData("a.gif", MediaKind.Image)]
    [InlineData("a.bmp", MediaKind.Image)]
    [InlineData("a.tiff", MediaKind.Image)]
    [InlineData("a.tif", MediaKind.Image)]
    [InlineData("a.ico", MediaKind.Image)]
    [InlineData("a.avif", MediaKind.Image)]
    [InlineData("IMG_7844.MOV", MediaKind.Video)]
    [InlineData("a.mp4", MediaKind.Video)]
    [InlineData("a.mkv", MediaKind.Video)]
    [InlineData("a.avi", MediaKind.Video)]
    [InlineData("a.wmv", MediaKind.Video)]
    [InlineData("a.m4v", MediaKind.Video)]
    [InlineData("a.webm", MediaKind.Video)]
    [InlineData("a.mpeg", MediaKind.Video)]
    [InlineData("a.mpg", MediaKind.Video)]
    [InlineData("a.3gp", MediaKind.Video)]
    [InlineData("a.mp3", MediaKind.Audio)]
    [InlineData("a.wav", MediaKind.Audio)]
    [InlineData("a.flac", MediaKind.Audio)]
    [InlineData("a.aac", MediaKind.Audio)]
    [InlineData("a.m4a", MediaKind.Audio)]
    [InlineData("a.ogg", MediaKind.Audio)]
    [InlineData("a.wma", MediaKind.Audio)]
    [InlineData("a.opus", MediaKind.Audio)]
    [InlineData("a.aiff", MediaKind.Audio)]
    [InlineData("a.txt", MediaKind.Unknown)]
    [InlineData("noextension", MediaKind.Unknown)]
    [InlineData("", MediaKind.Unknown)]
    public void Recognises_every_required_extension(string file, MediaKind expected)
    {
        Assert.Equal(expected, MediaFormats.GetKind(file));
    }

    [Fact]
    public void Extension_lists_have_no_duplicates()
    {
        var all = MediaFormats.ImageExtensions.Concat(MediaFormats.VideoExtensions).Concat(MediaFormats.AudioExtensions).ToList();
        Assert.Equal(all.Count, all.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(all, e => Assert.Matches("^\\.[a-z0-9]+$", e));
    }

    [Fact]
    public void Installer_registers_every_supported_extension()
    {
        var iss = FindRepoFile(Path.Combine("installer", "associations.iss"));
        var text = File.ReadAllText(iss);
        foreach (var ext in MediaFormats.AllExtensions)
        {
            Assert.Contains($@"Software\Classes\{ext}\OpenWithProgids", text);
            Assert.Contains($@"ValueName: ""{ext}""", text);
        }
    }

    [Theory]
    [InlineData("Image", "FilePhoto.ico")]
    [InlineData("Video", "FileVideo.ico")]
    [InlineData("Audio", "FileAudio.ico")]
    public void Each_media_kind_has_its_own_file_icon(string progIdKind, string icon)
    {
        // Explorer shows these icons when it has no thumbnail, so photos and videos must differ.
        var iss = File.ReadAllText(FindRepoFile(Path.Combine("installer", "MediaXViewer.iss")));
        Assert.Contains($@"MediaXViewer.{progIdKind}\DefaultIcon""; ValueType: string; ValueName: """"; ValueData: """"""{{app}}\icons\{icon}"""",0""", iss);
        var file = FindRepoFile(Path.Combine("assets", icon));
        var bytes = File.ReadAllBytes(file);
        Assert.Equal(new byte[] { 0, 0, 1, 0 }, bytes[..4]);        // ICO header
        Assert.True(BitConverter.ToUInt16(bytes, 4) >= 4);           // several sizes, 16 to 256 px
    }

    [Fact]
    public void Portable_registration_gets_kind_specific_icons_only_for_this_exe()
    {
        using var tmp = new TempFolder();
        var exe = Path.Combine(tmp.PathName, "MediaXViewer.exe");
        Directory.CreateDirectory(Path.Combine(tmp.PathName, "icons"));
        foreach (var n in new[] { "FilePhoto.ico", "FileVideo.ico", "FileAudio.ico" })
            File.WriteAllBytes(Path.Combine(tmp.PathName, "icons", n), new byte[] { 0, 0, 1, 0 });

        var root = @"Software\MediaXViewerTests\" + Guid.NewGuid().ToString("N");
        try
        {
            using var classes = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root);
            void Reg(string id, string target)
            {
                using var k = classes.CreateSubKey(id);
                using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", $"\"{target}\" \"%1\"");
                using (var d = k.CreateSubKey("DefaultIcon")) d.SetValue("", $"\"{target}\",0");
            }
            Reg("MediaXViewer.Image", exe);
            Reg("MediaXViewer.Video", exe);
            Reg("MediaXViewer.Audio", @"C:\Elsewhere\MediaXViewer.exe");   // another copy: leave alone

            Assert.True(MediaXViewer.Services.WindowsIntegration.RefreshFileIcons(classes, exe));
            string Icon(string id) => (string)classes.OpenSubKey(id + @"\DefaultIcon")!.GetValue("")!;
            Assert.EndsWith(@"icons\FilePhoto.ico"",0", Icon("MediaXViewer.Image"));
            Assert.EndsWith(@"icons\FileVideo.ico"",0", Icon("MediaXViewer.Video"));
            Assert.Equal(@"""C:\Elsewhere\MediaXViewer.exe"",0", Icon("MediaXViewer.Audio"));
            Assert.False(MediaXViewer.Services.WindowsIntegration.RefreshFileIcons(classes, exe));   // already current
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\MediaXViewerTests", false);
        }
    }

    [Theory]
    [InlineData(@"""C:\A b\MediaXViewer.exe"" ""%1""", @"C:\A b\MediaXViewer.exe")]
    [InlineData(@"C:\Apps\MediaXViewer.exe %1", @"C:\Apps\MediaXViewer.exe")]
    [InlineData("", null)]
    public void Exe_is_read_from_open_command(string command, string? expected)
        => Assert.Equal(expected, MediaXViewer.Services.WindowsIntegration.ExeFromCommand(command));

    [Fact]
    public void Stale_per_user_registration_is_removed_but_a_live_one_is_kept()
    {
        using var tmp = new TempFolder();
        var root = @"Software\MediaXViewerTests\" + Guid.NewGuid().ToString("N");
        try
        {
            using var hive = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root);
            void Register(string exe)
            {
                foreach (var id in new[] { "MediaXViewer.Image", "MediaXViewer.Video", "MediaXViewer.Audio" })
                {
                    using var c = hive.CreateSubKey($@"Software\Classes\{id}\shell\open\command");
                    c.SetValue("", $"\"{exe}\" \"%1\"");
                }
                using (var o = hive.CreateSubKey(@"Software\Classes\.heic\OpenWithProgids"))
                {
                    o.SetValue("MediaXViewer.Image", Array.Empty<byte>(), Microsoft.Win32.RegistryValueKind.None);
                    o.SetValue("Other.App", Array.Empty<byte>(), Microsoft.Win32.RegistryValueKind.None);
                }
                using (var r = hive.CreateSubKey(@"Software\RegisteredApplications"))
                {
                    r.SetValue("MediaX Viewer", @"Software\MediaXViewer\Capabilities");
                    r.SetValue("Other App", @"Software\Other\Capabilities");
                }
                using var caps = hive.CreateSubKey(@"Software\MediaXViewer\Capabilities");
                caps.SetValue("ApplicationIcon", $"\"{exe}\",0");
            }

            // A registration whose exe still exists is left alone.
            var live = tmp.Touch("MediaXViewer.exe");
            Register(live);
            Assert.False(MediaXViewer.Services.WindowsIntegration.RemoveStaleRegistration(hive));
            Assert.NotNull(hive.OpenSubKey(@"Software\Classes\MediaXViewer.Image"));

            // A portable copy that was deleted: only MediaX Viewer's own keys and values go.
            Register(Path.Combine(tmp.PathName, "deleted", "MediaXViewer.exe"));
            Assert.True(MediaXViewer.Services.WindowsIntegration.RemoveStaleRegistration(hive));
            Assert.Null(hive.OpenSubKey(@"Software\Classes\MediaXViewer.Image"));
            Assert.Null(hive.OpenSubKey(@"Software\MediaXViewer"));
            using var owp = hive.OpenSubKey(@"Software\Classes\.heic\OpenWithProgids")!;
            Assert.Equal(new[] { "Other.App" }, owp.GetValueNames());
            using var apps = hive.OpenSubKey(@"Software\RegisteredApplications")!;
            Assert.Equal(new[] { "Other App" }, apps.GetValueNames());
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\MediaXViewerTests", false);
        }
    }

    private const string ClsidText = "{6B1E8F3A-9C2D-4E7B-A5F1-3D8C0E2B7A94}";

    [Fact]
    public void Convert_verb_is_registered_for_heic_family_only()
    {
        var root = @"Software\MediaXViewerTests\" + Guid.NewGuid().ToString("N");
        try
        {
            using var hive = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root);
            using (var h = hive.CreateSubKey(@"Software\Classes\.heic")) h.SetValue("", "Other.Heic");
            MediaXViewer.Services.WindowsIntegration.RegisterConvertVerb(hive, @"C:\x\MediaXViewer.exe");

            foreach (var ext in MediaXViewer.Conversion.ConvertJob.VerbExtensions)
            {
                using var verb = hive.OpenSubKey($@"Software\Classes\SystemFileAssociations\{ext}\shell\MediaXViewer.ConvertJpg")!;
                Assert.Equal("Convert to JPG", verb.GetValue(""));
                Assert.Equal("\"C:\\x\\MediaXViewer.exe\",0", verb.GetValue("Icon"));
                Assert.Equal("Player", verb.GetValue("MultiSelectModel"));
                using var dt = verb.OpenSubKey("DropTarget")!;
                Assert.Equal(ClsidText, dt.GetValue("CLSID"));
            }
            Assert.Null(hive.OpenSubKey(@"Software\Classes\SystemFileAssociations\.jpg"));
            using (var clsid = hive.OpenSubKey($@"Software\Classes\CLSID\{ClsidText}")!)
            {
                Assert.Equal("MediaX Viewer Convert", clsid.GetValue(""));
                using var ls = clsid.OpenSubKey("LocalServer32")!;
                Assert.Equal("\"C:\\x\\MediaXViewer.exe\" -Embedding", ls.GetValue(""));
            }
            using var heic = hive.OpenSubKey(@"Software\Classes\.heic")!;
            Assert.Equal("Other.Heic", heic.GetValue(""));
            Assert.Null(heic.OpenSubKey("UserChoice"));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\MediaXViewerTests", false);
        }
    }

    [Fact]
    public void Convert_verb_is_removed_with_registration()
    {
        var root = @"Software\MediaXViewerTests\" + Guid.NewGuid().ToString("N");
        try
        {
            using var hive = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root);
            using (var s = hive.CreateSubKey(@"Software\Classes\SystemFileAssociations\.heic\shell\Other.Verb")) s.SetValue("", "keep");
            MediaXViewer.Services.WindowsIntegration.RegisterConvertVerb(hive, @"C:\x\MediaXViewer.exe");
            MediaXViewer.Services.WindowsIntegration.UnregisterConvertVerb(hive);

            foreach (var ext in MediaXViewer.Conversion.ConvertJob.VerbExtensions)
                Assert.Null(hive.OpenSubKey($@"Software\Classes\SystemFileAssociations\{ext}\shell\MediaXViewer.ConvertJpg"));
            Assert.Null(hive.OpenSubKey($@"Software\Classes\CLSID\{ClsidText}"));
            using var other = hive.OpenSubKey(@"Software\Classes\SystemFileAssociations\.heic\shell\Other.Verb")!;
            Assert.Equal("keep", other.GetValue(""));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\MediaXViewerTests", false);
        }
    }

    [Fact]
    public void Convert_verb_removal_deletes_empty_parents_but_keeps_others()
    {
        var root = @"Software\MediaXViewerTests\" + Guid.NewGuid().ToString("N");
        try
        {
            using var hive = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root);
            const string sfa = @"Software\Classes\SystemFileAssociations";
            // .webp\shell has another app's verb; .avif has a value of its own; .heic/.heif exist only because of us.
            using (var s = hive.CreateSubKey($@"{sfa}\.webp\shell\Other.Verb")) s.SetValue("", "keep");
            using (var a = hive.CreateSubKey($@"{sfa}\.avif")) a.SetValue("PerceivedType", "image");
            using (var o = hive.CreateSubKey($@"{sfa}\.jpg\shell")) { }   // not ours: never touched

            MediaXViewer.Services.WindowsIntegration.RegisterConvertVerb(hive, @"C:\x\MediaXViewer.exe");
            MediaXViewer.Services.WindowsIntegration.UnregisterConvertVerb(hive);

            Assert.Null(hive.OpenSubKey($@"{sfa}\.heic"));
            Assert.Null(hive.OpenSubKey($@"{sfa}\.heif"));
            using (var webp = hive.OpenSubKey($@"{sfa}\.webp\shell\Other.Verb")) Assert.Equal("keep", webp!.GetValue(""));
            using (var avif = hive.OpenSubKey($@"{sfa}\.avif")) Assert.Equal("image", avif!.GetValue("PerceivedType"));
            Assert.Null(hive.OpenSubKey($@"{sfa}\.avif\shell"));
            Assert.NotNull(hive.OpenSubKey($@"{sfa}\.jpg\shell"));
            Assert.NotNull(hive.OpenSubKey(sfa));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\MediaXViewerTests", false);
        }
    }

    [Fact]
    public void Portable_registration_from_1_0_gets_the_convert_verb()
    {
        var root = @"Software\MediaXViewerTests\" + Guid.NewGuid().ToString("N");
        const string exe = @"C:\Portable\MediaXViewer.exe";
        const string verbKey = @"Software\Classes\SystemFileAssociations\.heic\shell\MediaXViewer.ConvertJpg";
        try
        {
            using var hive = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root);
            void ProgId(string target)
            {
                using var c = hive.CreateSubKey(@"Software\Classes\MediaXViewer.Image\shell\open\command");
                c.SetValue("", $"\"{target}\" \"%1\"");
            }

            // No per-user ProgID (e.g. an all-users install): nothing is written.
            Assert.False(MediaXViewer.Services.WindowsIntegration.EnsureConvertVerb(hive, exe));
            Assert.Null(hive.OpenSubKey(@"Software\Classes"));

            // A per-user ProgID for another copy: not ours to change.
            ProgId(@"C:\Other\MediaXViewer.exe");
            Assert.False(MediaXViewer.Services.WindowsIntegration.EnsureConvertVerb(hive, exe));
            Assert.Null(hive.OpenSubKey(verbKey));
            Assert.Null(hive.OpenSubKey($@"Software\Classes\CLSID\{ClsidText}"));

            // A 1.0.x portable registration of this exe: the verb is added.
            ProgId(exe);
            Assert.True(MediaXViewer.Services.WindowsIntegration.EnsureConvertVerb(hive, exe));
            foreach (var ext in MediaXViewer.Conversion.ConvertJob.VerbExtensions)
            {
                using var dt = hive.OpenSubKey($@"Software\Classes\SystemFileAssociations\{ext}\shell\MediaXViewer.ConvertJpg\DropTarget");
                Assert.Equal(ClsidText, dt!.GetValue("CLSID"));
            }
            using (var ls = hive.OpenSubKey($@"Software\Classes\CLSID\{ClsidText}\LocalServer32"))
                Assert.Equal($"\"{exe}\" -Embedding", ls!.GetValue(""));
            Assert.False(MediaXViewer.Services.WindowsIntegration.EnsureConvertVerb(hive, exe));   // already current

            // The COM server points at an older copy: re-pointed at this exe.
            using (var ls = hive.CreateSubKey($@"Software\Classes\CLSID\{ClsidText}\LocalServer32"))
                ls.SetValue("", @"""C:\Old\MediaXViewer.exe"" -Embedding");
            Assert.True(MediaXViewer.Services.WindowsIntegration.EnsureConvertVerb(hive, exe));
            using (var ls = hive.OpenSubKey($@"Software\Classes\CLSID\{ClsidText}\LocalServer32"))
                Assert.Equal($"\"{exe}\" -Embedding", ls!.GetValue(""));

            // One extension's verb was removed: restored.
            hive.DeleteSubKeyTree(verbKey);
            Assert.True(MediaXViewer.Services.WindowsIntegration.EnsureConvertVerb(hive, exe));
            Assert.NotNull(hive.OpenSubKey(verbKey + @"\DropTarget"));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\MediaXViewerTests", false);
        }
    }

    [Fact]
    public void Stale_registration_cleanup_removes_convert_verb()
    {
        using var tmp = new TempFolder();
        var root = @"Software\MediaXViewerTests\" + Guid.NewGuid().ToString("N");
        try
        {
            using var hive = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root);
            var gone = Path.Combine(tmp.PathName, "deleted", "MediaXViewer.exe");
            using (var c = hive.CreateSubKey(@"Software\Classes\MediaXViewer.Image\shell\open\command")) c.SetValue("", $"\"{gone}\" \"%1\"");
            MediaXViewer.Services.WindowsIntegration.RegisterConvertVerb(hive, gone);

            Assert.True(MediaXViewer.Services.WindowsIntegration.RemoveStaleRegistration(hive));
            Assert.Null(hive.OpenSubKey($@"Software\Classes\CLSID\{ClsidText}"));
            foreach (var ext in MediaXViewer.Conversion.ConvertJob.VerbExtensions)
                Assert.Null(hive.OpenSubKey($@"Software\Classes\SystemFileAssociations\{ext}\shell\MediaXViewer.ConvertJpg"));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\MediaXViewerTests", false);
        }
    }

    [Fact]
    public void File_icons_are_different_from_each_other()
    {
        var hashes = new[] { "FilePhoto.ico", "FileVideo.ico", "FileAudio.ico" }
            .Select(n => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(FindRepoFile(Path.Combine("assets", n))))));
        Assert.Equal(3, hashes.Distinct().Count());
    }

    internal static string FindRepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException(relative);
    }
}

public class NaturalSortTests
{
    [Fact]
    public void Sorts_numbers_numerically()
    {
        var names = new[] { "IMG_10.HEIC", "IMG_2.HEIC", "IMG_1.HEIC", "img_3.heic" };
        var sorted = names.OrderBy(n => n, NaturalStringComparer.Instance).ToArray();
        Assert.Equal(new[] { "IMG_1.HEIC", "IMG_2.HEIC", "img_3.heic", "IMG_10.HEIC" }, sorted);
    }

    [Fact]
    public void Managed_fallback_matches()
    {
        Assert.True(NaturalStringComparer.ManagedCompare("IMG_2", "IMG_10") < 0);
        Assert.True(NaturalStringComparer.ManagedCompare("b", "A") > 0);
        Assert.Equal(0, NaturalStringComparer.ManagedCompare("x01", "x1"));
    }
}

public class FolderScannerTests
{
    [Fact]
    public void Finds_only_supported_files_and_sorts_by_name()
    {
        using var tmp = new TempFolder();
        tmp.Touch("IMG_7793.HEIC");
        tmp.Touch("IMG_7792.HEIC");
        tmp.Touch("IMG_7844.MOV");
        tmp.Touch("video.mp4");
        tmp.Touch("photo.jpg");
        tmp.Touch("music.mp3");
        tmp.Touch("notes.txt");
        tmp.Touch("desktop.ini");
        Directory.CreateDirectory(tmp.File("subfolder.jpg"));

        var items = FolderScanner.Sort(FolderScanner.Scan(tmp.PathName), SortMode.Name, false);
        Assert.Equal(new[] { "IMG_7792.HEIC", "IMG_7793.HEIC", "IMG_7844.MOV", "music.mp3", "photo.jpg", "video.mp4" }, items.Select(i => i.Name));
    }

    [Fact]
    public void Sorts_by_date_type_and_size()
    {
        using var tmp = new TempFolder();
        var t0 = new DateTime(2024, 1, 1, 12, 0, 0);
        tmp.Touch("c.jpg", t0.AddHours(1), 30);
        tmp.Touch("a.mp4", t0.AddHours(3), 10);
        tmp.Touch("b.mp3", t0.AddHours(2), 20);
        var scanned = FolderScanner.Scan(tmp.PathName);

        Assert.Equal(new[] { "c.jpg", "b.mp3", "a.mp4" }, FolderScanner.Sort(scanned, SortMode.DateModified, false).Select(i => i.Name));
        Assert.Equal(new[] { "a.mp4", "b.mp3", "c.jpg" }, FolderScanner.Sort(scanned, SortMode.DateModified, true).Select(i => i.Name));
        Assert.Equal(new[] { "c.jpg", "a.mp4", "b.mp3" }, FolderScanner.Sort(scanned, SortMode.Type, false).Select(i => i.Name));
        Assert.Equal(new[] { "a.mp4", "b.mp3", "c.jpg" }, FolderScanner.Sort(scanned, SortMode.Size, false).Select(i => i.Name));
    }

    [Fact]
    public void Handles_large_folders_quickly()
    {
        using var tmp = new TempFolder();
        for (int i = 0; i < 3000; i++) tmp.Touch($"IMG_{i}.HEIC");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var items = FolderScanner.Sort(FolderScanner.Scan(tmp.PathName), SortMode.Name, false);
        sw.Stop();
        Assert.Equal(3000, items.Count);
        Assert.Equal("IMG_0.HEIC", items[0].Name);
        Assert.Equal("IMG_2999.HEIC", items[^1].Name);
        Assert.True(sw.ElapsedMilliseconds < 5000, $"Scanning took {sw.ElapsedMilliseconds} ms");
    }
}

public class OpenRequestTests
{
    [Fact]
    public void Single_file_browses_its_folder()
    {
        using var tmp = new TempFolder();
        tmp.Touch("a.jpg");
        var b = tmp.Touch("b.heic");
        tmp.Touch("c.mov");
        var req = OpenRequest.FromArguments(new[] { b });
        Assert.True(req.BrowsesFolder);
        Assert.Equal(b, req.StartFile);
        var items = req.BuildItems(SortMode.Name, false);
        Assert.Equal(3, items.Count);
    }

    [Fact]
    public void Multiple_files_become_the_selection()
    {
        using var tmp = new TempFolder();
        var a = tmp.Touch("a.jpg");
        tmp.Touch("b.jpg");
        var c = tmp.Touch("c.mp4");
        var req = OpenRequest.FromArguments(new[] { c, a });
        Assert.False(req.BrowsesFolder);
        Assert.Equal(c, req.StartFile);
        Assert.Equal(new[] { "a.jpg", "c.mp4" }, req.BuildItems(SortMode.Name, false).Select(i => i.Name));
    }

    [Fact]
    public void Files_arriving_one_per_process_merge_into_one_selection()
    {
        // File Explorer launches one process per selected file; each forwards a single path.
        using var tmp = new TempFolder();
        var files = new[] { "a.jpg", "b.png", "c.heic", "d.mov" }.Select(n => tmp.Touch(n)).ToArray();
        tmp.Touch("unselected.jpg");

        var request = OpenRequest.FromArguments(new[] { files[0] });
        foreach (var f in files.Skip(1))
        {
            request = OpenRequest.Merge(request, OpenRequest.FromArguments(new[] { f }))!;
            Assert.NotNull(request);
        }
        Assert.False(request.BrowsesFolder);
        Assert.Equal(files, request.Files);
        Assert.Equal(4, request.BuildItems(SortMode.Name, false).Count);
    }

    [Fact]
    public void Folder_requests_are_never_merged()
    {
        using var tmp = new TempFolder();
        var a = tmp.Touch("a.jpg");
        Assert.Null(OpenRequest.Merge(OpenRequest.FromArguments(new[] { a }), OpenRequest.FromArguments(new[] { tmp.PathName })));
        Assert.Null(OpenRequest.Merge(OpenRequest.FromArguments(new[] { tmp.PathName }), OpenRequest.FromArguments(new[] { a })));
    }

    [Fact]
    public void Folder_argument_browses_folder()
    {
        using var tmp = new TempFolder();
        tmp.Touch("a.png");
        var req = OpenRequest.FromArguments(new[] { tmp.PathName });
        Assert.True(req.BrowsesFolder);
        Assert.Single(req.BuildItems(SortMode.Name, false));
    }

    [Fact]
    public void Reports_missing_and_unsupported_files()
    {
        using var tmp = new TempFolder();
        var txt = tmp.Touch("readme.txt");
        var req = OpenRequest.FromArguments(new[] { tmp.File("missing.jpg"), txt, "--some-flag" });
        Assert.True(req.IsEmpty);
        Assert.Single(req.Missing);
        Assert.Single(req.Unsupported);
    }
}

public class SettingsTests
{
    [Fact]
    public void Round_trips_and_survives_corrupt_file()
    {
        using var tmp = new TempFolder();
        var file = tmp.File("settings.json");
        var s = new AppSettings { Theme = ThemeMode.Light, DefaultZoom = ZoomBehavior.OriginalSize, Volume = 33, SortMode = SortMode.DateModified };
        s.Save(file);
        var loaded = AppSettings.Load(file);
        Assert.Equal(ThemeMode.Light, loaded.Theme);
        Assert.Equal(ZoomBehavior.OriginalSize, loaded.DefaultZoom);
        Assert.Equal(33, loaded.Volume);
        Assert.Equal(SortMode.DateModified, loaded.SortMode);
        Assert.True(double.IsNaN(loaded.WindowLeft));

        File.WriteAllText(file, "{ not json");
        var fallback = AppSettings.Load(file);
        Assert.Equal(ThemeMode.System, fallback.Theme);
    }

    [Fact]
    public void Convert_settings_default_to_telegram_preset()
    {
        Assert.Equal(MediaXViewer.Conversion.ConvertOptions.Telegram, new AppSettings().Convert.ToOptions());
        Assert.False(new AppSettings().Convert.AllPhotos);
    }

    [Fact]
    public void Null_convert_settings_fall_back_to_defaults()
    {
        using var tmp = new TempFolder();
        var file = tmp.File("settings.json");
        File.WriteAllText(file, "{ \"Theme\": \"Light\", \"Convert\": null }");
        var loaded = AppSettings.Load(file);
        Assert.Equal(ThemeMode.Light, loaded.Theme);
        Assert.NotNull(loaded.Convert);
        Assert.Equal(MediaXViewer.Conversion.ConvertOptions.Telegram, loaded.Convert.ToOptions());
    }

    [Fact]
    public void Convert_settings_round_trip()
    {
        using var tmp = new TempFolder();
        var file = tmp.File("settings.json");
        var s = new AppSettings();
        s.Convert.Format = MediaXViewer.Conversion.OutputFormat.Png;
        s.Convert.MaxLongSide = null;
        s.Convert.RemoveLocation = false;
        s.Convert.AllPhotos = true;
        s.Save(file);
        var o = AppSettings.Load(file).Convert;
        Assert.Equal(MediaXViewer.Conversion.OutputFormat.Png, o.Format);
        Assert.Null(o.MaxLongSide);
        Assert.False(o.RemoveLocation);
        Assert.True(o.AllPhotos);
        Assert.Equal(new MediaXViewer.Conversion.ConvertOptions(MediaXViewer.Conversion.OutputFormat.Png, null, 85, false, null), o.ToOptions());
    }

    [Fact]
    public void Thumbnail_cache_key_changes_when_file_changes()
    {
        var t = new DateTime(2024, 5, 1);
        var a = ThumbnailService.CacheKey(@"C:\x\IMG_1.HEIC", 100, t);
        Assert.Equal(a, ThumbnailService.CacheKey(@"c:\X\img_1.heic", 100, t));
        Assert.NotEqual(a, ThumbnailService.CacheKey(@"C:\x\IMG_1.HEIC", 101, t));
        Assert.NotEqual(a, ThumbnailService.CacheKey(@"C:\x\IMG_1.HEIC", 100, t.AddSeconds(1)));
    }
}

public class FormatTests
{
    [Fact]
    public void Formats_sizes_and_durations()
    {
        Assert.Equal("512 bytes", Format.FileSize(512));
        Assert.Equal("1:05", Format.Duration(TimeSpan.FromSeconds(65)));
        Assert.Equal("1:01:05", Format.Duration(TimeSpan.FromSeconds(3665)));
    }
}
