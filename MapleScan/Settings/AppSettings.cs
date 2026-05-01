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
}
