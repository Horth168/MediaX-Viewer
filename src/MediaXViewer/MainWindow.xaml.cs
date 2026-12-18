using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LibVLCSharp.Shared;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;
using MediaXViewer.Conversion;
using MediaXViewer.Core;
using MediaXViewer.Imaging;
using MediaXViewer.Media;
using MediaXViewer.Services;
using Microsoft.Win32;

namespace MediaXViewer;

public partial class MainWindow : Window
{
    private static readonly float[] Speeds = { 0.25f, 0.5f, 0.75f, 1f, 1.25f, 1.5f, 1.75f, 2f };

    private readonly AppSettings _settings;
    private readonly ConvertCloseGuard _convertGuard;
    private readonly ThumbnailService _thumbnails;
    private readonly ObservableCollection<MediaItem> _items = new();
    private readonly ObservableCollection<InfoEntry> _fileInfo = new();
    private readonly ObservableCollection<InfoEntry> _details = new();
    private readonly DecodeCache _decodeCache = new();
    private readonly DispatcherTimer _positionTimer;
    private readonly DispatcherTimer _seekTimer;
    private readonly DispatcherTimer _idleTimer;
    private readonly DispatcherTimer _loadingTimer;

    private MediaItem? _current;
    private OpenRequest? _lastRequest;
    private DateTime _lastOpenTime = DateTime.MinValue;
    private CancellationTokenSource? _loadCts;
    private int _loadVersion;

    private LibVLC? _libVlc;
    private MediaPlayer? _player;
    private LibVLCSharp.Shared.Media? _media;
    private bool _updatingTimeline;
    private bool _timelineDragging;
    private double? _pendingSeek;
    private float _speed = 1f;
    private bool _mediaEnded;

    private bool _isFullscreen;
    private WindowState _stateBeforeFullscreen;
    private Point _lastMouse;
    private DateTime _lastActivity = DateTime.Now;

    public MainWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        _thumbnails = new ThumbnailService(Dispatcher);
        ThumbList.ItemsSource = _items;
        FileInfoList.ItemsSource = _fileInfo;
        DetailsList.ItemsSource = _details;

        _positionTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        _positionTimer.Tick += (_, _) => UpdatePosition();
        _seekTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _seekTimer.Tick += (_, _) => ApplyPendingSeek();
        _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _idleTimer.Tick += (_, _) => CheckIdle();
        _loadingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _loadingTimer.Tick += (_, _) => { _loadingTimer.Stop(); LoadingView.Visibility = Visibility.Visible; };

        ImageView.ZoomChanged += (_, _) => UpdateZoomText();
        VideoSurface.VideoDoubleClicked += (_, _) => ToggleFullscreen();
        VideoSurface.VideoClicked += (_, _) => { if (_current?.IsVideo == true && !_isFullscreen) TogglePlayPause(); };
        VideoSurface.VideoMouseMoved += (_, _) => NoteActivity();
        VideoSurface.VideoWheel += (_, delta) => ChangeVolume(delta > 0 ? 5 : -5);

        ApplySettingsToUi();
        RestoreWindowPlacement();

        PreviewKeyDown += OnPreviewKeyDown;
        Drop += OnDrop;
        DragOver += OnDragOver;
        _convertGuard = new ConvertCloseGuard(this, () => MessageBox.Show(this, ConvertCloseGuard.Question, "MediaX Viewer",
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        Closing += OnClosing;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        ViewerArea.MouseMove += (_, _) => { NoteActivity(); ShowEdgeButtons(); };
        MouseMove += (_, e) =>
        {
            var p = e.GetPosition(this);
            if ((p - _lastMouse).Length > 2) NoteActivity();
            _lastMouse = p;
        };
        _idleTimer.Start();
    }

    // ================================================================ opening

    /// <summary>Opens files / folders (command line, Explorer, drag and drop, second instance).</summary>
    public void OpenPaths(IReadOnlyList<string> paths, bool fromSecondInstance = false)
    {
        var request = OpenRequest.FromArguments(paths);
        if (request.IsEmpty)
        {
            if (request.Missing.Count > 0)
                ShowNotice("File not found: " + Path.GetFileName(request.Missing[0]));
            else if (request.Unsupported.Count > 0)
                ShowNotice("Unsupported file type: " + Path.GetExtension(request.Unsupported[0]));
            if (fromSecondInstance) ActivateWindow();
            return;
        }

        // File Explorer starts one process per selected file; merge launches that arrive together
        // into a single selection instead of replacing it.
        var now = DateTime.UtcNow;
        if (fromSecondInstance && _lastRequest is not null && (now - _lastOpenTime).TotalSeconds < 2.5)
        {
            request = OpenRequest.Merge(_lastRequest, request) ?? request;
        }

        _lastRequest = request;
        _lastOpenTime = now;
        LoadRequest(request, request.StartFile);
        ActivateWindow();
    }

    private void LoadRequest(OpenRequest request, string? startFile)
    {
        _thumbnails.CancelPending();
        var items = request.BuildItems(_settings.SortMode, _settings.SortDescending);
        _items.Clear();
        foreach (var i in items) _items.Add(i);
        ApplyChromeVisibility();

        var start = startFile is null ? 0 : Math.Max(0, IndexOf(startFile));
        if (_items.Count == 0)
        {
            StopMedia();
            ShowEmptyFolder(request.Folder);
            return;
        }
        ShowIndex(start);
    }

    private int IndexOf(string path)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Path, path, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    private void ActivateWindow()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        // Bring to front even when another app has focus (Explorer launch).
        Topmost = true;
        Topmost = false;
        Focus();
    }

