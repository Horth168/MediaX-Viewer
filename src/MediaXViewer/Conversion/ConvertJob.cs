using ImageMagick;

namespace MediaXViewer.Conversion;

public sealed record ConvertProgress(int Done, int Total, string CurrentFile);

public sealed record ConvertSummary(IReadOnlyList<ConvertResult> Results, bool Cancelled, string? BlockedMessage)
{
    public int Converted => Results.Count(r => r.Ok);
    public int Skipped => Results.Count(r => !r.Ok);
    /// <summary>How many inputs were left out of <see cref="Results"/> because they could not be read or written.</summary>
    public int Blocked { get; init; }
    public IReadOnlyList<string> OutputFolders { get; init; } = [];
    public IReadOnlyList<string> Outputs => Results.Where(r => r.Ok).Select(r => r.Output!).ToList();
}

/// <summary>Runs <see cref="PhotoConverter"/> over many files. UI-free.</summary>
public static class ConvertJob
{
    public const string NotOnPcMessage = "Copy the photos to your PC first, then try again.";

    /// <summary>Shown when the folder chosen in the Convert window can't be written to.</summary>
    public static string CantSaveMessage(string folder) => $"Can't save to {folder}. Choose another folder in Convert.";
    public static readonly string[] VerbExtensions = [".heic", ".heif", ".avif", ".webp"];

    // 4 parallel decodes of ~48 MP photos must stay under ~2 GB: cap Magick's pixel cache at 1.5 GB.
    private const ulong MagickMemoryLimit = 1536UL * 1024 * 1024;

    public static bool IsVerbType(string path) =>
        VerbExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public static string OutputFolderFor(string source, ConvertOptions options) =>
        options.OutputFolder ?? Path.Combine(Path.GetDirectoryName(source) ?? "", ConvertOptions.DefaultFolderName);

    public static async Task<ConvertSummary> RunAsync(IReadOnlyList<string> files, ConvertOptions options,
        IProgress<ConvertProgress>? progress, CancellationToken ct)
    {
        // Pre-check: only real files in writable output folders can be converted.
        var writable = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var jobs = new List<(string Source, string Folder)>();
        int blocked = 0;
        bool chosenFolderBlocked = false;
        foreach (var file in files)
        {
            string folder;
            try
            {
                if (!File.Exists(file)) { blocked++; continue; }
                folder = OutputFolderFor(file, options);
                if (!writable.TryGetValue(folder, out var ok))
                {
                    ok = CanWrite(folder);
                    writable[folder] = ok;
                }
                if (!ok)
                {
                    blocked++;
                    // A folder chosen in the Convert window is the problem, not where the photos are.
                    if (options.OutputFolder is not null) chosenFolderBlocked = true;
                    continue;
                }
            }
            catch (Exception)
            {
                blocked++;
                continue;
            }
            jobs.Add((file, folder));
        }

        var blockedMessage = blocked == 0 ? null
            : chosenFolderBlocked ? CantSaveMessage(options.OutputFolder!)
            : NotOnPcMessage;
        if (jobs.Count == 0)
        {
            return new ConvertSummary([], false, blockedMessage) { Blocked = blocked };
        }

        ResourceLimits.Memory = MagickMemoryLimit;

        var slots = new ConvertResult?[jobs.Count];
        int done = 0;
        var gate = new object();
        bool cancelled = false;
        try
        {
            var parallel = new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4),
                CancellationToken = ct,
            };
            await Parallel.ForEachAsync(Enumerable.Range(0, jobs.Count), parallel, (i, token) =>
            {
                var (source, folder) = jobs[i];
                var result = PhotoConverter.Convert(source, options, folder, token);
                slots[i] = result;
                lock (gate)
                {
                    done++;
                    progress?.Report(new ConvertProgress(done, jobs.Count, source));
                }
                return ValueTask.CompletedTask;
            });
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        var results = slots.Where(r => r is not null).Select(r => r!).ToList();
        var folders = results.Where(r => r.Ok)
            .Select(r => Path.GetDirectoryName(r.Output!)!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new ConvertSummary(results, cancelled, blockedMessage) { Blocked = blocked, OutputFolders = folders };
    }

    /// <summary>Creates the folder (if needed) and proves a file can be created in it.</summary>
    private static bool CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, $".mediax-probe-{Guid.NewGuid():N}.tmp");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
