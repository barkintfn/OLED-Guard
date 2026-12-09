namespace OledGuard;

/// <summary>
/// Counts active usage minutes on the display and signals when a Pixel Clean
/// reminder is due. The MO32U24 needs at least 4 hours of use before Pixel Clean
/// can run, and runs it after the monitor has been in standby for about 1 hour.
/// A display-off period longer than that resets the counter.
/// </summary>
internal sealed class UsageTracker
{
    private const long SampleIntervalMs = 60_000;
    private const uint ActiveIdleLimitMs = 120_000;
    private const int ReminderMinutes = 240;
    private const long ResetAfterOffMs = 70 * 60_000;
    private const int SaveEveryMinutes = 10;

    private readonly AppSettings _settings;
    private long _nextSample;
    private long _displayOffSince;

    public UsageTracker(AppSettings settings)
    {
        _settings = settings;
        _nextSample = Environment.TickCount64 + SampleIntervalMs;
    }

    public TimeSpan Usage => TimeSpan.FromMinutes(_settings.ActiveMinutes);

    /// <summary>Returns true once when the reminder should be shown.</summary>
    public bool Sample(long now)
    {
        if (now < _nextSample)
        {
            return false;
        }

        _nextSample = now + SampleIntervalMs;

        if (Native.GetIdleMilliseconds() > ActiveIdleLimitMs)
        {
            return false;
        }

        _settings.ActiveMinutes++;

        if (_settings.PixelCleanReminder && !_settings.ReminderShown && _settings.ActiveMinutes >= ReminderMinutes)
        {
            _settings.ReminderShown = true;
            _settings.Save();
            return true;
        }

        if (_settings.ActiveMinutes % SaveEveryMinutes == 0)
        {
            _settings.Save();
        }

        return false;
    }

    public void OnDisplayOff(long now) => _displayOffSince = now;

    public void OnDisplayOn(long now)
    {
        if (_displayOffSince != 0 && now - _displayOffSince >= ResetAfterOffMs)
        {
            Reset();
        }

        _displayOffSince = 0;
        _nextSample = now + SampleIntervalMs;
    }

    public void Reset()
    {
        _settings.ActiveMinutes = 0;
        _settings.ReminderShown = false;
        _settings.Save();
    }
}
