namespace MediaXViewer.Core;

public enum MediaKind
{
    Unknown = 0,
    Image,
    Video,
    Audio,
}

/// <summary>Central list of the file formats MediaX Viewer supports.</summary>
public static class MediaFormats
{
    public static readonly IReadOnlyList<string> ImageExtensions = new[]
    {
        ".heic", ".heif", ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".tiff", ".tif", ".ico", ".avif",
    };

    public static readonly IReadOnlyList<string> VideoExtensions = new[]
    {
        ".mov", ".mp4", ".mkv", ".avi", ".wmv", ".m4v", ".webm", ".mpeg", ".mpg", ".3gp",
    };

    public static readonly IReadOnlyList<string> AudioExtensions = new[]
    {
        ".mp3", ".wav", ".flac", ".aac", ".m4a", ".ogg", ".wma", ".opus", ".aiff", ".aif",
    };

    private static readonly Dictionary<string, MediaKind> Map = BuildMap();

    private static Dictionary<string, MediaKind> BuildMap()
    {
        var map = new Dictionary<string, MediaKind>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in ImageExtensions) map[e] = MediaKind.Image;
        foreach (var e in VideoExtensions) map[e] = MediaKind.Video;
        foreach (var e in AudioExtensions) map[e] = MediaKind.Audio;
        return map;
    }

    public static IEnumerable<string> AllExtensions => Map.Keys;

    public static MediaKind GetKind(string? path)
    {
        if (string.IsNullOrEmpty(path)) return MediaKind.Unknown;
        var ext = Path.GetExtension(path);
        return ext.Length > 0 && Map.TryGetValue(ext, out var kind) ? kind : MediaKind.Unknown;
    }

    public static bool IsSupported(string? path) => GetKind(path) != MediaKind.Unknown;

    /// <summary>Formats decoded through ImageMagick (libheif / libwebp / libaom) instead of WIC.</summary>
    public static bool UsesMagickDecoder(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".heic" or ".heif" or ".avif" or ".webp" or ".gif";
    }

    public static string Describe(string path)
    {
        var ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        return GetKind(path) switch
        {
            MediaKind.Image => ext switch
            {
                "HEIC" or "HEIF" => "HEIF image (High Efficiency Image File)",
                "JPG" or "JPEG" => "JPEG image",
                "TIF" or "TIFF" => "TIFF image",
                "ICO" => "Windows icon",
                _ => ext + " image",
            },
            MediaKind.Video => ext switch
            {
                "MOV" => "QuickTime video (MOV)",
                "M4V" or "MP4" => "MPEG-4 video (" + ext + ")",
                "MKV" => "Matroska video (MKV)",
                _ => ext + " video",
            },
            MediaKind.Audio => ext + " audio",
            _ => ext + " file",
        };
    }
}
