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

        void ProgId(string id, string friendly)
        {
            using var k = cu.CreateSubKey($@"Software\Classes\{id}");
            k.SetValue("", friendly);
            k.SetValue("FriendlyTypeName", friendly);
            using (var di = k.CreateSubKey("DefaultIcon")) di.SetValue("", icon);
            using (var cmd = k.CreateSubKey(@"shell\open\command")) cmd.SetValue("", command);
            using (var open = k.CreateSubKey(@"shell\open")) open.SetValue("FriendlyAppName", RegisteredAppName);
        }

        ProgId(ImageProgId, "MediaX Viewer Image");
        ProgId(VideoProgId, "MediaX Viewer Video");
        ProgId(AudioProgId, "MediaX Viewer Audio");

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

        NotifyAssociationsChanged();
    }

    /// <summary>Removes the per-user registration created by <see cref="RegisterForCurrentUser"/>.</summary>
    public static void UnregisterForCurrentUser()
    {
        var cu = Registry.CurrentUser;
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
        NotifyAssociationsChanged();
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    public static void NotifyAssociationsChanged() => SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
}
