using System.ComponentModel;
using System.Windows;

namespace MediaXViewer.Conversion;

/// <summary>
/// Keeps a viewer window open while one of its Convert progress windows is still writing files.
/// WPF closes owned windows (and, for the main window, the whole app) without honouring their Cancel,
/// so the owner itself must wait: ask, stop the job after the current file, then close.
/// </summary>
internal sealed class ConvertCloseGuard(Window owner, Func<bool> confirmStop)
{
    public const string Question = "A conversion is still running. Stop it and close?";

    private bool _stopping;

    /// <summary>
    /// Call first in the owner's Closing handler. Returns false (with <c>e.Cancel</c> set) while a conversion
    /// runs; after the user agrees, the owner is closed again by itself once every job has stopped.
    /// </summary>
    public bool AllowClose(CancelEventArgs e)
    {
        if (Running().Count == 0) return true;

        e.Cancel = true;
        if (_stopping || !confirmStop()) return false;

        // The job may have ended while the question was shown.
        var running = Running();
        if (running.Count == 0)
        {
            e.Cancel = false;
            return true;
        }

        _stopping = true;
        var pending = running.Count;
        foreach (var window in running)
        {
            window.Closed += (_, _) =>
            {
                if (--pending > 0) return;
                _stopping = false;
                owner.Dispatcher.BeginInvoke(owner.Close);
            };
            // Closing a running progress window stops it after the current file and closes it when done.
            window.Close();
        }
        return false;
    }

    private List<ConvertProgressWindow> Running() =>
        owner.OwnedWindows.OfType<ConvertProgressWindow>().Where(w => w.IsRunning).ToList();
}
