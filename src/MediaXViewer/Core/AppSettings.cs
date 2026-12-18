using System.Text.Json;
using System.Text.Json.Serialization;
using MediaXViewer.Conversion;

namespace MediaXViewer.Core;

public enum ThemeMode
{
    System = 0,
    Light,
    Dark,
}

public enum ZoomBehavior
{
    /// <summary>Shrink large images to fit, never enlarge small ones.</summary>
    ShrinkToFit = 0,
    /// <summary>Always fit the window (enlarging small images).</summary>
    FitToWindow,
    /// <summary>Show at 100 % (1 image pixel = 1 screen pixel).</summary>
    OriginalSize,
}

/// <summary>Last-used choices of the viewer's Convert window. Defaults equal the Telegram preset.</summary>
public sealed class ConvertSettings
{
    public OutputFormat Format { get; set; } = OutputFormat.Jpeg;
    public int? MaxLongSide { get; set; } = 2560;
    public int Quality { get; set; } = 85;
    public bool RemoveLocation { get; set; } = true;
    public string? OutputFolder { get; set; }
    public bool AllPhotos { get; set; }

    public ConvertOptions ToOptions() => new(Format, MaxLongSide, Quality, RemoveLocation, OutputFolder);
}

public sealed class AppSettings
{
    public ConvertSettings Convert { get; set; } = new();

    public ThemeMode Theme { get; set; } = ThemeMode.System;
    public ZoomBehavior DefaultZoom { get; set; } = ZoomBehavior.ShrinkToFit;
    public bool RememberWindow { get; set; } = true;
    public bool AutoplayVideo { get; set; } = true;
    public bool AutoplayAudio { get; set; } = true;
    public bool ShowThumbnails { get; set; } = true;
    public bool ShowInfoPanel { get; set; }
    public bool WrapNavigation { get; set; } = true;
    public bool ReuseWindow { get; set; } = true;
    public bool LoopVideo { get; set; }
    public NavigationFilter NavigationFilter { get; set; } = NavigationFilter.AllMedia;
    public SortMode SortMode { get; set; } = SortMode.Name;
    public bool SortDescending { get; set; }
    public int Volume { get; set; } = 80;
    public bool Muted { get; set; }

    public double WindowLeft { get; set; } = double.NaN;
    public double WindowTop { get; set; } = double.NaN;
    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 800;
    public bool WindowMaximized { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public static string FilePath => Path.Combine(AppPaths.DataFolder, "settings.json");

    public static AppSettings Load() => Load(FilePath);

    public static AppSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                settings.Convert ??= new(); // "Convert": null in a hand-edited file
                return settings;
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Settings could not be read, defaults used: " + ex.Message);
        }
        return new AppSettings();
    }

    public void Save() => Save(FilePath);

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Warn("Settings could not be saved: " + ex.Message);
        }
    }
}
