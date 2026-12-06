namespace MapleScan.Settings;

/// <summary>
/// Per-machine MapleScan configuration. Persisted as JSON at
/// <c>%APPDATA%\MapleScan\settings.json</c>.
/// </summary>
public sealed class AppSettings
{
    /// <summary>Base URL of the MapleKiosk server (e.g. <c>https://kiosk.example.com</c>). No trailing slash.</summary>
    public string ServerUrl { get; set; } = "";

    /// <summary>Shared secret pasted from the DocFlow Desktop scanner setup page.</summary>
    public string ApiKey { get; set; } = "";

    /// <summary>Pre-fills the Originator name on every scan; staff can still override per-scan.</summary>
    public string DefaultOriginatorName { get; set; } = "";

    /// <summary>Pre-fills the Originator email on every scan.</summary>
    public string DefaultOriginatorEmail { get; set; } = "";

    /// <summary>
    /// Folder that "Save PDF" writes to. Empty means the default,
    /// <c>Documents\MapleScan</c> — see <see cref="ResolvePdfOutputFolder"/>.
    /// </summary>
    public string PdfOutputFolder { get; set; } = "";

    public static string DefaultPdfOutputFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MapleScan");

    public string ResolvePdfOutputFolder() =>
        string.IsNullOrWhiteSpace(PdfOutputFolder) ? DefaultPdfOutputFolder : PdfOutputFolder;

    /// <summary>Per-window size and position, keyed by form name.</summary>
    public Dictionary<string, WindowPlacement> WindowPlacements { get; set; } = new();
}

public sealed class WindowPlacement
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Maximized { get; set; }
}
