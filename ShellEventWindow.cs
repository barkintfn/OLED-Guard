using System.Runtime.InteropServices;

namespace OledGuard;

/// <summary>
/// Hidden top-level window that receives shell broadcasts.
/// Top-level (not message-only) is required: TaskbarCreated and WM_DISPLAYCHANGE are broadcast messages.
/// </summary>
internal sealed class ShellEventWindow : NativeWindow, IDisposable
{
    private readonly uint _taskbarCreatedMessage;
    private readonly IntPtr _powerNotification;
    private readonly bool _sessionRegistered;

    public event Action<ShellEvent>? ShellEventRaised;
    public event Action<bool>? DisplayPowerChanged;

    public ShellEventWindow()
    {
        CreateHandle(new CreateParams { Caption = "OledGuard.Events" });

        _taskbarCreatedMessage = Native.RegisterWindowMessage("TaskbarCreated");
        _sessionRegistered = Native.WTSRegisterSessionNotification(Handle, Native.NOTIFY_FOR_THIS_SESSION);

        var guid = Native.GUID_CONSOLE_DISPLAY_STATE;
        _powerNotification = Native.RegisterPowerSettingNotification(Handle, ref guid, Native.DEVICE_NOTIFY_WINDOW_HANDLE);
    }

    protected override void WndProc(ref Message m)
    {
        if (_taskbarCreatedMessage != 0 && m.Msg == (int)_taskbarCreatedMessage)
        {
            ShellEventRaised?.Invoke(ShellEvent.ExplorerRestarted);
        }
        else
        {
            switch (m.Msg)
            {
                case Native.WM_DISPLAYCHANGE:
                    ShellEventRaised?.Invoke(ShellEvent.DisplayChanged);
                    break;

                case Native.WM_WTSSESSION_CHANGE:
                    int reason = (int)m.WParam;
                    if (reason is Native.WTS_SESSION_UNLOCK or Native.WTS_SESSION_LOGON or Native.WTS_CONSOLE_CONNECT)
                    {
                        ShellEventRaised?.Invoke(ShellEvent.SessionUnlocked);
                    }
                    break;

                case Native.WM_POWERBROADCAST:
                    HandlePower(ref m);
                    break;
            }
        }

        base.WndProc(ref m);
    }

    private void HandlePower(ref Message m)
    {
        int type = (int)m.WParam;

        if (type == Native.PBT_APMRESUMEAUTOMATIC)
        {
            ShellEventRaised?.Invoke(ShellEvent.Resumed);
            return;
        }

        if (type != Native.PBT_POWERSETTINGCHANGE || m.LParam == IntPtr.Zero)
        {
            return;
        }

        var setting = Marshal.PtrToStructure<Native.POWERBROADCAST_SETTING>(m.LParam);
        if (setting.PowerSetting == Native.GUID_CONSOLE_DISPLAY_STATE)
        {
            // 0 = off, 1 = on, 2 = dimmed
            DisplayPowerChanged?.Invoke(setting.Data != 0);
        }
    }

    public void Dispose()
    {
        if (_powerNotification != IntPtr.Zero)
        {
            Native.UnregisterPowerSettingNotification(_powerNotification);
        }

        if (_sessionRegistered)
        {
            Native.WTSUnRegisterSessionNotification(Handle);
        }

        DestroyHandle();
    }
}

internal enum ShellEvent
{
    ExplorerRestarted,
    DisplayChanged,
    SessionUnlocked,
    Resumed
}
