using System.Runtime.InteropServices;

namespace OledGuard;

/// <summary>
/// Low-level mouse hook for zero-latency edge detection.
/// The callback runs on the installing (UI) thread's message loop and must stay trivial.
/// </summary>
internal sealed class MouseHook : IDisposable
{
    private readonly Native.LowLevelMouseProc _proc;
    private readonly Action<Native.POINT> _onMove;
    private IntPtr _hook;

    public MouseHook(Action<Native.POINT> onMove)
    {
        _onMove = onMove;
        _proc = Callback;
    }

    public void Install()
    {
        if (_hook == IntPtr.Zero)
        {
            _hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _proc, Native.GetModuleHandle(null), 0);
        }
    }

    public void Uninstall()
    {
        if (_hook != IntPtr.Zero)
        {
            Native.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }

    public void Dispose() => Uninstall();

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (int)wParam == Native.WM_MOUSEMOVE)
        {
            // MSLLHOOKSTRUCT starts with POINT pt; read it without allocating.
            _onMove(new Native.POINT
            {
                X = Marshal.ReadInt32(lParam),
                Y = Marshal.ReadInt32(lParam, 4)
            });
        }

        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }
}
