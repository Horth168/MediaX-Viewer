using System.Windows;
using System.Windows.Threading;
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
            MessageBox.Show(MainWindow ?? new Window(), "Something went wrong:\n\n" + e.Exception.Message +
                "\n\nMediaX Viewer will keep running. Details were written to the log file.",
                "MediaX Viewer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception)
        {
            // Ignore.
        }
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
