using System.Text.Json;

namespace OledGuard;

internal sealed class AppSettings
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OledGuard");

    private static readonly string FilePath = Path.Combine(Folder, "settings.json");

    // Settings location used before the rename to OLED Guard; read once if no new settings exist.
    private static readonly string LegacyFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OledTaskbar", "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public bool Enabled { get; set; } = true;
    public int ShowDelayMs { get; set; }
    public int HideDelayMs { get; set; } = 400;
    public bool SuppressInFullscreen { get; set; } = true;
    public bool PixelCleanReminder { get; set; } = true;
    public int ActiveMinutes { get; set; }
    public bool ReminderShown { get; set; }
    public int OriginalTaskbarState { get; set; } = -1;
    public bool BlackoutEnabled { get; set; } = true;
    public int BlackoutMinutes { get; set; } = 2;
    public bool BlackoutAllMonitors { get; set; } = true;
    public bool BlackoutSkipFullscreen { get; set; } = true;
    public int MonitorOffMinutes { get; set; }

    public static AppSettings Load()
    {
        try
        {
            string path = File.Exists(FilePath) ? FilePath : LegacyFilePath;
            if (File.Exists(path))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions) ?? new AppSettings();
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(temp, FilePath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