    // ================================================================ navigation

    private int CurrentIndex => _current is null ? -1 : _items.IndexOf(_current);

    private void Navigate(int delta)
    {
        if (_items.Count == 0) return;
        var idx = CurrentIndex;
        var count = _items.Count;
        for (int step = 1; step <= count; step++)
        {
            var next = idx + delta * step;
            if (_settings.WrapNavigation) next = ((next % count) + count) % count;
            else if (next < 0 || next >= count) return;
            if (next == idx) return;
            var candidate = _items[next];
            if (_settings.NavigationFilter == NavigationFilter.SameKind && _current is not null && candidate.Kind != _current.Kind)
                continue;
            ShowIndex(next);
            return;
        }
    }

    private void ShowIndex(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        var item = _items[index];
        _current = item;

        if (!ReferenceEquals(ThumbList.SelectedItem, item))
        {
            _suppressSelection = true;
            ThumbList.SelectedItem = item;
            _suppressSelection = false;
        }
        ThumbList.ScrollIntoView(item);
        _ = LoadCurrentAsync(item);
    }

    private bool _suppressSelection;

    private void ThumbList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        if (ThumbList.SelectedItem is MediaItem item && !ReferenceEquals(item, _current))
        {
            ShowIndex(_items.IndexOf(item));
        }
    }

    private void ThumbList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // Vertical wheel scrolls the horizontal strip.
        if (FindScrollViewer(ThumbList) is { } sv)
        {
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta * 0.8);
            e.Handled = true;
        }
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer sv) return sv;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var r = FindScrollViewer(VisualTreeHelper.GetChild(root, i));
            if (r is not null) return r;
        }
        return null;
    }

    // ================================================================ loading

    private async Task LoadCurrentAsync(MediaItem item)
    {
        _loadCts?.Cancel();
        var cts = new CancellationTokenSource();
        _loadCts = cts;
        var version = ++_loadVersion;

        item.Refresh();
        UpdateHeader(item);
        FillFileInfo(item, null, null);
        ErrorView.Visibility = Visibility.Collapsed;
        EmptyView.Visibility = Visibility.Collapsed;
        _loadingTimer.Stop();
        _loadingTimer.Start();

        if (!File.Exists(item.Path))
        {
            StopMedia();
            ShowError("File not found", "The file was moved, renamed or deleted:\n" + item.Path);
            return;
        }

        try
        {
            switch (item.Kind)
            {
                case MediaKind.Image:
                    StopMedia();
                    await ShowImageAsync(item, version, cts.Token);
                    break;
                case MediaKind.Video:
                case MediaKind.Audio:
                    ImageView.Clear();
                    await ShowMediaAsync(item, version, cts.Token);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            // A newer file was selected.
        }
        catch (MediaDecodeException ex)
        {
            if (version == _loadVersion) ShowError("Can't open this image", ex.Message);
        }
        catch (Exception ex)
        {
            Log.Error("Failed to open " + item.Path, ex);
            if (version == _loadVersion) ShowError("Can't open this file", ex.Message);
        }
        finally
        {
            if (version == _loadVersion)
            {
                _loadingTimer.Stop();
                LoadingView.Visibility = Visibility.Collapsed;
            }
        }
    }

    private async Task ShowImageAsync(MediaItem item, int version, CancellationToken ct)
    {
        SetMode(MediaKind.Image);
        var decoded = _decodeCache.TryGet(item);
        if (decoded is null)
        {
            decoded = await Task.Run(() => ImageLoader.Load(item.Path, ct), ct);
            _decodeCache.Add(item, decoded);
        }
        if (version != _loadVersion) return;

        ImageView.SetImage(decoded, _settings.DefaultZoom);
        FillFileInfo(item, decoded, null);
        UpdateHeader(item, decoded);

        // EXIF in the background.
        var exif = await Task.Run(() => MetadataReader.ReadExif(item.Path), ct);
        if (version != _loadVersion) return;
        _details.Clear();
        foreach (var e in exif) _details.Add(e);
        DetailsHeader.Text = exif.Count > 0 ? "Camera" : "";
        DetailsHeader.Visibility = exif.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        PrefetchNeighbours(version);
    }

    private void PrefetchNeighbours(int version)
    {
        var idx = CurrentIndex;
        foreach (var d in new[] { 1, -1 })
        {
            if (_items.Count < 2) return;
            var n = ((idx + d) % _items.Count + _items.Count) % _items.Count;
            var neighbour = _items[n];
            if (!neighbour.IsImage || _decodeCache.Contains(neighbour)) continue;
            Task.Run(() =>
            {
                if (version != _loadVersion) return;
                try
                {
                    var img = ImageLoader.Load(neighbour.Path);
                    Dispatcher.BeginInvoke(() => _decodeCache.Add(neighbour, img));
                }
                catch (Exception)
                {
                    // Errors are reported when the user actually opens it.
                }
            });
        }
    }

    private async Task ShowMediaAsync(MediaItem item, int version, CancellationToken ct)
    {
        var isVideo = item.IsVideo;
        SetMode(item.Kind);

        _libVlc ??= await VlcEngine.GetAsync();
        if (version != _loadVersion) return;
        EnsurePlayer();

        var media = new LibVLCSharp.Shared.Media(_libVlc, item.Path, FromType.FromPath);
        bool autoplay = isVideo ? _settings.AutoplayVideo : _settings.AutoplayAudio;
        if (!autoplay) media.AddOption(":start-paused");
        if (_settings.LoopVideo) media.AddOption(":input-repeat=65535");

        var old = _media;
        _media = media;
        _mediaEnded = false;
        _player!.Media = media;
        VlcEngine.DisposeLater(old, 3000);
        _player.Play();
        _player.SetRate(_speed);
        _positionTimer.Start();
        UpdatePlayButton();

        // Details in parallel with playback start.
        var details = await MediaInfoReader.ReadAsync(item.Path, item.Kind, ct);
        if (version != _loadVersion) return;
        FillFileInfo(item, null, details);
        _details.Clear();
        foreach (var e in details.Entries) _details.Add(e);
        DetailsHeader.Text = isVideo ? "Video" : "Audio";
        DetailsHeader.Visibility = Visibility.Visible;
        UpdateHeader(item, null, details);

        if (!isVideo)
        {
            AlbumArt.Source = details.Artwork;
            AudioPlaceholder.Visibility = details.Artwork is null ? Visibility.Visible : Visibility.Collapsed;
            AudioTitle.Text = details.Title ?? Path.GetFileNameWithoutExtension(item.Path);
            AudioArtist.Text = details.Artist ?? "";
            AudioAlbum.Text = string.Join(" · ", new[] { details.Album, details.Year }.Where(s => !string.IsNullOrEmpty(s)));
        }
        if (details.Duration > TimeSpan.Zero) DurationText.Text = Format.Duration(details.Duration);
    }

    private void EnsurePlayer()
    {
        if (_player is not null) return;
        _player = new MediaPlayer(_libVlc!)
        {
            EnableHardwareDecoding = true,
            EnableMouseInput = false,
            EnableKeyInput = false,
        };
        if (VideoSurface.Handle == IntPtr.Zero)
        {
            VideoSurface.Visibility = Visibility.Visible;
            VideoSurface.UpdateLayout();
        }
        _player.Hwnd = VideoSurface.Handle;
        _player.EndReached += (_, _) => Dispatcher.BeginInvoke(OnMediaEnded);
        _player.EncounteredError += (_, _) => Dispatcher.BeginInvoke(OnMediaError);
        _player.Playing += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            ApplyVolume();
            UpdatePlayButton();
        });
        _player.Paused += (_, _) => Dispatcher.BeginInvoke(UpdatePlayButton);
        _player.Stopped += (_, _) => Dispatcher.BeginInvoke(UpdatePlayButton);
    }

    private void OnMediaEnded()
    {
        _mediaEnded = true;
        UpdatePlayButton();
        Timeline.Value = Timeline.Maximum;
        if (_current?.IsAudio == true && _settings.AutoplayAudio && !_settings.LoopVideo)
        {
            // Continue with the next track in the list.
            var idx = CurrentIndex;
            for (int i = idx + 1; i < _items.Count; i++)
            {
                if (_items[i].IsAudio) { ShowIndex(i); return; }
            }
        }
    }

    private void OnMediaError()
    {
        if (_current is null) return;
        var ext = _current.ExtensionLabel;
        ShowError("Can't play this file",
            $"This {ext} file could not be decoded. It may be damaged, incomplete, DRM-protected or use a codec that is not supported.\n\n" +
            "MediaX Viewer includes decoders for H.264, HEVC/H.265, VP8/VP9, AV1, MPEG-2/4, WMV, AAC, MP3, FLAC, Opus, Vorbis, WMA and PCM.");
        StopMedia(keepMode: true);
    }

    private void StopMedia(bool keepMode = false)
    {
        _positionTimer.Stop();
        if (_player is not null && (_player.IsPlaying || _player.State is VLCState.Paused or VLCState.Opening or VLCState.Buffering or VLCState.Ended))
        {
            _player.Stop();
        }
        VlcEngine.DisposeLater(_media, 3000);
        _media = null;
        if (!keepMode)
        {
            VideoSurface.Visibility = Visibility.Hidden;
            MediaBar.Visibility = Visibility.Collapsed;
            AudioView.Visibility = Visibility.Collapsed;
        }
        else
        {
            VideoSurface.Visibility = Visibility.Hidden;
        }
    }

    private void SetMode(MediaKind kind)
    {
        ImageView.Visibility = kind == MediaKind.Image ? Visibility.Visible : Visibility.Collapsed;
        ImageTools.Visibility = kind == MediaKind.Image ? Visibility.Visible : Visibility.Collapsed;
        VideoSurface.Visibility = kind == MediaKind.Video ? Visibility.Visible : Visibility.Hidden;
        AudioView.Visibility = kind == MediaKind.Audio ? Visibility.Visible : Visibility.Collapsed;
        MediaBar.Visibility = kind is MediaKind.Video or MediaKind.Audio ? Visibility.Visible : Visibility.Collapsed;
        MediaFullscreenButton.Visibility = kind == MediaKind.Video ? Visibility.Visible : Visibility.Collapsed;
        EdgePrev.Visibility = EdgeNext.Visibility = kind == MediaKind.Image && _items.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (kind != MediaKind.Audio)
        {
            AlbumArt.Source = null;
        }
        if (kind is MediaKind.Video or MediaKind.Audio)
        {
            _updatingTimeline = true;
            Timeline.Value = 0;
            Timeline.Maximum = 1;
            _updatingTimeline = false;
            TimeText.Text = "0:00";
            DurationText.Text = "0:00";
        }
        _details.Clear();
        DetailsHeader.Visibility = Visibility.Collapsed;
    }

    private void ShowError(string title, string message)
    {
        _loadingTimer.Stop();
        LoadingView.Visibility = Visibility.Collapsed;
        ImageView.Clear();
        ImageView.Visibility = Visibility.Collapsed;
        ImageTools.Visibility = Visibility.Collapsed;
        AudioView.Visibility = Visibility.Collapsed;
        VideoSurface.Visibility = Visibility.Hidden;
        MediaBar.Visibility = Visibility.Collapsed;
        ErrorTitle.Text = title;
        ErrorMessage.Text = message;
        ErrorView.Visibility = Visibility.Visible;
    }

    private void ShowEmptyFolder(string? folder)
    {
        _current = null;
        ImageView.Clear();
        ImageView.Visibility = Visibility.Collapsed;
        ImageTools.Visibility = Visibility.Collapsed;
        FileNameText.Text = folder is null ? "MediaX Viewer" : Path.GetFileName(folder.TrimEnd('\\'));
        SubtitleText.Text = "No supported photos, videos or music in this folder";
        Title = "MediaX Viewer";
        _fileInfo.Clear();
        _details.Clear();
        ShowError("Nothing to show", "This folder has no supported photo, video or audio files.");
    }

    // ================================================================ header / info

    private void UpdateHeader(MediaItem item, DecodedImage? image = null, MediaDetails? details = null)
    {
        FileNameText.Text = item.Name;
        Title = item.Name + " — MediaX Viewer";
        var parts = new List<string> { $"{CurrentIndex + 1} of {_items.Count}" };
        if (image is not null) parts.Add($"{image.OriginalWidth} × {image.OriginalHeight}");
        if (details is { HasVideo: true }) parts.Add($"{details.Width} × {details.Height}");
        if (details is not null && details.Duration > TimeSpan.Zero) parts.Add(Format.Duration(details.Duration));
        parts.Add(item.ExtensionLabel);
        parts.Add(Format.FileSize(item.Size));
        SubtitleText.Text = string.Join("   ·   ", parts);
    }

    private void FillFileInfo(MediaItem item, DecodedImage? image, MediaDetails? details)
    {
        _fileInfo.Clear();
        _fileInfo.Add(new InfoEntry("Name", item.Name));
        _fileInfo.Add(new InfoEntry("Type", MediaFormats.Describe(item.Path)));
        if (image is not null)
        {
            _fileInfo.Add(new InfoEntry("Dimensions", $"{image.OriginalWidth} × {image.OriginalHeight}{Format.Megapixels(image.OriginalWidth, image.OriginalHeight)}"));
            if (image.IsAnimated) _fileInfo.Add(new InfoEntry("Frames", image.Frames.Count.ToString(CultureInfo.CurrentCulture)));
            _fileInfo.Add(new InfoEntry("Decoder", image.Decoder + (image.IsDownscaled ? " (displayed downscaled)" : "")));
        }
        _fileInfo.Add(new InfoEntry("Size", $"{Format.FileSize(item.Size)} ({item.Size:N0} bytes)"));
        _fileInfo.Add(new InfoEntry("Modified", item.Modified.ToString("f", CultureInfo.CurrentCulture)));
        _fileInfo.Add(new InfoEntry("Folder", Path.GetDirectoryName(item.Path) ?? ""));
    }

    private void ShowInExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_current.Path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn("Explorer failed: " + ex.Message);
        }
    }

    // ================================================================ playback UI

    private void UpdatePosition()
    {
        if (_player is null || _media is null || _mediaEnded) return;
        var length = _player.Length;
        var time = _player.Time;
        if (length > 0)
        {
            _updatingTimeline = true;
            Timeline.Maximum = length;
            if (!_timelineDragging && _pendingSeek is null) Timeline.Value = Math.Clamp(time, 0, length);
            _updatingTimeline = false;
            DurationText.Text = Format.Duration(TimeSpan.FromMilliseconds(length));
        }
        if (!_timelineDragging && _pendingSeek is null && time >= 0)
        {
            TimeText.Text = Format.Duration(TimeSpan.FromMilliseconds(time));
        }
    }

    private void UpdatePlayButton()
    {
        var playing = _player?.IsPlaying == true;
        PlayPauseButton.Content = playing ? "\uE769" : "\uE768";
    }

    private void TogglePlayPause()
    {
        if (_player is null || _media is null) return;
        if (_mediaEnded || _player.State == VLCState.Ended)
        {
            _mediaEnded = false;
            _player.Stop();
            _player.Play();
        }
        else if (_player.IsPlaying)
        {
            _player.SetPause(true);
        }
        else
        {
            _player.SetPause(false);
            if (_player.State is VLCState.Stopped or VLCState.NothingSpecial) _player.Play();
        }
        _positionTimer.Start();
    }

    private void SeekBy(int seconds)
    {
        if (_player is null || _media is null || !_player.IsSeekable) return;
        var t = Math.Clamp(_player.Time + seconds * 1000L, 0, Math.Max(0, _player.Length - 250));
        _player.Time = t;
        ShowNotice((seconds > 0 ? "+" : "−") + Math.Abs(seconds) + " s");
    }

    private void Timeline_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingTimeline || _player is null) return;
        _pendingSeek = e.NewValue;
        TimeText.Text = Format.Duration(TimeSpan.FromMilliseconds(e.NewValue));
        if (!_seekTimer.IsEnabled) _seekTimer.Start();
    }

    private void Timeline_DragStarted(object sender, DragStartedEventArgs e) => _timelineDragging = true;

    private void Timeline_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        _timelineDragging = false;
        ApplyPendingSeek();
    }

    private void ApplyPendingSeek()
    {
        _seekTimer.Stop();
        if (_pendingSeek is not { } target || _player is null) return;
        _pendingSeek = null;
        if (_mediaEnded)
        {
            _mediaEnded = false;
            _player.Stop();
            _player.Play();
        }
        if (_player.IsSeekable) _player.Time = (long)target;
    }

    private void Volume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _settings.Volume = (int)Math.Round(e.NewValue);
        if (_settings.Volume > 0 && _settings.Muted) _settings.Muted = false;
        ApplyVolume();
    }

    private void ChangeVolume(int delta)
    {
        VolumeSlider.Value = Math.Clamp(VolumeSlider.Value + delta, 0, 100);
        ShowNotice("Volume " + (int)VolumeSlider.Value + "%");
    }

    private void ApplyVolume()
    {
        VolumeText.Text = _settings.Volume.ToString(CultureInfo.CurrentCulture);
        MuteButton.Content = _settings.Muted || _settings.Volume == 0 ? "\uE74F" : _settings.Volume < 34 ? "\uE993" : _settings.Volume < 67 ? "\uE994" : "\uE767";
        if (_player is null) return;
        _player.Volume = _settings.Volume;
        _player.Mute = _settings.Muted;
    }

    private void Mute_Click(object sender, RoutedEventArgs e) => ToggleMute();

    private void ToggleMute()
    {
        _settings.Muted = !_settings.Muted;
        ApplyVolume();
        ShowNotice(_settings.Muted ? "Muted" : "Sound on");
    }

    private void Speed_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = SpeedButton, Placement = PlacementMode.Top };
        foreach (var s in Speeds)
        {
            var item = new MenuItem { Header = s.ToString("0.##", CultureInfo.CurrentCulture) + "×", IsCheckable = true, IsChecked = Math.Abs(s - _speed) < 0.01 };
            var speed = s;
            item.Click += (_, _) => SetSpeed(speed);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void SetSpeed(float speed)
    {
        _speed = speed;
        _player?.SetRate(speed);
        SpeedButton.Content = speed.ToString("0.##", CultureInfo.CurrentCulture) + "×";
        ShowNotice("Speed " + SpeedButton.Content);
    }

    private void Loop_Click(object sender, RoutedEventArgs e)
    {
        _settings.LoopVideo = LoopToggle.IsChecked == true;
        ShowNotice(_settings.LoopVideo ? "Repeat on (applies when a file is opened)" : "Repeat off");
        if (_current is { } item && (item.IsVideo || item.IsAudio) && _player is not null)
        {
            // Re-open at the same position so the option takes effect immediately.
            var pos = _player.Time;
            _ = ShowMediaAsync(item, _loadVersion, CancellationToken.None).ContinueWith(_ =>
                Dispatcher.BeginInvoke(() => { if (_player is not null && pos > 0) _player.Time = pos; }));
        }
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e) => TogglePlayPause();
    private void Back10_Click(object sender, RoutedEventArgs e) => SeekBy(-10);
    private void Fwd10_Click(object sender, RoutedEventArgs e) => SeekBy(10);

    // ================================================================ image tools

    private void UpdateZoomText()
    {
        var pct = (int)Math.Round(ImageView.Zoom * 100);
        ZoomText.Content = pct + "%";
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) { ImageView.ZoomBy(1.25); ShowNotice(ZoomText.Content + ""); }
    private void ZoomOut_Click(object sender, RoutedEventArgs e) { ImageView.ZoomBy(1 / 1.25); ShowNotice(ZoomText.Content + ""); }
    private void Fit_Click(object sender, RoutedEventArgs e) => ImageView.Fit();
    private void ActualSize_Click(object sender, RoutedEventArgs e) => ImageView.ActualSize();
    private void ZoomText_Click(object sender, RoutedEventArgs e) => ImageView.Fit();
    private void RotateLeft_Click(object sender, RoutedEventArgs e) => ImageView.Rotate(-90);
    private void RotateRight_Click(object sender, RoutedEventArgs e) => ImageView.Rotate(90);

    private void Convert_Click(object sender, RoutedEventArgs e)
    {
        // Photos only: the button lives in the image tools, and the shortcut is ignored for video/audio.
        if (_current is not { IsImage: true } current) return;
        var photos = _items.Where(i => i.IsImage).Select(i => i.Path).ToList();
        var dlg = new ConvertWindow(_settings.Convert, photos.Count) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        _settings.Save(); // remember the last-used choices
        var files = dlg.AllPhotos ? photos : new List<string> { current.Path };
        new ConvertProgressWindow(files, dlg.Options) { Owner = this }.Show();
    }

    // ================================================================ commands

    private void Prev_Click(object sender, RoutedEventArgs e) => Navigate(-1);
    private void Next_Click(object sender, RoutedEventArgs e) => Navigate(1);

    private void OpenFiles_Click(object sender, RoutedEventArgs e)
    {
        var patterns = string.Join(";", MediaFormats.AllExtensions.Select(x => "*" + x));
        var dlg = new OpenFileDialog
        {
            Title = "Open photos, videos or music",
            Multiselect = true,
            Filter = $"All supported media|{patterns}|Images|{string.Join(";", MediaFormats.ImageExtensions.Select(x => "*" + x))}|" +
                     $"Videos|{string.Join(";", MediaFormats.VideoExtensions.Select(x => "*" + x))}|" +
                     $"Audio|{string.Join(";", MediaFormats.AudioExtensions.Select(x => "*" + x))}|All files|*.*",
        };
        if (_current is not null) dlg.InitialDirectory = Path.GetDirectoryName(_current.Path);
        if (dlg.ShowDialog(this) == true) OpenPaths(dlg.FileNames);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose a folder to browse" };
        if (_current is not null) dlg.InitialDirectory = Path.GetDirectoryName(_current.Path);
        if (dlg.ShowDialog(this) == true) OpenPaths(new[] { dlg.FolderName });
    }

    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = SortButton, Placement = PlacementMode.Bottom };
        void Add(string header, SortMode mode)
        {
            var mi = new MenuItem { Header = header, IsCheckable = true, IsChecked = _settings.SortMode == mode };
            mi.Click += (_, _) => { _settings.SortMode = mode; Resort(); };
            menu.Items.Add(mi);
        }
        Add("Name", SortMode.Name);
        Add("Date modified", SortMode.DateModified);
        Add("Type", SortMode.Type);
        Add("Size", SortMode.Size);
        menu.Items.Add(new Separator());
        var asc = new MenuItem { Header = "Ascending", IsCheckable = true, IsChecked = !_settings.SortDescending };
        asc.Click += (_, _) => { _settings.SortDescending = false; Resort(); };
        var desc = new MenuItem { Header = "Descending", IsCheckable = true, IsChecked = _settings.SortDescending };
        desc.Click += (_, _) => { _settings.SortDescending = true; Resort(); };
        menu.Items.Add(asc);
        menu.Items.Add(desc);
        menu.IsOpen = true;
    }

    private void Resort()
    {
        var current = _current;
        var sorted = FolderScanner.Sort(_items, _settings.SortMode, _settings.SortDescending);
        _suppressSelection = true;
        _items.Clear();
        foreach (var i in sorted) _items.Add(i);
        _suppressSelection = false;
        if (current is not null)
        {
            ThumbList.SelectedItem = current;
            ThumbList.ScrollIntoView(current);
            UpdateHeader(current, ImageView.Image);
        }
        _settings.Save();
    }

    private void ThumbsToggle_Click(object sender, RoutedEventArgs e)
    {
        _settings.ShowThumbnails = ThumbsToggle.IsChecked == true;
        ApplyChromeVisibility();
    }

    private void InfoToggle_Click(object sender, RoutedEventArgs e)
    {
        _settings.ShowInfoPanel = InfoToggle.IsChecked == true;
        ApplyChromeVisibility();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsWindow(_settings, () => _thumbnails.ClearCache(_items)) { Owner = this };
        dlg.ShowDialog();
        ApplySettingsToUi();
        _settings.Save();
    }

    private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    public void ApplySettingsToUi()
    {
        ThumbsToggle.IsChecked = _settings.ShowThumbnails;
        InfoToggle.IsChecked = _settings.ShowInfoPanel;
        LoopToggle.IsChecked = _settings.LoopVideo;
        VolumeSlider.Value = _settings.Volume;
        ApplyVolume();
        ApplyChromeVisibility();
    }

    private void ApplyChromeVisibility()
    {
        ThumbStrip.Visibility = _settings.ShowThumbnails && !_isFullscreen && _items.Count > 0
            ? Visibility.Visible : Visibility.Collapsed;
        InfoPanel.Visibility = _settings.ShowInfoPanel && !_isFullscreen ? Visibility.Visible : Visibility.Collapsed;
        TopBar.Visibility = _isFullscreen ? Visibility.Collapsed : Visibility.Visible;
    }

    // ================================================================ fullscreen & idle

    private void ToggleFullscreen()
    {
        if (!_isFullscreen)
        {
            _stateBeforeFullscreen = WindowState;
            _isFullscreen = true;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
            WindowState = WindowState.Maximized;
            FullscreenButton.Content = MediaFullscreenButton.Content = "\uE73F";
        }
        else
        {
            _isFullscreen = false;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            WindowState = _stateBeforeFullscreen;
            FullscreenButton.Content = MediaFullscreenButton.Content = "\uE740";
            if (_current is not null && (_current.IsVideo || _current.IsAudio)) MediaBar.Visibility = Visibility.Visible;
        }
        ApplyChromeVisibility();
        NoteActivity();
    }

    private void NoteActivity()
    {
        _lastActivity = DateTime.Now;
        if (_isFullscreen && _current is not null && (_current.IsVideo || _current.IsAudio) && MediaBar.Visibility != Visibility.Visible)
        {
            MediaBar.Visibility = Visibility.Visible;
        }
    }

    private void CheckIdle()
    {
        // GetCursorPos polling also covers mouse movement over the native video window.
        if (NativeMethods.GetCursorPos(out var pt))
        {
            var p = new Point(pt.X, pt.Y);
            if ((p - _lastScreenMouse).Length > 2) NoteActivity();
            _lastScreenMouse = p;
        }
        var idle = DateTime.Now - _lastActivity > TimeSpan.FromSeconds(2.5);
        if (_isFullscreen && idle && _current?.IsVideo == true && _player?.IsPlaying == true && !MediaBar.IsMouseOver)
        {
            MediaBar.Visibility = Visibility.Collapsed;
        }
        if (idle && EdgePrev.Opacity > 0 && !EdgePrev.IsMouseOver && !EdgeNext.IsMouseOver)
        {
            EdgePrev.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(250)));
            EdgeNext.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(250)));
        }
    }

    private Point _lastScreenMouse;

    private void ShowEdgeButtons()
    {
        if (EdgePrev.Visibility != Visibility.Visible) return;
        if (EdgePrev.Opacity < 0.9)
        {
            EdgePrev.BeginAnimation(OpacityProperty, new DoubleAnimation(0.9, TimeSpan.FromMilliseconds(150)));
            EdgeNext.BeginAnimation(OpacityProperty, new DoubleAnimation(0.9, TimeSpan.FromMilliseconds(150)));
        }
    }

    private void ShowNotice(string text)
    {
        ToastText.Text = text;
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1400))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1800))));
        Toast.BeginAnimation(OpacityProperty, anim);
    }

    // ================================================================ keyboard

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var media = _current is { } c && (c.IsVideo || c.IsAudio);
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        switch (key)
        {
            case Key.O when ctrl && shift: OpenFolder_Click(this, e); break;
            case Key.O when ctrl: OpenFiles_Click(this, e); break;
            case Key.OemComma when ctrl: Settings_Click(this, e); break;
            case Key.Left when ctrl && media: SeekBy(-10); break;
            case Key.Right when ctrl && media: SeekBy(10); break;
            case Key.Left: case Key.PageUp: Navigate(-1); break;
            case Key.Right: case Key.PageDown: Navigate(1); break;
            case Key.Home: if (_items.Count > 0) ShowIndex(0); break;
            case Key.End: if (_items.Count > 0) ShowIndex(_items.Count - 1); break;
            case Key.Space when media: case Key.K when media: case Key.MediaPlayPause: TogglePlayPause(); break;
            case Key.Space: Navigate(1); break;
            case Key.J when media: SeekBy(-10); break;
            case Key.L when media && !ctrl: SeekBy(10); break;
            case Key.L when ctrl: ImageView.Rotate(-90); break;
            case Key.R when ctrl && shift: ImageView.Rotate(-90); break;
            case Key.R when ctrl: ImageView.Rotate(90); break;
            case Key.E when ctrl && !shift: Convert_Click(this, e); break;
            case Key.Up when media: ChangeVolume(5); break;
            case Key.Down when media: ChangeVolume(-5); break;
            case Key.M when media: ToggleMute(); break;
            case Key.F11: case Key.F when !ctrl: ToggleFullscreen(); break;
            case Key.Enter when Keyboard.Modifiers.HasFlag(ModifierKeys.Alt): ToggleFullscreen(); break;
            case Key.Escape when _isFullscreen: ToggleFullscreen(); break;
            case Key.OemPlus: case Key.Add: ImageView.ZoomBy(1.25); break;
            case Key.OemMinus: case Key.Subtract: ImageView.ZoomBy(1 / 1.25); break;
            case Key.D0: case Key.NumPad0: ImageView.Fit(); break;
            case Key.D1: case Key.NumPad1: ImageView.ActualSize(); break;
            case Key.I: InfoToggle.IsChecked = !(InfoToggle.IsChecked == true); InfoToggle_Click(this, e); break;
            case Key.T: ThumbsToggle.IsChecked = !(ThumbsToggle.IsChecked == true); ThumbsToggle_Click(this, e); break;
            case Key.MediaNextTrack: Navigate(1); break;
            case Key.MediaPreviousTrack: Navigate(-1); break;
            default: return;
        }
        e.Handled = true;
    }

    // ================================================================ drag & drop

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            OpenPaths(files);
        }
    }

    // ================================================================ window placement

    private void RestoreWindowPlacement()
    {
        if (!_settings.RememberWindow) return;
        Width = Math.Max(MinWidth, _settings.WindowWidth);
        Height = Math.Max(MinHeight, _settings.WindowHeight);
        if (!double.IsNaN(_settings.WindowLeft) && !double.IsNaN(_settings.WindowTop))
        {
            // Only restore a position that is still on a connected screen.
            var r = new Rect(_settings.WindowLeft, _settings.WindowTop, Width, Height);
            var vs = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            if (vs.IntersectsWith(new Rect(r.Left + 40, r.Top + 10, 100, 40)))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = r.Left;
                Top = r.Top;
            }
            else
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        if (_settings.WindowMaximized) WindowState = WindowState.Maximized;
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // A conversion started here must finish its current file before the app may exit.
        if (!_convertGuard.AllowClose(e)) return;

        if (_settings.RememberWindow)
        {
            var bounds = _isFullscreen ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (!bounds.IsEmpty && bounds.Width > 0)
            {
                _settings.WindowLeft = bounds.Left;
                _settings.WindowTop = bounds.Top;
                _settings.WindowWidth = bounds.Width;
                _settings.WindowHeight = bounds.Height;
            }
            _settings.WindowMaximized = WindowState == WindowState.Maximized && !_isFullscreen;
        }
        _settings.Save();

        _positionTimer.Stop();
        _idleTimer.Stop();
        _loadCts?.Cancel();
        _thumbnails.Dispose();
        try
        {
            var player = _player;
            var media = _media;
            _player = null;
            _media = null;
            if (player is not null)
            {
                player.Stop();
                player.Dispose();
            }
            media?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn("Error releasing player: " + ex.Message);
        }
    }
}

