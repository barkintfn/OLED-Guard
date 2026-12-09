using System.Drawing.Drawing2D;

namespace OledGuard;

internal sealed class TrayContext : ApplicationContext
{
    private const int TickIntervalMs = 50;

    private static readonly int[] ShowDelays = { 0, 100, 250, 500 };
    private static readonly int[] HideDelays = { 0, 200, 400, 800, 1500 };
    private static readonly int[] BlackoutTimeouts = { 1, 2, 3, 5, 10, 15 };
    private static readonly int[] MonitorOffTimeouts = { 0, 15, 30, 60 };

    private readonly AppSettings _settings;
    private readonly TaskbarController _taskbar;
    private readonly UsageTracker _usage;
    private readonly IdleBlackout _blackout;
    private readonly ShellEventWindow _events;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _activeIcon;
    private readonly Icon _inactiveIcon;

    private readonly ToolStripMenuItem _enabledItem;
    private readonly ToolStripMenuItem _usageItem;
    private bool _disposed;

    public TrayContext()
    {
        _settings = AppSettings.Load();
        _taskbar = new TaskbarController(_settings);
        _usage = new UsageTracker(_settings);
        _blackout = new IdleBlackout(_settings);

        _activeIcon = CreateIcon(true);
        _inactiveIcon = CreateIcon(false);

        _enabledItem = new ToolStripMenuItem("Hide taskbar on OLED", null, (_, _) => ToggleEnabled())
        {
            Checked = _settings.Enabled
        };
        _usageItem = new ToolStripMenuItem { Enabled = false };

        _notifyIcon = new NotifyIcon
        {
            Icon = _settings.Enabled ? _activeIcon : _inactiveIcon,
            Text = "OLED Guard",
            ContextMenuStrip = BuildMenu(),
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => ToggleEnabled();

        _events = new ShellEventWindow();
        _events.ShellEventRaised += OnShellEvent;
        _events.DisplayPowerChanged += OnDisplayPowerChanged;

        _timer = new System.Windows.Forms.Timer { Interval = TickIntervalMs };
        _timer.Tick += OnTick;
        _timer.Start();

        Application.ApplicationExit += (_, _) => Shutdown();

        if (_settings.Enabled)
        {
            _taskbar.Activate();
        }
    }

    public void EmergencyRestore() => _taskbar.Deactivate();

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Opening += (_, _) => _usageItem.Text = FormatUsage();

        var fullscreenItem = new ToolStripMenuItem("Do not show over fullscreen apps")
        {
            Checked = _settings.SuppressInFullscreen,
            CheckOnClick = true
        };
        fullscreenItem.CheckedChanged += (_, _) =>
        {
            _settings.SuppressInFullscreen = fullscreenItem.Checked;
            _settings.Save();
        };

        var reminderItem = new ToolStripMenuItem("Pixel Clean reminder")
        {
            Checked = _settings.PixelCleanReminder,
            CheckOnClick = true
        };
        reminderItem.CheckedChanged += (_, _) =>
        {
            _settings.PixelCleanReminder = reminderItem.Checked;
            _settings.Save();
        };

        var startupItem = new ToolStripMenuItem("Start with Windows")
        {
            Checked = StartupManager.IsEnabled,
            CheckOnClick = true
        };
        startupItem.CheckedChanged += (_, _) => StartupManager.SetEnabled(startupItem.Checked);

        menu.Items.Add(_enabledItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(BuildDelayMenu("Show delay", ShowDelays, () => _settings.ShowDelayMs, v => _settings.ShowDelayMs = v));
        menu.Items.Add(BuildDelayMenu("Hide delay", HideDelays, () => _settings.HideDelayMs, v => _settings.HideDelayMs = v));
        menu.Items.Add(fullscreenItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(BuildBlackoutMenu());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(reminderItem);
        menu.Items.Add(_usageItem);
        menu.Items.Add(new ToolStripMenuItem("Reset usage counter", null, (_, _) => _usage.Reset()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(startupItem);
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitThread()));
        return menu;
    }

    private ToolStripMenuItem BuildBlackoutMenu()
    {
        var parent = new ToolStripMenuItem("Idle blackout");

        parent.DropDownItems.Add(CreateToggle("Enabled", () => _settings.BlackoutEnabled, v =>
        {
            _settings.BlackoutEnabled = v;
            if (!v)
            {
                _blackout.Hide();
            }
        }));
        parent.DropDownItems.Add(BuildChoiceMenu("Black out after", BlackoutTimeouts,
            v => $"{v} min", () => _settings.BlackoutMinutes, v => _settings.BlackoutMinutes = v));
        parent.DropDownItems.Add(BuildChoiceMenu("Turn monitors off after blackout", MonitorOffTimeouts,
            v => v == 0 ? "Never" : $"{v} min", () => _settings.MonitorOffMinutes, v => _settings.MonitorOffMinutes = v));
        parent.DropDownItems.Add(CreateToggle("Black out all monitors", () => _settings.BlackoutAllMonitors,
            v => _settings.BlackoutAllMonitors = v));
        parent.DropDownItems.Add(CreateToggle("Skip while a fullscreen app is in front", () => _settings.BlackoutSkipFullscreen,
            v => _settings.BlackoutSkipFullscreen = v));
        parent.DropDownItems.Add(new ToolStripSeparator());
        parent.DropDownItems.Add(new ToolStripMenuItem("Black out now", null,
            (_, _) => _blackout.Show(Environment.TickCount64)));
        return parent;
    }

    private ToolStripMenuItem CreateToggle(string text, Func<bool> getter, Action<bool> setter)
    {
        var item = new ToolStripMenuItem(text) { Checked = getter(), CheckOnClick = true };
        item.CheckedChanged += (_, _) =>
        {
            setter(item.Checked);
            _settings.Save();
        };
        return item;
    }

    private ToolStripMenuItem BuildDelayMenu(string title, int[] values, Func<int> getter, Action<int> setter) =>
        BuildChoiceMenu(title, values, v => $"{v} ms", getter, setter);

    private ToolStripMenuItem BuildChoiceMenu(string title, int[] values, Func<int, string> format, Func<int> getter, Action<int> setter)
    {
        var parent = new ToolStripMenuItem(title);

        foreach (int value in values)
        {
            var item = new ToolStripMenuItem(format(value)) { Tag = value };
            item.Click += (_, _) =>
            {
                setter(value);
                _settings.Save();
            };
            parent.DropDownItems.Add(item);
        }

        parent.DropDownOpening += (_, _) =>
        {
            int current = getter();
            foreach (ToolStripMenuItem item in parent.DropDownItems)
            {
                item.Checked = (int)item.Tag! == current;
            }
        };

        return parent;
    }

    private void ToggleEnabled()
    {
        _settings.Enabled = !_settings.Enabled;
        _settings.Save();

        _enabledItem.Checked = _settings.Enabled;
        _notifyIcon.Icon = _settings.Enabled ? _activeIcon : _inactiveIcon;

        if (_settings.Enabled)
        {
            _taskbar.Activate();
        }
        else
        {
            _taskbar.Deactivate();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _taskbar.Tick();
        _blackout.Tick(Environment.TickCount64);

        if (_usage.Sample(Environment.TickCount64))
        {
            _notifyIcon.ShowBalloonTip(
                10_000,
                "Pixel Clean",
                "4 hours of use reached. Turn the monitor off or let it sleep so Pixel Clean can run.",
                ToolTipIcon.Info);
        }
    }

    private void OnShellEvent(ShellEvent shellEvent)
    {
        int delay = shellEvent switch
        {
            ShellEvent.ExplorerRestarted => 750,
            ShellEvent.SessionUnlocked => 300,
            ShellEvent.DisplayChanged => 1000,
            ShellEvent.Resumed => 1500,
            _ => 500
        };

        _taskbar.ScheduleReapply(delay);
    }

    private void OnDisplayPowerChanged(bool on)
    {
        long now = Environment.TickCount64;

        if (on)
        {
            _usage.OnDisplayOn(now);
            _timer.Start();
            _taskbar.ScheduleReapply(500);
        }
        else
        {
            _usage.OnDisplayOff(now);
            _timer.Stop();
        }
    }

    private string FormatUsage()
    {
        var usage = _usage.Usage;
        return $"Usage since last Pixel Clean: {(int)usage.TotalHours}h {usage.Minutes:00}m";
    }

    private void Shutdown()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        _blackout.Dispose();
        _taskbar.Dispose();
        _settings.Save();
        _events.Dispose();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _activeIcon.Dispose();
        _inactiveIcon.Dispose();
        _timer.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Shutdown();
        }

        base.Dispose(disposing);
    }

    private static Icon CreateIcon(bool active)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var frame = new Pen(Color.White, 2.5f);
            g.DrawRectangle(frame, 3, 5, 26, 19);

            using var bar = new SolidBrush(active ? Color.FromArgb(0, 200, 255) : Color.FromArgb(110, 110, 110));
            g.FillRectangle(bar, 6, 19, 20, 3);

            g.FillRectangle(Brushes.White, 12, 27, 8, 2);
        }

        IntPtr handle = bitmap.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(handle);
            return (Icon)temp.Clone();
        }
        finally
        {
            Native.DestroyIcon(handle);
        }
    }
}
