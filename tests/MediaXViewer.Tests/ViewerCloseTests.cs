using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;
using ImageMagick;
using MediaXViewer.Conversion;

namespace MediaXViewer.Tests;

/// <summary>
/// Closing the viewer while its Convert window is still writing must never end the job mid-write.
/// Runs real WPF windows (off-screen) on an STA thread with the app's resources loaded.
/// </summary>
public class ViewerCloseTests
{
    [Fact]
    public void Closing_the_viewer_asks_and_waits_for_the_running_conversion()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { ClosingScenario(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(3)), "The scenario did not finish within 3 minutes");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void ClosingScenario()
    {
        Environment.SetEnvironmentVariable(ExplorerReveal.DisableVariable, "1");
        if (Application.Current is null)
        {
            // The app's resources (styles, brushes) without its startup logic.
            // "pack://application:,,,/" must resolve to MediaXViewer.exe, not the test host.
            // (WPF may already have cached the test host as the resource assembly, so set the field directly.)
            typeof(Application).GetField("_resourceAssembly", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .SetValue(null, typeof(App).Assembly);
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
        }

        using var tmp = new TempFolder();
        var first = ConversionTests.MakePhoto(tmp, "p00.jpg", 4000, 3000);
        var files = new List<string> { first };
        for (int i = 1; i < 40; i++)
        {
            var copy = tmp.File($"p{i:00}.jpg");
            File.Copy(first, copy);
            files.Add(copy);
        }

        var owner = new Window
        {
            Width = 200, Height = 100, Left = -20000, Top = -20000,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false,
        };
        int asked = 0;
        bool answer = false;
        var guard = new ConvertCloseGuard(owner, () => { asked++; return answer; });
        owner.Closing += (_, e) => guard.AllowClose(e);
        bool ownerClosed = false;
        bool progressClosed = false;
        bool runningWhenOwnerClosed = true;
        owner.Show();

        var progress = new ConvertProgressWindow(files, ConvertOptions.Telegram) { Owner = owner };
        progress.WindowStartupLocation = WindowStartupLocation.Manual;
        progress.Left = -20000;
        progress.Top = -20000;
        progress.ShowActivated = false;
        progress.Closed += (_, _) => progressClosed = true;
        owner.Closed += (_, _) =>
        {
            ownerClosed = true;
            runningWhenOwnerClosed = progress.IsRunning || !progressClosed;
        };
        progress.Show();
        Pump(() => progress.IsRunning, 30_000);

        // "No": the viewer stays open and the conversion keeps going.
        owner.Close();
        Pump(() => false, 200);
        Assert.False(ownerClosed, "The viewer closed although the user chose No");
        Assert.Equal(1, asked);
        Assert.True(progress.IsRunning, "The conversion stopped although the user chose No");

        // "Yes": the job is stopped after the current file, then the viewer closes.
        answer = true;
        owner.Close();
        Assert.Equal(2, asked);
        Assert.False(ownerClosed, "The viewer closed before the conversion had stopped");
        Pump(() => ownerClosed, 120_000);
        Assert.False(runningWhenOwnerClosed, "The viewer closed while the conversion was still running");
        Assert.True(progressClosed);

        // Every file that was written is complete; nothing half-written is left behind.
        var outputs = Directory.GetFiles(Path.Combine(tmp.PathName, ConvertOptions.DefaultFolderName));
        Assert.True(outputs.Length < files.Count, $"All {files.Count} files were converted; the job was not stopped");
        foreach (var output in outputs)
        {
            Assert.Equal(".jpg", Path.GetExtension(output));
            using var image = new MagickImage(File.ReadAllBytes(output));
            Assert.Equal(2560u, image.Width);
        }
    }

    /// <summary>Runs the dispatcher until <paramref name="done"/> is true (or for <paramref name="ms"/> if it never is).</summary>
    private static void Pump(Func<bool> done, int ms)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            if (clock.ElapsedMilliseconds > ms)
            {
                if (ms <= 1000) return; // a plain wait
                throw new TimeoutException($"Condition not met within {ms} ms");
            }
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(10);
        }
    }
}
