using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace MediaXViewer.Core;

/// <summary>A media file in the current browsing list.</summary>
public sealed class MediaItem : INotifyPropertyChanged
{
    private ImageSource? _thumbnail;
    private bool _thumbnailRequested;
    private bool _thumbnailFailed;

    public MediaItem(string path)
    {
        Path = System.IO.Path.GetFullPath(path);
        Name = System.IO.Path.GetFileName(Path);
        Extension = System.IO.Path.GetExtension(Path).ToLowerInvariant();
        Kind = MediaFormats.GetKind(Path);
        Refresh();
    }

    public string Path { get; }
    public string Name { get; }
    public string Extension { get; }
    public MediaKind Kind { get; }
    public long Size { get; private set; }
    public DateTime Modified { get; private set; }
    public DateTime Created { get; private set; }

    public bool IsImage => Kind == MediaKind.Image;
    public bool IsVideo => Kind == MediaKind.Video;
    public bool IsAudio => Kind == MediaKind.Audio;

    /// <summary>Glyph shown while no thumbnail is available (Segoe Fluent/MDL2 icons).</summary>
    public string KindGlyph => Kind switch
    {
        MediaKind.Image => "\uEB9F",
        MediaKind.Video => "\uE714",
        MediaKind.Audio => "\uE8D6",
        _ => "\uE7C3",
    };

    public string ExtensionLabel => Extension.TrimStart('.').ToUpperInvariant();

    /// <summary>
    /// Thumbnail, loaded lazily: the first time the UI binds to it (only realised, visible items in the
    /// virtualised strip do so) a background request is queued.
    /// </summary>
    public ImageSource? Thumbnail
    {
        get
        {
            if (_thumbnail is null && !_thumbnailRequested && ThumbnailRequested is not null)
            {
                _thumbnailRequested = true;
                ThumbnailRequested.Invoke(this);
            }
            return _thumbnail;
        }
    }

    public bool ThumbnailFailed
    {
        get => _thumbnailFailed;
        private set { _thumbnailFailed = value; OnPropertyChanged(); }
    }

    internal static Action<MediaItem>? ThumbnailRequested { get; set; }

    internal void SetThumbnail(ImageSource? thumb)
    {
        if (thumb is null)
        {
            ThumbnailFailed = true;
            return;
        }
        _thumbnail = thumb;
        OnPropertyChanged(nameof(Thumbnail));
    }

    internal void ResetThumbnail()
    {
        _thumbnail = null;
        _thumbnailRequested = false;
        _thumbnailFailed = false;
        OnPropertyChanged(nameof(Thumbnail));
        OnPropertyChanged(nameof(ThumbnailFailed));
    }

    public void Refresh()
    {
        try
        {
            var info = new FileInfo(Path);
            if (info.Exists)
            {
                Size = info.Length;
                Modified = info.LastWriteTime;
                Created = info.CreationTime;
            }
        }
        catch (Exception)
        {
            // File may have been removed or be inaccessible; handled when opened.
        }
    }

    public override string ToString() => Name;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
