namespace OledGuard;

/// <summary>
/// Makes the primary taskbar (Shell_TrayWnd) invisible and click-through, and reveals it instantly
/// at the bottom edge. Secondary taskbars are never touched.
///
/// The taskbar is never hidden or moved and the system auto-hide state stays off, so Explorer keeps
/// its reserved work area unchanged: no work-area fights, no resizing of maximized windows, and no
/// Explorer slide animation. Maximized windows stop above the taskbar strip.
///
/// Recovery: Explorer can reset the taskbar styles or recreate the window (lock/unlock, resume,
/// display change, Explorer restart). The watchdog and shell events re-apply the hidden state.
/// </summary>
internal sealed class TaskbarController : IDisposable
{
    private const string TrayClass = "Shell_TrayWnd";
    private const int EdgeThreshold = 1;
    private const int HoverPadding = 8;
    private const long WatchdogIntervalMs = 1000;
    private const long ManagedFlags = Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT;

    private static readonly HashSet<string> ShellUiClasses = new(StringComparer.Ordinal)
    {
        "Windows.UI.Core.CoreWindow",
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "Xaml_WindowedPopupClass",
        "XamlExplorerHostIslandWindow",
        "TaskListThumbnailWnd",
        "ControlCenterWindow"
    };

    private static readonly HashSet<string> DesktopClasses = new(StringComparer.Ordinal)
    {
        "Progman",
        "WorkerW"
    };

    private readonly AppSettings _settings;
    private readonly MouseHook _mouseHook;
    private readonly char[] _classBuffer = new char[256];

    private IntPtr _tray;
    private long _originalExStyle;
    private Native.RECT _monitor;
    private Native.RECT _trayRect;

    private bool _active;
    private bool _revealed;
    private long _edgeSince;
    private long _leaveSince;
    private long _lastWatchdog;
    private long _reapplyAt;

    private IntPtr _cachedWindow;
    private string _cachedClass = string.Empty;

    public TaskbarController(AppSettings settings)
    {
        _settings = settings;
        _mouseHook = new MouseHook(OnMouseMove);
    }

    public void Activate()
    {
        if (_active)
        {
            return;
        }

        _active = true;
        Acquire();
        Conceal();
        _mouseHook.Install();
    }

    public void Deactivate()
    {
        if (!_active)
        {
            return;
        }

        _active = false;
        _mouseHook.Uninstall();
        Restore();
    }

    public void ScheduleReapply(int delayMs)
    {
        if (_active)
        {
            _reapplyAt = Environment.TickCount64 + delayMs;
        }
    }

    /// <summary>Timer path: delays, foreground changes, recovery. Mouse movement is handled by the hook.</summary>
    public void Tick()
    {
        if (!_active)
        {
            return;
        }

        long now = Environment.TickCount64;

        if (_reapplyAt != 0 && now >= _reapplyAt)
        {
            _reapplyAt = 0;
            Acquire();
            if (!_revealed)
            {
                Conceal();
            }

            // A low-level hook can be dropped silently by the system; re-install after shell events.
            _mouseHook.Uninstall();
            _mouseHook.Install();
        }

        if (now - _lastWatchdog >= WatchdogIntervalMs)
        {
            _lastWatchdog = now;
            Watchdog();
        }

        if (_tray != IntPtr.Zero && Native.GetCursorPos(out var cursor))
        {
            Evaluate(cursor, now);
        }
    }

    public void Dispose()
    {
        Deactivate();
        _mouseHook.Dispose();
    }

    private void OnMouseMove(Native.POINT cursor)
    {
        if (_active && _tray != IntPtr.Zero)
        {
            Evaluate(cursor, Environment.TickCount64);
        }
    }

    private void Evaluate(Native.POINT cursor, long now)
    {
        bool atEdge = cursor.Y >= _monitor.Bottom - EdgeThreshold &&
                      cursor.X >= _monitor.Left && cursor.X < _monitor.Right;

        IntPtr foreground = Native.GetForegroundWindow();
        bool shellUi = ShellUiClasses.Contains(GetClass(foreground));

        if (!_revealed)
        {
            if (shellUi)
            {
                Reveal();
                return;
            }

            if (!atEdge || (_settings.SuppressInFullscreen && IsFullscreen(foreground)))
            {
                _edgeSince = 0;
                return;
            }

            if (_edgeSince == 0)
            {
                _edgeSince = now;
            }

            if (now - _edgeSince >= _settings.ShowDelayMs)
            {
                Reveal();
            }

            return;
        }

        if (shellUi || atEdge || _trayRect.Contains(cursor, HoverPadding))
        {
            _leaveSince = 0;
            return;
        }

        if (_leaveSince == 0)
        {
            _leaveSince = now;
        }

        if (now - _leaveSince >= _settings.HideDelayMs)
        {
            Conceal();
        }
    }

