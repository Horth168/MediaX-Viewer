using System.Globalization;
using System.Windows;
using MediaXViewer.Core;
using MediaXViewer.Services;
using Microsoft.Win32;

namespace MediaXViewer.Conversion;

/// <summary>Options dialog for converting from inside the viewer. On Convert it writes the choices back to <see cref="ConvertSettings"/>.</summary>
public partial class ConvertWindow : Window
{
    public const int MinCustomSide = 320;
    public const int MaxCustomSide = 16384;

    private readonly ConvertSettings _settings;
    private string? _folder;

    /// <param name="folderPhotoCount">Number of photos in the current folder list (for the "all photos" choice).</param>
    public ConvertWindow(ConvertSettings settings, int folderPhotoCount)
    {
        _settings = settings;
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);

        FormatJpg.IsChecked = settings.Format == OutputFormat.Jpeg;
        FormatPng.IsChecked = settings.Format == OutputFormat.Png;
        SizeTelegram.IsChecked = settings.MaxLongSide == 2560;
        SizeFull.IsChecked = settings.MaxLongSide is null;
        SizeCustom.IsChecked = settings.MaxLongSide is { } m && m != 2560;
        if (settings.MaxLongSide is { } side) CustomSide.Text = side.ToString(CultureInfo.InvariantCulture);
        QualitySlider.Value = Math.Clamp(settings.Quality, 50, 100);
        RemoveLocation.IsChecked = settings.RemoveLocation;
        _folder = settings.OutputFolder;
        ShowFolder();

        ScopeAll.Content = $"All photos in this folder ({folderPhotoCount})";
        ScopeAll.IsEnabled = folderPhotoCount > 1;
        ScopeAll.IsChecked = settings.AllPhotos && folderPhotoCount > 1;
        ScopeThis.IsChecked = !ScopeAll.IsChecked;
        UpdateEnabled();
    }

    /// <summary>True when the user chose "All photos in this folder".</summary>
    public bool AllPhotos => ScopeAll.IsChecked == true;

    public ConvertOptions Options => _settings.ToOptions();

    private void Format_Changed(object sender, RoutedEventArgs e) => UpdateEnabled();

    private void Size_Changed(object sender, RoutedEventArgs e) => UpdateEnabled();

    private void UpdateEnabled()
    {
        if (QualityRow is null || CustomPanel is null) return; // still initializing
        QualityRow.IsEnabled = FormatJpg.IsChecked == true;
        QualityRow.Opacity = QualityRow.IsEnabled ? 1 : 0.45;
        CustomPanel.Visibility = SizeCustom.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowFolder()
    {
        FolderText.Text = _folder ?? "Next to the photos (Converted)";
        FolderText.ToolTip = _folder;
        ResetFolder.Visibility = _folder is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Save converted photos to", InitialDirectory = _folder };
        if (dlg.ShowDialog(this) == true) { _folder = dlg.FolderName; ShowFolder(); }
    }

    private void ResetFolder_Click(object sender, RoutedEventArgs e)
    {
        _folder = null;
        ShowFolder();
    }

    private void Convert_Click(object sender, RoutedEventArgs e)
    {
        int? maxSide = SizeFull.IsChecked == true ? null : 2560;
        if (SizeCustom.IsChecked == true)
        {
            if (!int.TryParse(CustomSide.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var v)
                || v < MinCustomSide || v > MaxCustomSide)
            {
                ErrorText.Text = $"Enter a size between {MinCustomSide} and {MaxCustomSide} pixels.";
                ErrorText.Visibility = Visibility.Visible;
                CustomSide.Focus();
                return;
            }
            maxSide = v;
        }

        _settings.Format = FormatPng.IsChecked == true ? OutputFormat.Png : OutputFormat.Jpeg;
        _settings.MaxLongSide = maxSide;
        _settings.Quality = (int)QualitySlider.Value;
        _settings.RemoveLocation = RemoveLocation.IsChecked == true;
        _settings.OutputFolder = _folder;
        _settings.AllPhotos = AllPhotos;
        DialogResult = true;
    }
}

