using System.Text.Json;

namespace MapleScan.Upload;

/// <summary>
/// File-backed outbox for scans that could not be uploaded immediately.
/// </summary>
public sealed class OutboxStore
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    public OutboxStore()
    {
        Directory.CreateDirectory(FolderPath);
    }

    public static string FolderPath
    {
        get
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "MapleScan", "outbox");
        }
    }

    public OutboxItem Enqueue(
        string sourcePdfPath,
        string fileName,
        string originatorEmail,
        string originatorName,
        string declaredDocType,
        string notes)
    {
        if (!File.Exists(sourcePdfPath))
            throw new FileNotFoundException("The generated PDF was not found.", sourcePdfPath);

        Directory.CreateDirectory(FolderPath);

        var id = Guid.NewGuid().ToString("N");
        var pdfPath = Path.Combine(FolderPath, $"{id}.pdf");
        File.Copy(sourcePdfPath, pdfPath, overwrite: false);

        var item = new OutboxItem
        {
            Id = id,
            FileName = fileName,
            PdfPath = pdfPath,
            OriginatorEmail = originatorEmail,
            OriginatorName = originatorName,
            DeclaredDocType = declaredDocType,
            Notes = notes,
            CreatedUtc = DateTime.UtcNow,
            NextAttemptUtc = DateTime.UtcNow,
        };

        Save(item);
        return item;
    }

    public List<OutboxItem> LoadAll()
    {
        Directory.CreateDirectory(FolderPath);
        var items = new List<OutboxItem>();

        foreach (var manifestPath in Directory.EnumerateFiles(FolderPath, "*.json"))
        {
            try
            {
                var json = File.ReadAllText(manifestPath);
                var item = JsonSerializer.Deserialize<OutboxItem>(json, JsonOpts);
                if (item is null || string.IsNullOrWhiteSpace(item.Id)) continue;
                if (string.IsNullOrWhiteSpace(item.PdfPath))
                    item.PdfPath = Path.Combine(FolderPath, $"{item.Id}.pdf");
                items.Add(item);
            }
            catch
            {
                // A malformed manifest should not block other pending uploads.
            }
        }

        return items
            .OrderBy(i => i.NextAttemptUtc)
            .ThenBy(i => i.CreatedUtc)
            .ToList();
    }

    public int CountPending() => LoadAll().Count;

    public void MarkFailed(OutboxItem item, string error)
    {
        item.AttemptCount++;
        item.LastAttemptUtc = DateTime.UtcNow;
        item.LastError = error;
        item.NextAttemptUtc = DateTime.UtcNow.Add(DelayForAttempt(item.AttemptCount));
        Save(item);
    }

    public void Remove(OutboxItem item)
    {
        TryDelete(ManifestPath(item.Id));
        TryDelete(item.PdfPath);
    }

    private static TimeSpan DelayForAttempt(int attemptCount)
    {
        var minutes = attemptCount switch
        {
            <= 1 => 1,
            2 => 2,
            3 => 5,
            4 => 10,
            5 => 15,
            _ => 30,
        };
        return TimeSpan.FromMinutes(minutes);
    }

    private static void Save(OutboxItem item)
    {
        Directory.CreateDirectory(FolderPath);
        var path = ManifestPath(item.Id);
        var tempPath = $"{path}.tmp";
        var json = JsonSerializer.Serialize(item, JsonOpts);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, path, overwrite: true);
    }

    private static string ManifestPath(string id) => Path.Combine(FolderPath, $"{id}.json");

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Best effort cleanup; a future retry or app restart can recover.
        }
    }
}
