using System.Globalization;
using System.Windows.Media.Imaging;
using LibVLCSharp.Shared;
using MediaXViewer.Core;
using MediaXViewer.Imaging;

namespace MediaXViewer.Media;

public sealed class MediaDetails
{
    public TimeSpan Duration { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public double FrameRate { get; set; }
    public string? VideoCodec { get; set; }
    public string? AudioCodec { get; set; }
    public int AudioChannels { get; set; }
    public int SampleRate { get; set; }
    public int BitrateKbps { get; set; }
    public string? Title { get; set; }
    public string? Artist { get; set; }
    public string? Album { get; set; }
    public string? Genre { get; set; }
    public string? Year { get; set; }
    public string? Track { get; set; }
    public BitmapSource? Artwork { get; set; }
    internal string? TagVideoCodec { get; set; }
    internal string? TagAudioCodec { get; set; }
    public bool HasVideo => Width > 0 && Height > 0;
    public List<InfoEntry> Entries { get; } = new();
}

/// <summary>Reads duration, resolution, codecs and tags for video and audio files.</summary>
public static class MediaInfoReader
{
    private sealed class DeferredRelease(IDisposable target) : IDisposable
    {
        public void Dispose() => VlcEngine.DisposeLater(target);
    }

    public static async Task<MediaDetails> ReadAsync(string path, MediaKind kind, CancellationToken ct = default)
    {
        var details = new MediaDetails();

        // TagLib# — tags, artwork, and reliable audio properties.
        await Task.Run(() => ReadTags(path, details), ct).ConfigureAwait(false);

        // libVLC — the same engine that plays the file reports codecs as it will decode them.
        try
        {
            var lib = await VlcEngine.GetAsync().ConfigureAwait(false);
            var media = new LibVLCSharp.Shared.Media(lib, path, FromType.FromPath);
            using var release = new DeferredRelease(media);
            var status = await media.Parse(MediaParseOptions.ParseLocal, 5000, ct).ConfigureAwait(false);
            if (status == MediaParsedStatus.Done)
            {
                if (media.Duration > 0) details.Duration = TimeSpan.FromMilliseconds(media.Duration);
                foreach (var track in media.Tracks)
                {
                    if (track.TrackType == TrackType.Video && details.VideoCodec is null)
                    {
                        var v = track.Data.Video;
                        var w = (int)v.Width;
                        var h = (int)v.Height;
                        if (v.Orientation is VideoOrientation.LeftBottom or VideoOrientation.RightTop
                            or VideoOrientation.LeftTop or VideoOrientation.RightBottom)
                        {
                            (w, h) = (h, w);
                        }
                        if (w > 0) { details.Width = w; details.Height = h; }
                        if (v.FrameRateDen > 0) details.FrameRate = v.FrameRateNum / (double)v.FrameRateDen;
                        details.VideoCodec = DescribeCodec(media, TrackType.Video, track.Codec);
                    }
                    else if (track.TrackType == TrackType.Audio && details.AudioCodec is null)
                    {
                        details.AudioCodec = DescribeCodec(media, TrackType.Audio, track.Codec);
                        if (details.AudioChannels == 0) details.AudioChannels = (int)track.Data.Audio.Channels;
                        if (details.SampleRate == 0) details.SampleRate = (int)track.Data.Audio.Rate;
                    }
                }
                details.Title ??= NullIfEmpty(media.Meta(MetadataType.Title));
                details.Artist ??= NullIfEmpty(media.Meta(MetadataType.Artist));
                details.Album ??= NullIfEmpty(media.Meta(MetadataType.Album));
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Warn($"libVLC could not parse {path}: {ex.Message}");
        }

        // Some containers (MPEG-PS, AVI, raw streams) only expose tracks once playback starts;
        // fall back to TagLib's codec descriptions.
        details.VideoCodec ??= details.TagVideoCodec;
        details.AudioCodec ??= details.TagAudioCodec;

        BuildEntries(details, kind);
        return details;
    }

    private static string DescribeCodec(LibVLCSharp.Shared.Media media, TrackType type, uint codec)
    {
        var fourcc = VlcEngine.FourCC(codec);
        string? desc = null;
        try { desc = media.CodecDescription(type, codec); } catch (Exception) { }
        var friendly = fourcc.ToLowerInvariant() switch
        {
            "hevc" or "h265" or "hvc1" or "hev1" => "HEVC / H.265",
            "h264" or "avc1" => "H.264 / AVC",
            "mp4a" => "AAC",
            "mpga" or "mp3 " or "mp3" => "MP3",
            "av01" => "AV1",
            "vp90" or "vp9" => "VP9",
            "vp80" or "vp8" => "VP8",
            "opus" => "Opus",
            "vorb" => "Vorbis",
            "flac" => "FLAC",
            "a52 " or "a52" => "Dolby Digital (AC-3)",
            "eac3" => "Dolby Digital Plus (E-AC-3)",
            "apcn" or "apch" or "apcs" or "apco" or "ap4h" => "Apple ProRes",
            _ => null,
        };
        if (friendly is not null) return $"{friendly} ({fourcc})";
        if (!string.IsNullOrWhiteSpace(desc)) return $"{desc} ({fourcc})";
        return fourcc;
    }

    private static void ReadTags(string path, MediaDetails d)
    {
        try
        {
            using var file = TagLib.File.Create(path);
            var tag = file.Tag;
            d.Title = NullIfEmpty(tag.Title);
            d.Artist = NullIfEmpty(tag.JoinedPerformers) ?? NullIfEmpty(tag.JoinedAlbumArtists);
            d.Album = NullIfEmpty(tag.Album);
            d.Genre = NullIfEmpty(tag.JoinedGenres);
            if (tag.Year > 0) d.Year = tag.Year.ToString(CultureInfo.InvariantCulture);
            if (tag.Track > 0) d.Track = tag.TrackCount > 0 ? $"{tag.Track} / {tag.TrackCount}" : tag.Track.ToString(CultureInfo.InvariantCulture);

            var props = file.Properties;
            if (props is not null)
            {
                if (props.Duration > TimeSpan.Zero) d.Duration = props.Duration;
                d.AudioChannels = props.AudioChannels;
                d.SampleRate = props.AudioSampleRate;
                d.BitrateKbps = props.AudioBitrate;
                if (props.VideoWidth > 0) { d.Width = props.VideoWidth; d.Height = props.VideoHeight; }
                foreach (var codec in props.Codecs)
                {
                    if (codec is null || string.IsNullOrWhiteSpace(codec.Description)) continue;
                    if (codec.MediaTypes.HasFlag(TagLib.MediaTypes.Video)) d.TagVideoCodec ??= codec.Description.Trim();
                    else if (codec.MediaTypes.HasFlag(TagLib.MediaTypes.Audio)) d.TagAudioCodec ??= codec.Description.Trim();
                }
            }

            var pic = tag.Pictures?.FirstOrDefault(p => p.Type == TagLib.PictureType.FrontCover) ?? tag.Pictures?.FirstOrDefault();
            if (pic?.Data?.Data is { Length: > 0 } bytes)
            {
                d.Artwork = DecodeArtwork(bytes, 800);
            }
        }
        catch (Exception ex)
        {
            Log.Info($"TagLib could not read {path}: {ex.Message}");
        }
    }

    internal static BitmapSource? DecodeArtwork(byte[] bytes, int maxSize)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var probe = BitmapDecoder.Create(ms, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            var f = probe.Frames[0];
            ms.Position = 0;
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.StreamSource = ms;
            if (f.PixelWidth > maxSize || f.PixelHeight > maxSize)
            {
                if (f.PixelWidth >= f.PixelHeight) bi.DecodePixelWidth = maxSize; else bi.DecodePixelHeight = maxSize;
            }
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void BuildEntries(MediaDetails d, MediaKind kind)
    {
        var e = d.Entries;
        if (d.Duration > TimeSpan.Zero) e.Add(new InfoEntry("Duration", Format.Duration(d.Duration)));
        if (kind == MediaKind.Video || d.HasVideo)
        {
            if (d.HasVideo) e.Add(new InfoEntry("Resolution", $"{d.Width} × {d.Height}" + ResolutionLabel(d.Width, d.Height)));
            if (d.FrameRate > 0) e.Add(new InfoEntry("Frame rate", d.FrameRate.ToString("0.##", CultureInfo.CurrentCulture) + " fps"));
            if (d.VideoCodec is not null) e.Add(new InfoEntry("Video codec", d.VideoCodec));
        }
        if (d.AudioCodec is not null) e.Add(new InfoEntry("Audio codec", d.AudioCodec));
        if (d.AudioChannels > 0) e.Add(new InfoEntry("Channels", d.AudioChannels switch { 1 => "Mono", 2 => "Stereo", 6 => "5.1", 8 => "7.1", var c => c.ToString(CultureInfo.CurrentCulture) }));
        if (d.SampleRate > 0) e.Add(new InfoEntry("Sample rate", (d.SampleRate / 1000.0).ToString("0.#", CultureInfo.CurrentCulture) + " kHz"));
        if (d.BitrateKbps > 0 && kind == MediaKind.Audio) e.Add(new InfoEntry("Bitrate", d.BitrateKbps + " kbps"));
        if (d.Title is not null) e.Add(new InfoEntry("Title", d.Title));
        if (d.Artist is not null) e.Add(new InfoEntry("Artist", d.Artist));
        if (d.Album is not null) e.Add(new InfoEntry("Album", d.Album));
        if (d.Track is not null) e.Add(new InfoEntry("Track", d.Track));
        if (d.Year is not null) e.Add(new InfoEntry("Year", d.Year));
        if (d.Genre is not null) e.Add(new InfoEntry("Genre", d.Genre));
    }

    private static string ResolutionLabel(int w, int h)
    {
        var m = Math.Min(w, h);
        return m switch
        {
            >= 2160 => "  (4K)",
            >= 1440 => "  (1440p)",
            >= 1080 => "  (1080p)",
            >= 720 => "  (720p)",
            _ => "",
        };
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
