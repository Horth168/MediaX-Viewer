namespace MediaXViewer.Core;

public enum SortMode
{
    Name = 0,
    DateModified,
    Type,
    Size,
}

public enum NavigationFilter
{
    AllMedia = 0,
    SameKind,
}

/// <summary>Finds supported media files in a folder and sorts them.</summary>
public static class FolderScanner
{
    public static List<MediaItem> Scan(string folder)
    {
        var result = new List<MediaItem>();
        if (!Directory.Exists(folder)) return result;

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            ReturnSpecialDirectories = false,
        };

        foreach (var file in Directory.EnumerateFiles(folder, "*", options))
        {
            if (MediaFormats.IsSupported(file))
            {
                result.Add(new MediaItem(file));
            }
        }
        return result;
    }

    public static List<MediaItem> Sort(IEnumerable<MediaItem> items, SortMode mode, bool descending)
    {
        IComparer<MediaItem> comparer = mode switch
        {
            SortMode.DateModified => Comparer<MediaItem>.Create((a, b) =>
            {
                var c = a.Modified.CompareTo(b.Modified);
                return c != 0 ? c : NaturalStringComparer.Instance.Compare(a.Name, b.Name);
            }),
            SortMode.Type => Comparer<MediaItem>.Create((a, b) =>
            {
                var c = a.Kind.CompareTo(b.Kind);
                if (c == 0) c = string.CompareOrdinal(a.Extension, b.Extension);
                return c != 0 ? c : NaturalStringComparer.Instance.Compare(a.Name, b.Name);
            }),
            SortMode.Size => Comparer<MediaItem>.Create((a, b) =>
            {
                var c = a.Size.CompareTo(b.Size);
                return c != 0 ? c : NaturalStringComparer.Instance.Compare(a.Name, b.Name);
            }),
            _ => Comparer<MediaItem>.Create((a, b) => NaturalStringComparer.Instance.Compare(a.Name, b.Name)),
        };

        var list = items.ToList();
        list.Sort(comparer);
        if (descending) list.Reverse();
        return list;
    }
}
