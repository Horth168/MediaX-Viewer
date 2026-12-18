namespace MediaXViewer.Core;

/// <summary>
/// Turns command-line arguments / dropped paths into a browsing list:
///  * one file        → every supported file in that file's folder, starting at the file
///  * several files   → exactly those files
///  * a folder        → every supported file in the folder
/// </summary>
public sealed class OpenRequest
{
    private OpenRequest(List<string> files, string? folder, string? startFile, List<string> missing, List<string> unsupported)
    {
        Files = files;
        Folder = folder;
        StartFile = startFile;
        Missing = missing;
        Unsupported = unsupported;
    }

    /// <summary>Explicitly selected files (empty when browsing a folder).</summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>Folder to browse, if any.</summary>
    public string? Folder { get; }

    /// <summary>File to show first.</summary>
    public string? StartFile { get; }

    public IReadOnlyList<string> Missing { get; }
    public IReadOnlyList<string> Unsupported { get; }

    public bool IsEmpty => Files.Count == 0 && Folder is null;
    public bool BrowsesFolder => Folder is not null;

    public static OpenRequest FromArguments(IEnumerable<string> args)
    {
        var files = new List<string>();
        var missing = new List<string>();
        var unsupported = new List<string>();
        string? folder = null;

        foreach (var raw in args)
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("--", StringComparison.Ordinal)) continue;
            string path;
            try
            {
                path = Path.GetFullPath(raw.Trim().Trim('"'));
            }
            catch (Exception)
            {
                missing.Add(raw);
                continue;
            }

            if (Directory.Exists(path))
            {
                folder ??= path;
            }
            else if (File.Exists(path))
            {
                if (MediaFormats.IsSupported(path))
                {
                    if (!files.Contains(path, StringComparer.OrdinalIgnoreCase)) files.Add(path);
                }
                else
                {
                    unsupported.Add(path);
                }
            }
            else
            {
                missing.Add(path);
            }
        }

        if (files.Count == 1 && folder is null)
        {
            return new OpenRequest(new List<string>(), Path.GetDirectoryName(files[0]), files[0], missing, unsupported);
        }
        if (files.Count >= 1)
        {
            return new OpenRequest(files, null, files[0], missing, unsupported);
        }
        if (folder is not null)
        {
            return new OpenRequest(new List<string>(), folder, null, missing, unsupported);
        }
        return new OpenRequest(new List<string>(), null, null, missing, unsupported);
    }

    /// <summary>
    /// Combines two requests that arrived together (File Explorer starts one process per selected
    /// file) into one selection. Returns null if either request opened a whole folder.
    /// </summary>
    public static OpenRequest? Merge(OpenRequest previous, OpenRequest incoming)
    {
        var a = previous.SelectedFiles();
        var b = incoming.SelectedFiles();
        if (a is null || b is null) return null;
        return FromArguments(a.Concat(b).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
    }

    /// <summary>The files this request opened explicitly; null when it opened a folder.</summary>
    private IReadOnlyList<string>? SelectedFiles()
    {
        if (!BrowsesFolder) return Files;
        return StartFile is null ? null : new[] { StartFile };
    }

    /// <summary>Builds the item list (sorted for folders, in given order for explicit selections).</summary>
    public List<MediaItem> BuildItems(SortMode sort, bool descending)
    {
        if (Folder is not null)
        {
            return FolderScanner.Sort(FolderScanner.Scan(Folder), sort, descending);
        }
        return FolderScanner.Sort(Files.Select(f => new MediaItem(f)), sort, descending);
    }
}
