using System.Text;
using ImageMagick;
using LibVLCSharp.Shared;
using MediaXViewer.Core;
using MediaXViewer.Media;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Xunit.Abstractions;

namespace MediaXViewer.Tests;

/// <summary>
/// Creates real media files once per test run, so decoding is exercised on genuine streams without
/// committing media to the repository:
///  * libVLC's own encoders (MPEG-4, MPEG-2, WMV, AAC, Vorbis, Opus, FLAC, WMA)
///  * Windows Media Foundation (H.264/AAC MP4 and — when the HEVC extension is installed — HEVC)
/// </summary>
public sealed class GeneratedMedia : IDisposable
{
    private readonly TempFolder _tmp = new();
    private readonly Dictionary<string, string?> _cache = new();

    public GeneratedMedia()
    {
        Folder = _tmp.PathName;
        Wav = _tmp.File("tone.wav");
        WriteWav(Wav, seconds: 3, sampleRate: 44100);
        Png = _tmp.File("frame.png");
        using (var img = ImagingTests.MakePicture(640, 360)) img.Write(Png, MagickFormat.Png);
    }

    public string Folder { get; }
    public string Wav { get; }
    public string Png { get; }
    public string? LastError { get; private set; }

    /// <summary>Transcodes the test picture + tone with libVLC; returns null if that failed.</summary>
    public string? Make(string name, string transcode, string mux)
    {
        lock (_cache)
        {
            if (_cache.TryGetValue(name, out var existing)) return existing;
            var output = _tmp.File(name);
            var ok = TranscodeWithVlc(output, transcode, mux).GetAwaiter().GetResult();
            var result = ok && File.Exists(output) && new FileInfo(output).Length > 1000 ? output : null;
            _cache[name] = result;
            return result;
        }
    }

    /// <summary>Encodes with Windows Media Foundation (H.264 or HEVC in MP4/MOV-style container).</summary>
    public string? MakeWithWindows(string name, bool hevc)
    {
        lock (_cache)
        {
            if (_cache.TryGetValue(name, out var existing)) return existing;
            string? result = null;
            try
            {
                var source = Make("source.wmv", "vcodec=WMV2,vb=2000,acodec=wma2,ab=128,channels=2,samplerate=44100", "asf");
                if (source is null) { LastError = "No source clip"; }
                else result = TranscodeWithWindows(source, _tmp.File(name), hevc).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            _cache[name] = result;
            return result;
        }
    }

    private async Task<string?> TranscodeWithWindows(string source, string output, bool hevc)
    {
        var src = await StorageFile.GetFileFromPathAsync(source);
        var folder = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(output)!);
        var dst = await folder.CreateFileAsync(Path.GetFileName(output), CreationCollisionOption.ReplaceExisting);
        var profile = hevc ? MediaEncodingProfile.CreateHevc(VideoEncodingQuality.HD720p) : MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
        profile.Video.Width = 640;
        profile.Video.Height = 360;
        var transcoder = new MediaTranscoder { HardwareAccelerationEnabled = false };
        var prepared = await transcoder.PrepareFileTranscodeAsync(src, dst, profile);
        if (!prepared.CanTranscode)
        {
            LastError = "Windows cannot transcode: " + prepared.FailureReason;
            return null;
        }
        await prepared.TranscodeAsync();
        return new FileInfo(output).Length > 1000 ? output : null;
    }

    private async Task<bool> TranscodeWithVlc(string output, string transcode, string mux)
    {
        var lib = await VlcEngine.GetAsync();
        var hasVideo = transcode.Contains("vcodec");
        var media = new LibVLCSharp.Shared.Media(lib, hasVideo ? Png : Wav, FromType.FromPath);
        if (hasVideo)
        {
            media.AddOption(":image-duration=3");
            media.AddOption(":image-fps=25/1");
            media.AddOption(":input-slave=" + new Uri(Wav).AbsoluteUri);
        }
        var dst = output.Replace("'", "\\'");
        media.AddOption($":sout=#transcode{{{transcode}}}:std{{access=file,mux={mux},dst='{dst}'}}");
        media.AddOption(":sout-keep");
        media.AddOption(":sout-all");

        var player = new LibVLCSharp.Shared.MediaPlayer(media);
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        player.EndReached += (_, _) => done.TrySetResult(true);
        player.EncounteredError += (_, _) => done.TrySetResult(false);
        player.Play();
        var finished = await Task.WhenAny(done.Task, Task.Delay(30000));
        var ok = finished == done.Task && done.Task.Result;
        await Task.Run(player.Stop);
        VlcEngine.DisposeLater(player, 1000);
        VlcEngine.DisposeLater(media, 2000);
        return ok;
    }

