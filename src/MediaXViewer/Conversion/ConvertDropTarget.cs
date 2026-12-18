using System.Runtime.InteropServices;
using MediaXViewer.Core;
using MediaXViewer.Services;
using ComIDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using DVASPECT = System.Runtime.InteropServices.ComTypes.DVASPECT;
using FORMATETC = System.Runtime.InteropServices.ComTypes.FORMATETC;
using STGMEDIUM = System.Runtime.InteropServices.ComTypes.STGMEDIUM;
using TYMED = System.Runtime.InteropServices.ComTypes.TYMED;

namespace MediaXViewer.Conversion;

/// <summary>
/// The out-of-process COM server behind the "Convert to JPG" Explorer verb. Explorer starts
/// <c>MediaXViewer.exe -Embedding</c>, creates our DropTarget class and hands the whole selection over in
/// one <c>IDropTarget::Drop</c> call, so hundreds of files reach a single process.
/// </summary>
internal static class ConvertDropTarget
{
    private const short CF_HDROP = 15;
    private const uint CLSCTX_LOCAL_SERVER = 0x4;
    private const uint REGCLS_SINGLEUSE = 0;
    private const uint DROPEFFECT_COPY = 1;
    private const int S_OK = 0;
    private const int CLASS_E_NOAGGREGATION = unchecked((int)0x80040110);

    /// <summary>How long the server waits for Explorer's Drop before giving up.</summary>
    internal static readonly TimeSpan DropTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Reads CF_HDROP from a COM IDataObject; returns null when the data has no file-system paths
    /// (phone/MTP items, text, …).
    /// </summary>
    internal static IReadOnlyList<string>? ReadFileDrop(ComIDataObject data)
    {
        var format = new FORMATETC
        {
            cfFormat = CF_HDROP,
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            ptd = IntPtr.Zero,
            tymed = TYMED.TYMED_HGLOBAL,
        };
        STGMEDIUM medium;
        try
        {
            data.GetData(ref format, out medium);
        }
        catch (COMException)
        {
            return null;
        }

        try
        {
            if (medium.tymed != TYMED.TYMED_HGLOBAL || medium.unionmember == IntPtr.Zero) return null;
            var hdrop = medium.unionmember;
            var count = DragQueryFileW(hdrop, 0xFFFFFFFF, null, 0);
            var files = new List<string>((int)count);
            for (uint i = 0; i < count; i++)
            {
                var length = DragQueryFileW(hdrop, i, null, 0);
                if (length == 0) continue;
                var buffer = new char[length + 1];
                var copied = DragQueryFileW(hdrop, i, buffer, (uint)buffer.Length);
                if (copied > 0) files.Add(new string(buffer, 0, (int)copied));
            }
            return files.Count > 0 ? files : null;
        }
        finally
        {
            // Frees the HGLOBAL (or releases pUnkForRelease when the source keeps ownership).
            ReleaseStgMedium(ref medium);
        }
    }

    /// <summary>
    /// Registers the class object (REGCLS_SINGLEUSE) and returns a task completing with the dropped files,
    /// or null after 30 s without a Drop. A Drop without file-system paths completes with an empty list.
    /// Must be called on the STA UI thread; the class object is revoked on that thread when the task completes.
    /// </summary>
    internal static Task<IReadOnlyList<string>?> ServeOnceAsync() => ServeOnceAsync(DropTimeout);

