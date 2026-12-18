using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace MediaXViewer.Controls;

/// <summary>
/// Native child window that libVLC renders into (Direct3D 11, hardware accelerated). Mouse input is
/// disabled in libVLC, so clicks reach this window and are surfaced as WPF-style events.
/// </summary>
public sealed class VideoHost : HwndHost
{
    private const int WS_CHILD = 0x40000000;
    private const int WS_VISIBLE = 0x10000000;
    private const int WS_CLIPCHILDREN = 0x02000000;
    private const int WS_CLIPSIBLINGS = 0x04000000;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_ERASEBKGND = 0x0014;
    private const int CS_DBLCLKS = 0x0008;
    private const int CS_HREDRAW = 0x0002;
    private const int CS_VREDRAW = 0x0001;

    private static readonly WndProcDelegate ClassProc = DefWindowProc;
    private static ushort _classAtom;
    private IntPtr _hwnd;

    public new IntPtr Handle => _hwnd;

    public event EventHandler? VideoClicked;
    public event EventHandler? VideoDoubleClicked;
    public event EventHandler<int>? VideoWheel;
    public event EventHandler? VideoMouseMoved;

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        EnsureClass();
        _hwnd = CreateWindowEx(0, "MediaXVideoSurface", "", WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN | WS_CLIPSIBLINGS,
            0, 0, 1, 1, hwndParent.Handle, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) throw new InvalidOperationException("Could not create the video surface window.");
        return new HandleRef(this, _hwnd);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        DestroyWindow(hwnd.Handle);
        _hwnd = IntPtr.Zero;
    }

    protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_LBUTTONUP:
                VideoClicked?.Invoke(this, EventArgs.Empty);
                break;
            case WM_LBUTTONDBLCLK:
                VideoDoubleClicked?.Invoke(this, EventArgs.Empty);
                handled = true;
                return IntPtr.Zero;
            case WM_MOUSEWHEEL:
                VideoWheel?.Invoke(this, (short)((wParam.ToInt64() >> 16) & 0xFFFF));
                handled = true;
                return IntPtr.Zero;
            case WM_MOUSEMOVE:
                VideoMouseMoved?.Invoke(this, EventArgs.Empty);
                break;
        }
        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }

    private static void EnsureClass()
    {
        if (_classAtom != 0) return;
        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            style = CS_DBLCLKS | CS_HREDRAW | CS_VREDRAW,
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(ClassProc),
            hInstance = GetModuleHandle(null),
            hbrBackground = GetStockObject(4 /* BLACK_BRUSH */),
            lpszClassName = "MediaXVideoSurface",
        };
        _classAtom = RegisterClassEx(ref wc);
        if (_classAtom == 0 && Marshal.GetLastWin32Error() != 1410 /* already registered */)
        {
            throw new InvalidOperationException("Could not register the video window class.");
        }
    }

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize;
        public int style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX lpwcx);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProc(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);

    [DllImport("gdi32.dll")]
    private static extern IntPtr GetStockObject(int obj);
}
