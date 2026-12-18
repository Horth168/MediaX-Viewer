using System.Runtime.InteropServices;
using MediaXViewer.Core;

namespace MediaXViewer.Conversion;

/// <summary>Opens File Explorer on the output folders with the new files selected.</summary>
internal static class ExplorerReveal
{
    /// <summary>Set to 1 (tests) to turn revealing off.</summary>
    public const string DisableVariable = "MEDIAX_NO_REVEAL";

    public static void ShowInFolders(IReadOnlyList<string> outputs, int maxFolders = 3)
    {
        if (Environment.GetEnvironmentVariable(DisableVariable) == "1") return;

        var groups = outputs
            .Where(o => !string.IsNullOrEmpty(o))
            .GroupBy(o => Path.GetDirectoryName(o) ?? "", StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Key.Length > 0)
            .Take(Math.Max(0, maxFolders));

        foreach (var group in groups)
        {
            try
            {
                ShowInFolder(group.Key, group.ToList());
            }
            catch (Exception ex)
            {
                Log.Warn($"Could not open {group.Key} in File Explorer: {ex.Message}");
            }
        }
    }

    private static void ShowInFolder(string folder, IReadOnlyList<string> files)
    {
        var folderPidl = ILCreateFromPathW(folder);
        if (folderPidl == IntPtr.Zero) return;
        var items = new List<IntPtr>(files.Count);
        try
        {
            foreach (var file in files)
            {
                var pidl = ILCreateFromPathW(file);
                if (pidl != IntPtr.Zero) items.Add(pidl);
            }
            var hr = SHOpenFolderAndSelectItems(folderPidl, (uint)items.Count, items.Count > 0 ? items.ToArray() : null, 0);
            if (hr < 0) Log.Warn($"SHOpenFolderAndSelectItems failed for {folder}: 0x{hr:X8}");
        }
        finally
        {
            foreach (var pidl in items) ILFree(pidl);
            ILFree(folderPidl);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ILCreateFromPathW(string pszPath);

    [DllImport("shell32.dll")]
    private static extern void ILFree(IntPtr pidl);

    [DllImport("shell32.dll")]
    private static extern int SHOpenFolderAndSelectItems(IntPtr pidlFolder, uint cidl, IntPtr[]? apidl, uint dwFlags);
}