    internal static async Task<IReadOnlyList<string>?> ServeOnceAsync(TimeSpan timeout)
    {
        var dropped = new TaskCompletionSource<IReadOnlyList<string>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var factory = new ClassFactory(() => new DropTarget(files => dropped.TrySetResult(files)));
        var clsid = WindowsIntegration.ConvertDropTargetClsid;
        var hr = CoRegisterClassObject(ref clsid, factory, CLSCTX_LOCAL_SERVER, REGCLS_SINGLEUSE, out var cookie);
        if (hr < 0)
        {
            Log.Error($"CoRegisterClassObject failed: 0x{hr:X8}");
            return null;
        }
        Log.Info("Convert DropTarget registered; waiting for Drop");

        using var stopTimer = new CancellationTokenSource();
        try
        {
            var winner = await Task.WhenAny(dropped.Task, Task.Delay(timeout, stopTimer.Token));
            stopTimer.Cancel();
            if (winner != dropped.Task)
            {
                Log.Warn($"No Drop within {timeout.TotalSeconds:0} s; exiting");
                return null;
            }
            return await dropped.Task;
        }
        finally
        {
            // Resumes on the UI (STA) thread that registered the class object.
            var revoke = CoRevokeClassObject(cookie);
            if (revoke < 0) Log.Warn($"CoRevokeClassObject failed: 0x{revoke:X8}");
            GC.KeepAlive(factory);
        }
    }

    [ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDropTarget
    {
        [PreserveSig]
        int DragEnter([MarshalAs(UnmanagedType.Interface)] ComIDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect);

        [PreserveSig]
        int DragOver(uint grfKeyState, POINTL pt, ref uint pdwEffect);

        [PreserveSig]
        int DragLeave();

        [PreserveSig]
        int Drop([MarshalAs(UnmanagedType.Interface)] ComIDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect);
    }

    [ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IClassFactory
    {
        [PreserveSig]
        int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject);

        [PreserveSig]
        int LockServer([MarshalAs(UnmanagedType.Bool)] bool fLock);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINTL
    {
        public int X;
        public int Y;
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    internal sealed class DropTarget(Action<IReadOnlyList<string>> onDrop) : IDropTarget
    {
        public int DragEnter(ComIDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect)
        {
            pdwEffect = DROPEFFECT_COPY;
            return S_OK;
        }

        public int DragOver(uint grfKeyState, POINTL pt, ref uint pdwEffect)
        {
            pdwEffect = DROPEFFECT_COPY;
            return S_OK;
        }

        public int DragLeave() => S_OK;

        public int Drop(ComIDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect)
        {
            // Read the data now: the source may release it as soon as Drop returns.
            IReadOnlyList<string>? files = null;
            try
            {
                files = ReadFileDrop(pDataObj);
            }
            catch (Exception ex)
            {
                Log.Error("Reading the Explorer selection failed", ex);
            }
            Log.Info($"Convert Drop received with {files?.Count ?? 0} file-system path(s)");
            pdwEffect = DROPEFFECT_COPY;
            // An empty list means "a drop without PC paths" (phone / MTP) → the caller shows NotOnPcMessage.
            onDrop(files ?? []);
            return S_OK;
        }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    internal sealed class ClassFactory(Func<object> create) : IClassFactory
    {
        public int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject)
        {
            ppvObject = IntPtr.Zero;
            if (pUnkOuter != IntPtr.Zero) return CLASS_E_NOAGGREGATION;
            var unknown = Marshal.GetIUnknownForObject(create());
            try
            {
                var hr = Marshal.QueryInterface(unknown, ref riid, out ppvObject);
                return hr < 0 ? hr : S_OK;
            }
            finally
            {
                Marshal.Release(unknown);
            }
        }

        public int LockServer(bool fLock) => S_OK;
    }

    [DllImport("ole32.dll")]
    private static extern int CoRegisterClassObject(ref Guid rclsid, [MarshalAs(UnmanagedType.IUnknown)] object pUnk,
        uint dwClsContext, uint flags, out uint lpdwRegister);

    [DllImport("ole32.dll")]
    private static extern int CoRevokeClassObject(uint dwRegister);

    [DllImport("ole32.dll")]
    private static extern void ReleaseStgMedium(ref STGMEDIUM pmedium);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint DragQueryFileW(IntPtr hDrop, uint iFile, [Out] char[]? lpszFile, uint cch);
}
