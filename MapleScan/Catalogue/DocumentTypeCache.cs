using System.Text.Json;

namespace MapleScan.Catalogue;

/// <summary>
/// Local cache of the document-type catalogue, persisted next to settings as
/// <c>%APPDATA%\MapleScan\document-types.json</c>. Carries the server's
/// version stamp so refresh requests can use <c>If-None-Match</c> and the
/// dropdown stays usable when the server is offline.
/// </summary>
public sealed class DocumentTypeCache
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    public string Version { get; set; } = "";
    public DateTime LastRefreshedUtc { get; set; }
    public List<DocumentType> Entries { get; set; } = new();

    public static string FilePath
    {
        get
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var folder = Path.Combine(appData, "MapleScan");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, "document-types.json");
        }
    }

    public static DocumentTypeCache Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new DocumentTypeCache();
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<DocumentTypeCache>(json, JsonOpts) ?? new DocumentTypeCache();
        }
        catch
        {
            return new DocumentTypeCache();
        }
    }

    public void Save()
    {
        var json = JsonSerializer.Serialize(this, JsonOpts);
        File.WriteAllText(FilePath, json);
    }
}
