using System.Windows;
using System.Windows.Threading;
using MediaXViewer.Conversion;
using MediaXViewer.Core;
using MediaXViewer.Media;
using MediaXViewer.Services;

namespace MediaXViewer;

public partial class App : Application
{
    private SingleInstance? _instance;
    private MainWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error("Unhandled exception", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        var args = e.Args.Where(a => !string.IsNullOrWhiteSpace(a)).ToArray();

        if (args.Contains("--version"))
        {
            Console.WriteLine(AppPaths.Version);
            Shutdown();
            return;
        }

        if (args.Contains("--generate-plugin-cache"))
        {
            // Build step: writes libvlc\win-x64\plugins\plugins.dat so libVLC starts quickly
            // instead of scanning ~300 plugin DLLs the first time a video is opened.
            var code = VlcEngine.GeneratePluginCache() ? 0 : 1;
            Shutdown(code);
            return;
        }

        // Convert requests: never load the viewer, the single-instance pipe or MainWindow.
        if (args.Any(a => a.Equals("-Embedding", StringComparison.OrdinalIgnoreCase) ||
                          a.Equals("/Embedding", StringComparison.OrdinalIgnoreCase)))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            ServeConvertVerb();
            return;
        }

        var convertAt = Array.FindIndex(args, a => a.Equals("--convert", StringComparison.OrdinalIgnoreCase));
        if (convertAt >= 0)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            ShowConvertProgress(args.Skip(convertAt + 1).ToList());
            return;
        }

        var settings = AppSettings.Load();

        if (settings.ReuseWindow)
        {
            _instance = new SingleInstance();
            if (!_instance.TryBecomePrimary())
            {
                // Another MediaX Viewer window is running: hand the files over and exit.
                if (_instance.TrySendToPrimary(args))
                {
                    AllowForegroundForPrimary();
                    _instance.Dispose();
                    _instance = null;
                    Shutdown();
                    return;
                }
                _instance.Dispose();
                _instance = null;
            }
        }

        // Start loading libVLC's plugins while the window appears.
        VlcEngine.Warmup();
        Task.Run(() =>
        {
            WindowsIntegration.RemoveStaleUserRegistration();
            WindowsIntegration.RefreshOwnFileIcons();
        });

        ThemeManager.Initialize(settings.Theme);
        _window = new MainWindow(settings);
        MainWindow = _window;
        _window.Show();

        _instance?.StartListening(received =>
            Dispatcher.BeginInvoke(() => _window?.OpenPaths(received, fromSecondInstance: true)));

        if (args.Length > 0)
        {
            _window.OpenPaths(args);
        }
        Log.Info($"Started v{AppPaths.Version} with {args.Length} argument(s)");
    }

    /// <summary>
    /// Started by COM (<c>MediaXViewer.exe -Embedding</c>) for the "Convert to JPG" verb: serve the DropTarget
    /// once, then convert the whole Explorer selection in this one process.
    /// </summary>
    private async void ServeConvertVerb()
    {
        try
        {
            Log.Info($"Started v{AppPaths.Version} as Convert DropTarget server");
            var dropped = await ConvertDropTarget.ServeOnceAsync();
            if (dropped is null)
            {
                Shutdown(1);
                return;
            }
            // In a mixed selection, files of other types are left alone (not counted as skipped).
            // An empty drop (no PC paths, e.g. phone / MTP) still shows "Copy the photos to your PC first".
            var files = dropped.Count == 0 ? dropped : dropped.Where(ConvertJob.IsVerbType).ToList();
            if (dropped.Count > 0 && files.Count == 0)
            {
                Log.Info("Convert Drop had no HEIC/HEIF/AVIF/WebP files; nothing to do");
                Shutdown(0);
                return;
            }
            ShowConvertProgress(files);
        }
        catch (Exception ex)
        {
            Log.Error("Convert DropTarget server failed", ex);
            Shutdown(1);
        }
    }

    private void ShowConvertProgress(IReadOnlyList<string> files)
    {
        try
        {
            // Settings are only read for the theme here; the viewer's own startup is skipped.
            ThemeManager.Initialize(AppSettings.Load().Theme);
            var window = new ConvertProgressWindow(files, ConvertOptions.Telegram);
            window.Closed += (_, _) => Shutdown(0);
            MainWindow = window;
            window.Show();
            window.Activate();
            Log.Info($"Converting {files.Count} file(s) from the right-click action");
        }
        catch (Exception ex)
        {
            Log.Error("Convert window failed", ex);
            Shutdown(1);
        }
    }

    private static void AllowForegroundForPrimary()
    {
        // Let the primary instance bring its window to the front.
        try { NativeMethodsApp.AllowSetForegroundWindow(-1); } catch (Exception) { }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("UI exception", e.Exception);
        // Keep the viewer alive: a single bad file must not take the whole app down.
        e.Handled = true;
        try
        {
            var text = "Something went wrong:\n\n" + e.Exception.Message +
                "\n\nMediaX Viewer will keep running. Details were written to the log file.";
            // No placeholder owner window: it would count in Windows and keep a convert process alive.
            if (MainWindow is { IsVisible: true } owner)
                MessageBox.Show(owner, text, "MediaX Viewer", MessageBoxButton.OK, MessageBoxImage.Warning);
            else
                MessageBox.Show(text, "MediaX Viewer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception)
        {
            // Ignore.
        }
        // A convert-only process (-Embedding / --convert) whose window is gone must not linger.
        if (ShutdownMode == ShutdownMode.OnExplicitShutdown && Windows.Count == 0) Shutdown(1);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }
}

internal static class NativeMethodsApp
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    public static extern bool AllowSetForegroundWindow(int processId);
}
