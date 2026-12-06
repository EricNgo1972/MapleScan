namespace MapleScan.Upload;

/// <summary>
/// Durable upload work item. The PDF lives beside the JSON manifest under the
/// MapleScan outbox folder so retries survive app restarts.
/// </summary>
public sealed class OutboxItem
{
    public string Id { get; set; } = "";
    public string FileName { get; set; } = "";
    public string PdfPath { get; set; } = "";
    public string OriginatorEmail { get; set; } = "";
    public string OriginatorName { get; set; } = "";
    public string DeclaredDocType { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public DateTime NextAttemptUtc { get; set; }
    public DateTime? LastAttemptUtc { get; set; }
    public int AttemptCount { get; set; }
    public string LastError { get; set; } = "";
}
