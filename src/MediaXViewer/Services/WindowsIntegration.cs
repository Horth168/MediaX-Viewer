using System.Diagnostics;
using System.Runtime.InteropServices;
using MediaXViewer.Core;
using Microsoft.Win32;

namespace MediaXViewer.Services;

/// <summary>
/// File Explorer integration. The installer performs the registration; these helpers let the app check
/// it, open Windows Default Apps, and (for the portable ZIP) register for the current user only.
///
/// Registration never touches a file type's default value or the protected UserChoice key:
/// MediaX Viewer is only *offered* (Open with list + Default Apps), and the user decides.
/// </summary>
public static class WindowsIntegration
{
    public const string AppKeyName = "MediaXViewer";
    public const string ExeName = "MediaXViewer.exe";
    public const string RegisteredAppName = "MediaX Viewer";
    public const string ImageProgId = "MediaXViewer.Image";
    public const string VideoProgId = "MediaXViewer.Video";
    public const string AudioProgId = "MediaXViewer.Audio";

    public static string ProgIdFor(MediaKind kind) => kind switch
    {
        MediaKind.Video => VideoProgId,
        MediaKind.Audio => AudioProgId,
        _ => ImageProgId,
    };

    /// <summary>Opens Settings ▸ Apps ▸ Default apps (on MediaX Viewer's page where Windows supports it).</summary>
    public static void OpenDefaultAppsSettings()
    {
        var uris = new[]
        {
            "ms-settings:defaultapps?registeredAppUser=" + Uri.EscapeDataString(RegisteredAppName),
            "ms-settings:defaultapps?registeredAppMachine=" + Uri.EscapeDataString(RegisteredAppName),
            "ms-settings:defaultapps",
        };
        // Deep links exist on Windows 11 22H2+; older builds ignore the query string.
        var uri = Environment.OSVersion.Version.Build >= 22621
            ? (IsRegisteredForUser() ? uris[0] : uris[1])
            : uris[2];
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn("Could not open Default Apps: " + ex.Message);
            Process.Start(new ProcessStartInfo("ms-settings:defaultapps") { UseShellExecute = true });
        }
    }

    public static bool IsRegisteredForUser() => IsRegistered(Registry.CurrentUser);
    public static bool IsRegisteredForMachine() => IsRegistered(Registry.LocalMachine);
    public static bool IsRegistered() => IsRegisteredForUser() || IsRegisteredForMachine();

    private static bool IsRegistered(RegistryKey root)
    {
        try
        {
            using var key = root.OpenSubKey(@"Software\RegisteredApplications");
            return key?.GetValue(RegisteredAppName) is string;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Registers the running executable for the current user (portable mode).</summary>
    public static void RegisterForCurrentUser()
    {
        var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, ExeName);
        var command = $"\"{exe}\" \"%1\"";
        var icon = $"\"{exe}\",0";
        var cu = Registry.CurrentUser;

        void ProgId(string id, string friendly, string iconFile)
        {
            using var k = cu.CreateSubKey($@"Software\Classes\{id}");
            k.SetValue("", friendly);
            k.SetValue("FriendlyTypeName", friendly);
            // Separate photo / video / audio icons so File Explorer shows which is which.
            var fileIcon = Path.Combine(Path.GetDirectoryName(exe) ?? AppContext.BaseDirectory, "icons", iconFile);
            using (var di = k.CreateSubKey("DefaultIcon")) di.SetValue("", File.Exists(fileIcon) ? $"\"{fileIcon}\",0" : icon);
            using (var cmd = k.CreateSubKey(@"shell\open\command")) cmd.SetValue("", command);
            using (var open = k.CreateSubKey(@"shell\open")) open.SetValue("FriendlyAppName", RegisteredAppName);
        }

        ProgId(ImageProgId, "MediaX Viewer Image", "FilePhoto.ico");
        ProgId(VideoProgId, "MediaX Viewer Video", "FileVideo.ico");
        ProgId(AudioProgId, "MediaX Viewer Audio", "FileAudio.ico");

        using (var app = cu.CreateSubKey($@"Software\Classes\Applications\{ExeName}"))
        {
            app.SetValue("FriendlyAppName", RegisteredAppName);
            using (var cmd = app.CreateSubKey(@"shell\open\command")) cmd.SetValue("", command);
            using (var di = app.CreateSubKey("DefaultIcon")) di.SetValue("", icon);
            using var types = app.CreateSubKey("SupportedTypes");
            foreach (var ext in MediaFormats.AllExtensions) types.SetValue(ext, "");
        }

        using (var caps = cu.CreateSubKey($@"Software\{AppKeyName}\Capabilities"))
        {
            caps.SetValue("ApplicationName", RegisteredAppName);
            caps.SetValue("ApplicationDescription", "View photos (including iPhone HEIC), videos and music.");
            caps.SetValue("ApplicationIcon", icon);
            using var fa = caps.CreateSubKey("FileAssociations");
            foreach (var ext in MediaFormats.AllExtensions)
            {
                var id = ProgIdFor(MediaFormats.GetKind("x" + ext));
                fa.SetValue(ext, id);
                using var owp = cu.CreateSubKey($@"Software\Classes\{ext}\OpenWithProgids");
                owp.SetValue(id, Array.Empty<byte>(), RegistryValueKind.None);
            }
        }

        using (var reg = cu.CreateSubKey(@"Software\RegisteredApplications"))
        {
            reg.SetValue(RegisteredAppName, $@"Software\{AppKeyName}\Capabilities");
        }

        RegisterConvertVerb(cu, exe);

        NotifyAssociationsChanged();
    }

    /// <summary>Removes the per-user registration created by <see cref="RegisterForCurrentUser"/>.</summary>
    public static void UnregisterForCurrentUser()
    {
        Unregister(Registry.CurrentUser);
        NotifyAssociationsChanged();
    }

    /// <summary>
    /// Removes a per-user registration whose executable no longer exists (for example a portable copy
    /// that was registered and later deleted). Per-user keys override an all-users installation, so a
    /// stale one makes Default apps show a blank icon and double-clicking launch a missing file.
    /// Default-app choices are kept: they refer to the ProgID names, which the remaining
    /// installation still provides.
    /// </summary>
    public static void RemoveStaleUserRegistration()
    {
        try
        {
            if (RemoveStaleRegistration(Registry.CurrentUser))
            {
                Log.Info("Removed a stale per-user registration that pointed to a deleted MediaXViewer.exe");
                NotifyAssociationsChanged();
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Could not check per-user registration: " + ex.Message);
        }
    }

    /// <summary>Returns true if a stale registration under <paramref name="root"/> was removed.</summary>
    internal static bool RemoveStaleRegistration(RegistryKey root)
    {
        string? registeredExe = null;
        foreach (var key in new[] { $@"Software\Classes\{ImageProgId}", $@"Software\Classes\{VideoProgId}",
                                    $@"Software\Classes\{AudioProgId}", $@"Software\Classes\Applications\{ExeName}" })
        {
            using var cmd = root.OpenSubKey(key + @"\shell\open\command");
            registeredExe = ExeFromCommand(cmd?.GetValue("") as string);
            if (registeredExe is not null) break;
        }
        if (registeredExe is null || File.Exists(registeredExe)) return false;
        Unregister(root);
        return true;
    }

    /// <summary>Extracts the executable from a command such as <c>"C:\x\MediaXViewer.exe" "%1"</c>.</summary>
    internal static string? ExeFromCommand(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            return end > 1 ? command[1..end] : null;
        }
        var exeEnd = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exeEnd > 0 ? command[..(exeEnd + 4)] : null;
    }

    public const string ConvertVerb = "MediaXViewer.ConvertJpg";
    public static readonly Guid ConvertDropTargetClsid = new("6B1E8F3A-9C2D-4E7B-A5F1-3D8C0E2B7A94");
    private static string ConvertClsidKey => $@"Software\Classes\CLSID\{{{ConvertDropTargetClsid.ToString().ToUpperInvariant()}}}";

    /// <summary>
    /// Registers the "Convert to JPG" verb for the HEIC family. It uses a DropTarget handler (served by
    /// the exe via LocalServer32) so a multi-selection arrives as one call. Extension defaults and
    /// UserChoice are never touched.
    /// </summary>
    internal static void RegisterConvertVerb(RegistryKey root, string exe)
    {
        var clsid = "{" + ConvertDropTargetClsid.ToString().ToUpperInvariant() + "}";
        foreach (var ext in Conversion.ConvertJob.VerbExtensions)
        {
            using var verb = root.CreateSubKey($@"Software\Classes\SystemFileAssociations\{ext}\shell\{ConvertVerb}");
            verb.SetValue("", "Convert to JPG");
            verb.SetValue("Icon", $"\"{exe}\",0");
            verb.SetValue("MultiSelectModel", "Player");
            using var dt = verb.CreateSubKey("DropTarget");
            dt.SetValue("CLSID", clsid);
        }
        using (var k = root.CreateSubKey(ConvertClsidKey))
        {
            k.SetValue("", "MediaX Viewer Convert");
            using var ls = k.CreateSubKey("LocalServer32");
            ls.SetValue("", $"\"{exe}\" -Embedding");
        }
    }

    /// <summary>
    /// Adds (or re-points) the Convert verb for a per-user registration of <paramref name="exe"/> made by an
    /// older version, e.g. a 1.0.x portable copy that was registered through Settings. Does nothing unless
    /// one of MediaX Viewer's ProgIDs under <paramref name="root"/> opens this very executable.
    /// Returns true if anything was written.
    /// </summary>
    internal static bool EnsureConvertVerb(RegistryKey root, string exe)
    {
        if (!HasOwnProgIdFor(root, exe)) return false;

        var clsid = "{" + ConvertDropTargetClsid.ToString().ToUpperInvariant() + "}";
        var current = true;
        foreach (var ext in Conversion.ConvertJob.VerbExtensions)
        {
            using var verb = root.OpenSubKey($@"Software\Classes\SystemFileAssociations\{ext}\shell\{ConvertVerb}");
            using var dt = verb?.OpenSubKey("DropTarget");
            if (!string.Equals(dt?.GetValue("CLSID") as string, clsid, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(verb?.GetValue("Icon") as string, $"\"{exe}\",0", StringComparison.OrdinalIgnoreCase))
            {
                current = false;
                break;
            }
        }
        if (current)
        {
            using var ls = root.OpenSubKey(ConvertClsidKey + @"\LocalServer32");
            current = string.Equals(ls?.GetValue("") as string, $"\"{exe}\" -Embedding", StringComparison.OrdinalIgnoreCase);
        }
        if (current) return false;

        RegisterConvertVerb(root, exe);
        return true;
    }

    private static bool HasOwnProgIdFor(RegistryKey root, string exe)
    {
        foreach (var id in new[] { ImageProgId, VideoProgId, AudioProgId })
        {
            using var cmd = root.OpenSubKey($@"Software\Classes\{id}\shell\open\command");
            if (string.Equals(ExeFromCommand(cmd?.GetValue("") as string), exe, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    internal static void UnregisterConvertVerb(RegistryKey root)
    {
        foreach (var ext in Conversion.ConvertJob.VerbExtensions)
        {
            var extKey = $@"Software\Classes\SystemFileAssociations\{ext}";
            root.DeleteSubKeyTree($@"{extKey}\shell\{ConvertVerb}", false);
            // Remove the parents only if registering the verb is all that made them exist.
            DeleteKeyIfEmpty(root, extKey + @"\shell");
            DeleteKeyIfEmpty(root, extKey);
        }
        root.DeleteSubKeyTree(ConvertClsidKey, false);
    }

    private static void DeleteKeyIfEmpty(RegistryKey root, string path)
    {
        using (var key = root.OpenSubKey(path))
        {
            if (key is null || key.SubKeyCount > 0 || key.ValueCount > 0) return;
        }
        try
        {
            root.DeleteSubKey(path, false);
        }
        catch (InvalidOperationException)
        {
            // A subkey appeared in the meantime: keep it.
        }
    }

    private static void Unregister(RegistryKey cu)
    {
        UnregisterConvertVerb(cu);
        foreach (var id in new[] { ImageProgId, VideoProgId, AudioProgId })
        {
            cu.DeleteSubKeyTree($@"Software\Classes\{id}", false);
        }
        cu.DeleteSubKeyTree($@"Software\Classes\Applications\{ExeName}", false);
        cu.DeleteSubKeyTree($@"Software\{AppKeyName}", false);
        foreach (var ext in MediaFormats.AllExtensions)
        {
            using var owp = cu.OpenSubKey($@"Software\Classes\{ext}\OpenWithProgids", writable: true);
            if (owp is null) continue;
            foreach (var id in new[] { ImageProgId, VideoProgId, AudioProgId })
            {
                owp.DeleteValue(id, false);
            }
        }
        using (var reg = cu.OpenSubKey(@"Software\RegisteredApplications", writable: true))
        {
            reg?.DeleteValue(RegisteredAppName, false);
        }
    }

    /// <summary>
    /// Keeps the photo / video / audio file icons and the Convert verb up to date for a per-user (portable)
    /// registration that points at this executable, e.g. after unzipping a newer portable build over an older one.
    /// Only MediaX Viewer's own keys are touched, never defaults or UserChoice.
    /// </summary>
    public static void RefreshOwnFileIcons()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null) return;
            var changed = false;
            using (var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes", writable: true))
            {
                if (classes is not null && RefreshFileIcons(classes, exe))
                {
                    Log.Info("Updated file type icons");
                    changed = true;
                }
            }
            // A portable copy registered by 1.0.x has no "Convert to JPG" yet. Only HKCU, and only for this exe.
            if (EnsureConvertVerb(Registry.CurrentUser, exe))
            {
                Log.Info("Added the Convert to JPG right-click item for this per-user registration");
                changed = true;
            }
            if (changed) NotifyAssociationsChanged();
        }
        catch (Exception ex)
        {
            Log.Warn("Could not refresh file icons: " + ex.Message);
        }
    }

    /// <summary>Returns true if any DefaultIcon value was changed.</summary>
    internal static bool RefreshFileIcons(RegistryKey classes, string exe)
    {
        var iconDir = Path.Combine(Path.GetDirectoryName(exe) ?? "", "icons");
        var changed = false;
        foreach (var (id, file) in new[] { (ImageProgId, "FilePhoto.ico"), (VideoProgId, "FileVideo.ico"), (AudioProgId, "FileAudio.ico") })
        {
            using var progId = classes.OpenSubKey(id, writable: true);
            if (progId is null) continue;
            using (var cmd = progId.OpenSubKey(@"shell\open\command"))
            {
                // Only a registration that launches this very executable is ours to update.
                if (cmd?.GetValue("") is not string command
                    || !command.Contains("\"" + exe + "\"", StringComparison.OrdinalIgnoreCase)) continue;
            }
            var iconFile = Path.Combine(iconDir, file);
            if (!File.Exists(iconFile)) continue;
            var wanted = $"\"{iconFile}\",0";
            using var di = progId.CreateSubKey("DefaultIcon");
            if (!string.Equals(di.GetValue("") as string, wanted, StringComparison.OrdinalIgnoreCase))
            {
                di.SetValue("", wanted);
                changed = true;
            }
        }
        return changed;
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    public static void NotifyAssociationsChanged() => SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
}