    public static void WriteWav(string path, int seconds, int sampleRate)
    {
        const short channels = 2, bits = 16;
        int samples = seconds * sampleRate;
        using var w = new BinaryWriter(File.Create(path));
        int dataSize = samples * channels * bits / 8;
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataSize); w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write(channels); w.Write(sampleRate);
        w.Write(sampleRate * channels * bits / 8); w.Write((short)(channels * bits / 8)); w.Write(bits);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataSize);
        for (int i = 0; i < samples; i++)
        {
            var v = (short)(Math.Sin(2 * Math.PI * 440 * i / sampleRate) * 8000);
            w.Write(v); w.Write(v);
        }
    }

    public void Dispose()
    {
        // Give deferred libVLC releases time to finish before deleting files.
        Thread.Sleep(2500);
        _tmp.Dispose();
    }
}

public class MediaTests : IClassFixture<GeneratedMedia>
{
    private readonly GeneratedMedia _media;
    private readonly ITestOutputHelper _out;

    public MediaTests(GeneratedMedia media, ITestOutputHelper output)
    {
        _media = media;
        _out = output;
    }

    [Fact]
    public async Task LibVlc_loads_bundled_engine()
    {
        var lib = await VlcEngine.GetAsync();
        Assert.False(string.IsNullOrEmpty(lib.Version));
        _out.WriteLine("libVLC " + lib.Version);
    }

    [Fact]
    public async Task Reads_wav_duration_and_format()
    {
        var details = await MediaInfoReader.ReadAsync(_media.Wav, MediaKind.Audio);
        Assert.InRange(details.Duration.TotalSeconds, 2.9, 3.1);
        Assert.Equal(2, details.AudioChannels);
        Assert.Equal(44100, details.SampleRate);
    }

    // name, libVLC transcode chain, mux, expect audio track, check duration
    public static IEnumerable<object[]> VideoCases => new[]
    {
        new object[] { "mpeg4.mp4", "vcodec=mp4v,vb=1500,acodec=mp4a,ab=128,channels=2,samplerate=44100", "mp4", true, true },
        new object[] { "mpeg4.mov", "vcodec=mp4v,vb=1500,acodec=mp4a,ab=128,channels=2,samplerate=44100", "mov", true, true },
        new object[] { "mpeg4.m4v", "vcodec=mp4v,vb=1500,acodec=mp4a,ab=128,channels=2,samplerate=44100", "mp4", true, true },
        new object[] { "mpeg4.3gp", "vcodec=mp4v,vb=500,acodec=mp4a,ab=64,channels=2,samplerate=44100", "mp4", true, true },
        new object[] { "mpeg4.mkv", "vcodec=mp4v,vb=1500,acodec=vorb,ab=128,channels=2,samplerate=44100", "mkv", true, true },
        new object[] { "mpeg4.avi", "vcodec=mp4v,vb=1500,acodec=mp4a,ab=128,channels=2,samplerate=44100", "avi", false, false },
        new object[] { "mpeg2.mpg", "vcodec=mp2v,vb=2000", "ps", false, false },
        new object[] { "mpeg1.mpeg", "vcodec=mp1v,vb=2000", "mpeg1", false, false },
        new object[] { "wmv2.wmv", "vcodec=WMV2,vb=1500,acodec=wma2,ab=128,channels=2,samplerate=44100", "asf", true, false },
    };

    [Theory]
    [MemberData(nameof(VideoCases))]
    public async Task Decodes_and_thumbnails_video(string name, string transcode, string mux, bool expectAudio, bool checkDuration)
    {
        var file = _media.Make(name, transcode, mux);
        Assert.True(file is not null, $"Could not generate {name} with libVLC encoders");
        await AssertPlayableVideo(file!, expectAudio, checkDuration, null);
    }