    private void Acquire()
    {
        IntPtr tray = Native.FindWindow(TrayClass, null);
        if (tray == IntPtr.Zero)
        {
            _tray = IntPtr.Zero;
            return;
        }

        if (tray != _tray)
        {
            _tray = tray;
            _revealed = false;
            _originalExStyle = Native.GetExStyle(tray) & ~ManagedFlags;
        }

        IntPtr monitor = Native.MonitorFromWindow(_tray, Native.MONITOR_DEFAULTTOPRIMARY);
        if (Native.TryGetMonitorInfo(monitor, out var info))
        {
            _monitor = info.rcMonitor;
        }

        Native.GetWindowRect(_tray, out _trayRect);
        DisableSystemAutoHide();
    }

    /// <summary>
    /// The system auto-hide state is global and would add Explorer's slide animation; keep it off
    /// while active and restore the user's original state on exit.
    /// </summary>
    private void DisableSystemAutoHide()
    {
        int state = Native.GetTaskbarState(_tray);

        if (_settings.OriginalTaskbarState < 0)
        {
            _settings.OriginalTaskbarState = state;
            _settings.Save();
        }

        if ((state & Native.ABS_AUTOHIDE) != 0)
        {
            Native.SetTaskbarState(_tray, state & ~Native.ABS_AUTOHIDE);
        }

        // Earlier builds hid the window outright; make sure it is shown so the layered approach applies.
        if (!Native.IsWindowVisible(_tray))
        {
            Native.ShowWindow(_tray, Native.SW_SHOWNA);
        }
    }

    private void Watchdog()
    {
        if (_tray == IntPtr.Zero || !Native.IsWindow(_tray))
        {
            Acquire();
            if (_tray != IntPtr.Zero && !_revealed)
            {
                Conceal();
            }

            return;
        }

        if (!_revealed && !IsConcealed())
        {
            Conceal();
        }
    }

    private bool IsConcealed()
    {
        if ((Native.GetExStyle(_tray) & ManagedFlags) != ManagedFlags)
        {
            return false;
        }

        return Native.GetLayeredWindowAttributes(_tray, out _, out byte alpha, out _) && alpha == 0;
    }

    private void Conceal()
    {
        if (_tray == IntPtr.Zero)
        {
            return;
        }

        Native.SetExStyle(_tray, _originalExStyle | ManagedFlags);
        Native.SetLayeredWindowAttributes(_tray, 0, 0, Native.LWA_ALPHA);
        _revealed = false;
        _edgeSince = 0;
    }

    private void Reveal()
    {
        Native.SetLayeredWindowAttributes(_tray, 0, 255, Native.LWA_ALPHA);
        Native.SetExStyle(_tray, _originalExStyle);
        Native.RedrawWindow(_tray, IntPtr.Zero, IntPtr.Zero,
            Native.RDW_INVALIDATE | Native.RDW_ALLCHILDREN | Native.RDW_UPDATENOW);

        Native.GetWindowRect(_tray, out _trayRect);
        _revealed = true;
        _leaveSince = 0;
    }

    private void Restore()
    {
        if (_tray == IntPtr.Zero || !Native.IsWindow(_tray))
        {
            _tray = IntPtr.Zero;
            Acquire();
        }

        if (_tray == IntPtr.Zero)
        {
            return;
        }

        Reveal();
        _revealed = false;

        if (_settings.OriginalTaskbarState >= 0)
        {
            Native.SetTaskbarState(_tray, _settings.OriginalTaskbarState);
            _settings.OriginalTaskbarState = -1;
            _settings.Save();
        }
    }

    private bool IsFullscreen(IntPtr foreground)
    {
        if (foreground == IntPtr.Zero || DesktopClasses.Contains(GetClass(foreground)) || Native.IsZoomed(foreground))
        {
            return false;
        }

        return Native.GetWindowRect(foreground, out var rect) && rect.Covers(_monitor);
    }

    private string GetClass(IntPtr hwnd)
    {
        if (hwnd == _cachedWindow)
        {
            return _cachedClass;
        }

        _cachedWindow = hwnd;
        int length = hwnd == IntPtr.Zero ? 0 : Native.GetClassName(hwnd, _classBuffer, _classBuffer.Length);
        _cachedClass = length > 0 ? new string(_classBuffer, 0, length) : string.Empty;
        return _cachedClass;
    }
}
