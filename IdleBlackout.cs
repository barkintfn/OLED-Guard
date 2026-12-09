namespace OledGuard;

/// <summary>
/// Replaces Windows' "turn off display" timeout. After the idle timeout, black topmost windows cover
/// the monitors. On OLED, black pixels are off, so the panel rests exactly as if it were turned off,
/// but the monitors never leave the signal: no DisplayPort hot-plug, no display re-detection on
/// wake, and no monitor USB hub or monitor audio device dropping out.
///
/// Any keyboard or mouse input removes the overlay instantly. The overlay is skipped while a process
/// holds a display-required request (video playback) and, optionally, while a fullscreen app is in front.
/// An optional long timeout sends a real monitor-off command afterwards, so the monitors can still
/// reach standby (and Pixel Clean) when the PC is left alone for a long time.
/// </summary>
internal sealed class IdleBlackout : IDisposable
{
    private const long ConditionCheckIntervalMs = 1000;

    private readonly AppSettings _settings;
    private readonly List<BlackoutForm> _forms = new();

    private uint _inputStamp;
    private long _shownAt;
    private long _nextConditionCheck;
    private bool _monitorsOff;

    public IdleBlackout(AppSettings settings)
    {
        _settings = settings;
    }

    public bool IsShown => _forms.Count > 0;

    public void Tick(long now)
    {
        if (IsShown)
        {
            if (Native.GetLastInputTime() != _inputStamp)
            {
                Hide();
                return;
            }

            if (!_monitorsOff && _settings.MonitorOffMinutes > 0 &&
                now - _shownAt >= _settings.MonitorOffMinutes * 60_000L)
            {
                _monitorsOff = true;
                Native.SendMessage(_forms[0].Handle, Native.WM_SYSCOMMAND,
                    (IntPtr)Native.SC_MONITORPOWER, (IntPtr)Native.MONITOR_OFF);
            }

            return;
        }

        if (!_settings.BlackoutEnabled || Native.GetIdleMilliseconds() < _settings.BlackoutMinutes * 60_000L)
        {
            return;
        }

        // Idle threshold reached; the remaining checks are heavier, run them at most once per second.
        if (now < _nextConditionCheck)
        {
            return;
        }

        _nextConditionCheck = now + ConditionCheckIntervalMs;

        if (Native.IsDisplayRequired())
        {
            return;
        }

        if (_settings.BlackoutSkipFullscreen && IsForegroundFullscreen())
        {
            return;
        }

        Show(now);
    }

    public void Show(long now)
    {
        if (IsShown)
        {
            return;
        }

        foreach (Screen screen in Screen.AllScreens)
        {
            if (!_settings.BlackoutAllMonitors && !screen.Primary)
            {
                continue;
            }

            var form = new BlackoutForm();
            form.Cover(screen.Bounds);
            _forms.Add(form);
        }

        _inputStamp = Native.GetLastInputTime();
        _shownAt = now;
        _monitorsOff = false;
    }

    public void Hide()
    {
        for (int i = 0; i < _forms.Count; i++)
        {
            _forms[i].Close();
            _forms[i].Dispose();
        }

        _forms.Clear();
        _monitorsOff = false;
    }

    public void Dispose() => Hide();

    private static bool IsForegroundFullscreen()
    {
        IntPtr foreground = Native.GetForegroundWindow();
        if (foreground == IntPtr.Zero || Native.IsZoomed(foreground) || !Native.GetWindowRect(foreground, out var rect))
        {
            return false;
        }

        IntPtr monitor = Native.MonitorFromWindow(foreground, Native.MONITOR_DEFAULTTOPRIMARY);
        if (!Native.TryGetMonitorInfo(monitor, out var info) || !rect.Covers(info.rcMonitor))
        {
            return false;
        }

        // The desktop window covers the monitor too; exclude it.
        var buffer = new char[16];
        int length = Native.GetClassName(foreground, buffer, buffer.Length);
        string cls = new(buffer, 0, length);
        return cls is not ("Progman" or "WorkerW");
    }

    private sealed class BlackoutForm : Form
    {
        public BlackoutForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            BackColor = Color.Black;
            TopMost = true;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        /// <summary>Uses physical pixel bounds directly so mixed-DPI monitors are covered exactly.</summary>
        public void Cover(Rectangle bounds)
        {
            Show();
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        }

        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(Color.Black);

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case Native.WM_SETCURSOR:
                    // Hide the cursor over the overlay so it does not sit as a static bright sprite.
                    Native.SetCursor(IntPtr.Zero);
                    m.Result = (IntPtr)1;
                    return;

                case Native.WM_MOUSEACTIVATE:
                    m.Result = (IntPtr)Native.MA_NOACTIVATE;
                    return;

                case Native.WM_DPICHANGED:
                    // Keep the exact physical bounds set in Cover.
                    m.Result = IntPtr.Zero;
                    return;
            }

            base.WndProc(ref m);
        }
    }
}
