using System.Text.Json;

namespace MapleScan.Settings;

/// <summary>
/// Loads / saves <see cref="AppSettings"/> as a single JSON file under
/// <c>%APPDATA%\MapleScan\settings.json</c>. Returns a new <see cref="AppSettings"/>
/// with empty fields if the file is missing or malformed — staff finish setup
/// from the SettingsForm on first run rather than seeing a crash.
/// </summary>
public static class JsonSettingsStore
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    public static string FilePath
    {
        get
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var folder = Path.Combine(appData, "MapleScan");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, "settings.json");
        }
    }

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppSettings();
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOpts) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        var json = JsonSerializer.Serialize(settings, JsonOpts);
        File.WriteAllText(FilePath, json);
    }
}
