namespace OledGuard;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, @"Local\OledGuard.SingleInstance", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        using var context = new TrayContext();

        // Never leave the user without a taskbar if something goes wrong.
        Application.ThreadException += (_, _) =>
        {
            context.EmergencyRestore();
            Application.Exit();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, _) => context.EmergencyRestore();

        Application.Run(context);
    }
}