/// <summary>Keeps the current image and its neighbours decoded for instant next/previous.</summary>
internal sealed class DecodeCache
{
    private const long MaxBytes = 600L * 1024 * 1024;
    private readonly LinkedList<(MediaItem Item, DateTime Modified, DecodedImage Image)> _entries = new();

    public DecodedImage? TryGet(MediaItem item)
    {
        for (var node = _entries.First; node is not null; node = node.Next)
        {
            if (ReferenceEquals(node.Value.Item, item) || string.Equals(node.Value.Item.Path, item.Path, StringComparison.OrdinalIgnoreCase))
            {
                if (node.Value.Modified != item.Modified)
                {
                    _entries.Remove(node);
                    return null;
                }
                _entries.Remove(node);
                _entries.AddFirst(node);
                return node.Value.Image;
            }
        }
        return null;
    }

    public bool Contains(MediaItem item) => _entries.Any(e => string.Equals(e.Item.Path, item.Path, StringComparison.OrdinalIgnoreCase));

    public void Add(MediaItem item, DecodedImage image)
    {
        if (Contains(item)) return;
        _entries.AddFirst((item, item.Modified, image));
        long total = _entries.Sum(e => e.Image.EstimatedBytes);
        while (_entries.Count > 4 || (total > MaxBytes && _entries.Count > 1))
        {
            total -= _entries.Last!.Value.Image.EstimatedBytes;
            _entries.RemoveLast();
        }
    }
}

internal static class NativeMethods
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT pt);
}