    [SkippableFact]
    public async Task Decodes_h264_aac_mp4_encoded_by_windows()
    {
        var file = _media.MakeWithWindows("h264.mp4", hevc: false);
        // Windows Server CI images may lack Media Foundation; on a desktop this must work.
        Skip.If(file is null && Environment.GetEnvironmentVariable("CI") == "true",
            "Windows H.264 encoder unavailable on this CI runner: " + _media.LastError);
        Assert.True(file is not null, "Windows H.264 encode failed: " + _media.LastError);
        await AssertPlayableVideo(file!, expectAudio: true, checkDuration: true, codecHint: "H.264");
    }

    [SkippableFact]
    public async Task Decodes_hevc_encoded_by_windows()
    {
        var file = _media.MakeWithWindows("hevc.mov", hevc: true);
        Skip.If(file is null, "Windows HEVC encoder not installed on this machine (HEVC Video Extensions): " + _media.LastError);
        await AssertPlayableVideo(file!, expectAudio: true, checkDuration: true, codecHint: "HEVC");
    }

    private async Task AssertPlayableVideo(string file, bool expectAudio, bool checkDuration, string? codecHint)
    {
        var details = await MediaInfoReader.ReadAsync(file, MediaKind.Video);
        _out.WriteLine($"{Path.GetFileName(file)}: {details.Width}x{details.Height} {details.VideoCodec} / {details.AudioCodec} {details.Duration}");
        Assert.Equal(640, details.Width);
        Assert.Equal(360, details.Height);
        Assert.NotNull(details.VideoCodec);
        if (codecHint is not null) Assert.Contains(codecHint, details.VideoCodec);
        if (expectAudio) Assert.NotNull(details.AudioCodec);
        if (checkDuration) Assert.InRange(details.Duration.TotalSeconds, 2.0, 4.0);

        // Actually decode pixels through libVLC (same path as thumbnails).
        var frame = await VideoFrameGrabber.GrabAsync(file, 160, CancellationToken.None);
        Assert.NotNull(frame);
        Assert.Equal(160, frame!.PixelWidth);
        Assert.Equal(90, frame.PixelHeight);
    }

    public static IEnumerable<object[]> AudioCases => new[]
    {
        new object[] { "tone.ogg", "acodec=vorb,ab=128,channels=2,samplerate=44100", "ogg", true },
        new object[] { "tone.opus", "acodec=opus,ab=96,channels=2,samplerate=48000", "ogg", true },
        new object[] { "tone.m4a", "acodec=mp4a,ab=128,channels=2,samplerate=44100", "mp4", true },
        new object[] { "tone.wma", "acodec=wma2,ab=128,channels=2,samplerate=44100", "asf", false },
        new object[] { "tone.flac", "acodec=flac,channels=2,samplerate=44100", "raw", false },
    };

    [Theory]
    [MemberData(nameof(AudioCases))]
    public async Task Decodes_audio(string name, string transcode, string mux, bool checkDuration)
    {
        var file = _media.Make(name, transcode, mux);
        Assert.True(file is not null, $"Could not generate {name} with libVLC encoders");
        var details = await MediaInfoReader.ReadAsync(file!, MediaKind.Audio);
        _out.WriteLine($"{name}: {details.AudioCodec} {details.Duration} {details.SampleRate} Hz");
        Assert.NotNull(details.AudioCodec);
        if (checkDuration) Assert.InRange(details.Duration.TotalSeconds, 2.5, 3.6);
    }

    private static string MakeJunk(TempFolder tmp, string name)
    {
        var file = tmp.File(name);
        var junk = new byte[64 * 1024];
        new Random(7).NextBytes(junk);
        File.WriteAllBytes(file, junk);
        return file;
    }

    [Fact]
    public async Task Corrupt_video_info_does_not_throw()
    {
        using var tmp = new TempFolder();
        var file = MakeJunk(tmp, "broken.mov");
        for (int i = 0; i < 3; i++)
        {
            var details = await MediaInfoReader.ReadAsync(file, MediaKind.Video);
            Assert.False(details.HasVideo);
        }
        await Task.Delay(2000);
    }

    [Fact]
    public async Task Corrupt_video_thumbnail_returns_null()
    {
        using var tmp = new TempFolder();
        var frame = await VideoFrameGrabber.GrabAsync(MakeJunk(tmp, "broken.mov"), 160, CancellationToken.None);
        Assert.Null(frame);
        await Task.Delay(3500);
    }
}
