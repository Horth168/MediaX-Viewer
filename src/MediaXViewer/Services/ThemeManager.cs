using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using MediaXViewer.Core;
using Microsoft.Win32;

namespace MediaXViewer.Services;

/// <summary>Applies the light / dark palette and keeps the Windows title bar in sync.</summary>
public static class ThemeManager
{
    private static ResourceDictionary? _current;
    private static ThemeMode _mode = ThemeMode.System;

    public static bool IsDark { get; private set; } = true;

    public static event EventHandler? ThemeChanged;

    public static void Initialize(ThemeMode mode)
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General && _mode == ThemeMode.System)
            {
                Application.Current?.Dispatcher.BeginInvoke(() => Apply(_mode));
            }
        };
        Apply(mode);
    }

    public static void Apply(ThemeMode mode)
    {
        _mode = mode;
        IsDark = mode switch
        {
            ThemeMode.Dark => true,
            ThemeMode.Light => false,
            _ => SystemUsesDarkTheme(),
        };

        var dict = new ResourceDictionary
        {
            Source = new Uri(IsDark ? "pack://application:,,,/Themes/Dark.xaml" : "pack://application:,,,/Themes/Light.xaml"),
        };
        var merged = Application.Current.Resources.MergedDictionaries;
        if (_current is not null) merged.Remove(_current);
        // Also drop the palette merged statically in App.xaml.
        foreach (var old in merged.Where(d => d.Source is not null &&
                     (d.Source.OriginalString.EndsWith("Dark.xaml", StringComparison.OrdinalIgnoreCase) ||
                      d.Source.OriginalString.EndsWith("Light.xaml", StringComparison.OrdinalIgnoreCase))).ToList())
        {
            merged.Remove(old);
        }
        merged.Insert(0, dict);
        _current = dict;

        foreach (Window w in Application.Current.Windows) ApplyTitleBar(w);
        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    public static bool SystemUsesDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v ? v == 0 : false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void ApplyTitleBar(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        int dark = IsDark ? 1 : 0;
        try
        {
            // DWMWA_USE_IMMERSIVE_DARK_MODE: 20 on Windows 10 20H1+ / Windows 11, 19 on older builds.
            if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
            }
        }
        catch (Exception)
        {
            // Not available — cosmetic only.
        }
    }
}
