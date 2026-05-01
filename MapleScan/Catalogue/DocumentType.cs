namespace MapleScan.Catalogue;

/// <summary>
/// Server-supplied document-type entry. Wire-compatible with the JSON shape
/// returned by <c>GET /api/docflow/document-types</c>.
/// </summary>
public sealed class DocumentType
{
    public string DocType { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public override string ToString() => DisplayName;
}
