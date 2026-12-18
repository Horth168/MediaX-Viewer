using System.Diagnostics;
using System.Windows;
using MediaXViewer.Core;
using MediaXViewer.Imaging;
using MediaXViewer.Media;
using MediaXViewer.Services;

namespace MediaXViewer;

public partial class SettingsWindow : Window
{
    public const string RepositoryUrl = "https://github.com/Horth168/MediaX-Viewer";

    private readonly AppSettings _settings;
    private readonly Action _clearCache;
    private bool _loaded;

    public SettingsWindow(AppSettings settings, Action clearCache)
    {
        _settings = settings;
        _clearCache = clearCache;
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);

        ThemeSystem.IsChecked = settings.Theme == ThemeMode.System;
        ThemeLight.IsChecked = settings.Theme == ThemeMode.Light;
        ThemeDark.IsChecked = settings.Theme == ThemeMode.Dark;
        ZoomShrink.IsChecked = settings.DefaultZoom == ZoomBehavior.ShrinkToFit;
        ZoomFit.IsChecked = settings.DefaultZoom == ZoomBehavior.FitToWindow;
        ZoomOriginal.IsChecked = settings.DefaultZoom == ZoomBehavior.OriginalSize;
        AutoplayVideo.IsChecked = settings.AutoplayVideo;
        AutoplayAudio.IsChecked = settings.AutoplayAudio;
        ShowThumbnails.IsChecked = settings.ShowThumbnails;
        WrapNavigation.IsChecked = settings.WrapNavigation;
        NavAll.IsChecked = settings.NavigationFilter == NavigationFilter.AllMedia;
        NavSame.IsChecked = settings.NavigationFilter == NavigationFilter.SameKind;
        ReuseWindow.IsChecked = settings.ReuseWindow;
        RememberWindow.IsChecked = settings.RememberWindow;

        ImageFormatsText.Text = Join(MediaFormats.ImageExtensions);
        VideoFormatsText.Text = Join(MediaFormats.VideoExtensions);
        AudioFormatsText.Text = Join(MediaFormats.AudioExtensions);
        VersionText.Text = "Version " + AppPaths.Version;
        CachePathText.Text = ThumbnailService.CacheFolder;
        UpdateRegistrationStatus();
        UpdateCacheSize();
        _ = ShowEngineVersionsAsync();
        _loaded = true;
    }

    private static string Join(IEnumerable<string> exts) => string.Join("  ", exts.Select(e => e.TrimStart('.').ToUpperInvariant()));

    private async Task ShowEngineVersionsAsync()
    {
        var magick = "ImageMagick " + ImageMagick.MagickNET.Version;
        var heif = ImageMagick.MagickNET.SupportedFormats.Any(f => f.Format == ImageMagick.MagickFormat.Heic && f.SupportsReading) ? "HEIC ✓" : "HEIC ✗";
        EngineText.Text = $"Engines: {magick} ({heif})";
        try
        {
            var lib = await VlcEngine.GetAsync();
            EngineText.Text = $"Engines: {magick} ({heif}) · libVLC {lib.Version}";
        }
        catch (Exception ex)
        {
            EngineText.Text = $"Engines: {magick} ({heif}) · libVLC failed to load: {ex.Message}";
        }
    }

    private void UpdateRegistrationStatus()
    {
        var machine = WindowsIntegration.IsRegisteredForMachine();
        var user = WindowsIntegration.IsRegisteredForUser();
        RegistrationText.Text = machine || user
            ? "✓ MediaX Viewer is registered with Windows" + (machine ? " (all users)." : " (your account).")
            : "MediaX Viewer is not registered with Windows. Install it with MediaXViewer-Setup.exe, or register this copy for your account.";
        RegisterButton.Visibility = machine || user ? Visibility.Collapsed : Visibility.Visible;
        UnregisterButton.Visibility = user && !IsInstalledCopy() ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>True when running from the installer's location (its uninstaller manages registration).</summary>
    private static bool IsInstalledCopy() => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    private void UpdateCacheSize()
    {
        Task.Run(ThumbnailService.CacheSizeBytes).ContinueWith(t =>
            Dispatcher.BeginInvoke(() => CacheSizeText.Text = "Using " + Format.FileSize(t.Result)));
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        _settings.Theme = ThemeDark.IsChecked == true ? ThemeMode.Dark : ThemeLight.IsChecked == true ? ThemeMode.Light : ThemeMode.System;
        ThemeManager.Apply(_settings.Theme);
    }

    private void ClearCache_Click(object sender, RoutedEventArgs e)
    {
        _clearCache();
        UpdateCacheSize();
    }

    private void DefaultApps_Click(object sender, RoutedEventArgs e) => WindowsIntegration.OpenDefaultAppsSettings();

    private void Register_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            WindowsIntegration.RegisterForCurrentUser();
            UpdateRegistrationStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Registration failed: " + ex.Message, "MediaX Viewer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Unregister_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            WindowsIntegration.UnregisterForCurrentUser();
            UpdateRegistrationStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not remove registration: " + ex.Message, "MediaX Viewer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn("Could not open " + url + ": " + ex.Message); }
    }

    private void ProjectPage_Click(object sender, RoutedEventArgs e) => OpenUrl(RepositoryUrl);
    private void ReportBug_Click(object sender, RoutedEventArgs e) => OpenUrl(RepositoryUrl + "/issues/new");

    private void Licenses_Click(object sender, RoutedEventArgs e)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.md");
        if (File.Exists(file)) Process.Start(new ProcessStartInfo("notepad.exe", $"\"{file}\"") { UseShellExecute = true });
        else OpenUrl(RepositoryUrl + "/blob/main/THIRD-PARTY-NOTICES.md");
    }

    private void Logs_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(AppPaths.LogFolder);
        OpenUrl(AppPaths.LogFolder);
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
        _settings.DefaultZoom = ZoomFit.IsChecked == true ? ZoomBehavior.FitToWindow : ZoomOriginal.IsChecked == true ? ZoomBehavior.OriginalSize : ZoomBehavior.ShrinkToFit;
        _settings.AutoplayVideo = AutoplayVideo.IsChecked == true;
        _settings.AutoplayAudio = AutoplayAudio.IsChecked == true;
        _settings.ShowThumbnails = ShowThumbnails.IsChecked == true;
        _settings.WrapNavigation = WrapNavigation.IsChecked == true;
        _settings.NavigationFilter = NavSame.IsChecked == true ? NavigationFilter.SameKind : NavigationFilter.AllMedia;
        _settings.ReuseWindow = ReuseWindow.IsChecked == true;
        _settings.RememberWindow = RememberWindow.IsChecked == true;
        _settings.Save();
        Close();
    }
}
