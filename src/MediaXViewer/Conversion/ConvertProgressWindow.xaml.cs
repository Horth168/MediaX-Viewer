using System.ComponentModel;
using System.Windows;
using MediaXViewer.Core;
using MediaXViewer.Services;

namespace MediaXViewer.Conversion;

/// <summary>Small progress window for the right-click "Convert to JPG" action. Never touches a viewer window.</summary>
public partial class ConvertProgressWindow : Window
{
    private readonly IReadOnlyList<string> _files;
    private readonly ConvertOptions _options;
    private readonly CancellationTokenSource _cts = new();
    private ConvertSummary? _summary;
    private bool _running;
    private bool _closeWhenDone;
    private int _shownDone;

    /// <summary>True while files are being converted (a write may be in progress).</summary>
    public bool IsRunning => _running;

    public ConvertProgressWindow(IReadOnlyList<string> files, ConvertOptions options)
    {
        _files = files;
        _options = options;
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Loaded += async (_, _) => await RunAsync();
    }

    private async Task RunAsync()
    {
        if (_files.Count == 0)
        {
            ShowBlocked(ConvertJob.NotOnPcMessage);
            return;
        }

        _running = true;
        Heading.Text = $"Converting 0 of {_files.Count}…";
        var progress = new Progress<ConvertProgress>(OnProgress);
        ConvertSummary summary;
        try
        {
            // RunAsync's pre-check (File.Exists, CreateDirectory, write probe) runs synchronously: keep it off the UI thread.
            summary = await Task.Run(() => ConvertJob.RunAsync(_files, _options, progress, _cts.Token));
        }
        catch (Exception ex)
        {
            Log.Error("Conversion failed", ex);
            _running = false;
            if (_closeWhenDone)
            {
                Close();
                return;
            }
            ShowResult(new ConvertSummary([], false, "Something went wrong: " + ex.Message));
            return;
        }
        finally
        {
            _running = false;
        }
        _summary = summary;
        Log.Info($"Convert finished: {summary.Converted} converted, {summary.Skipped} skipped, {summary.Blocked} blocked, cancelled={summary.Cancelled}");

        if (_closeWhenDone || summary.Cancelled)
        {
            // Cancel keeps what is already done and simply ends.
            Close();
            return;
        }
        if (summary.Skipped == 0 && summary.BlockedMessage is null)
        {
            ExplorerReveal.ShowInFolders(summary.Outputs);
            Close();
            return;
        }
        ShowResult(summary);
    }

    private void OnProgress(ConvertProgress p)
    {
        if (p.Done <= _shownDone) return;
        _shownDone = p.Done;
        Heading.Text = $"Converting {p.Done} of {p.Total}…";
        Bar.Maximum = Math.Max(1, p.Total);
        Bar.Value = p.Done;
        Detail.Text = Path.GetFileName(p.CurrentFile);
    }

    private void ShowBlocked(string message)
    {
        Heading.Text = message;
        Bar.Visibility = Visibility.Collapsed;
        Detail.Visibility = Visibility.Collapsed;
        ShowFinishedButtons(canOpen: false);
    }

    private void ShowResult(ConvertSummary summary)
    {
        if (summary.Converted == 0 && summary.Skipped == 0 && summary.BlockedMessage is not null)
        {
            ShowBlocked(summary.BlockedMessage);
            return;
        }

        Heading.Text = $"{summary.Converted} converted, {summary.Skipped} skipped";
        Bar.Maximum = 1;
        Bar.Value = 1;
        Detail.Text = summary.BlockedMessage ?? "";
        Detail.Visibility = summary.BlockedMessage is null ? Visibility.Collapsed : Visibility.Visible;

        var skipped = summary.Results.Where(r => !r.Ok)
            .Select(r => new SkippedItem(Path.GetFileName(r.Source), r.Error ?? ""))
            .ToList();
        SkippedList.ItemsSource = skipped;
        DetailsExpander.Visibility = skipped.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowFinishedButtons(canOpen: summary.Converted > 0);
    }

    private void ShowFinishedButtons(bool canOpen)
    {
        CancelButton.Visibility = Visibility.Collapsed;
        CloseButton.Visibility = Visibility.Visible;
        OpenFolderButton.Visibility = canOpen ? Visibility.Visible : Visibility.Collapsed;
        CloseButton.Focus();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        CancelButton.IsEnabled = false;
        Detail.Text = "Stopping after the current file…";
        _cts.Cancel();
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_summary is not null) ExplorerReveal.ShowInFolders(_summary.Outputs);
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_running)
        {
            // Closing mid-run: stop after the current file, then close (never kill a write half-way).
            e.Cancel = true;
            _closeWhenDone = true;
            CancelButton.IsEnabled = false;
            Detail.Text = "Stopping after the current file…";
            _cts.Cancel();
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _cts.Dispose();
        base.OnClosed(e);
    }

    public sealed record SkippedItem(string Name, string Error);
}
