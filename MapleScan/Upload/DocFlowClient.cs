using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MapleScan.Catalogue;
using MapleScan.Settings;

namespace MapleScan.Upload;

/// <summary>
/// HTTP client for the three MapleKiosk DocFlow endpoints MapleScan talks to:
/// <c>POST /api/docflow/desktop-scan</c>, <c>GET /api/docflow/desktop-scan/ping</c>,
/// and <c>GET /api/docflow/document-types</c>. Sends the shared API key in the
/// <c>X-Api-Key</c> header on every call.
/// </summary>
public sealed class DocFlowClient : IDisposable
{
    private const long MaxScanBytes = 25L * 1024L * 1024L;

    private readonly HttpClient _http;
    private readonly AppSettings _settings;

    public DocFlowClient(AppSettings settings)
    {
        _settings = settings;
        _http = new HttpClient
        {
            // Long enough for a 25 MB upload over a slow LAN; short enough that
            // a hung server doesn't lock the UI for minutes.
            Timeout = TimeSpan.FromSeconds(120),
        };
    }

    private string BaseUrl => (_settings.ServerUrl ?? "").TrimEnd('/');

    public async Task<PingResult> PingAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(BaseUrl))
            return new PingResult(false, "Server URL is empty.");

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/api/docflow/desktop-scan/ping");
            req.Headers.Add("X-Api-Key", _settings.ApiKey ?? "");
            using var rsp = await _http.SendAsync(req, ct);
            if (rsp.StatusCode == HttpStatusCode.Unauthorized)
                return new PingResult(false, "API key was rejected.");
            if (!rsp.IsSuccessStatusCode)
                return new PingResult(false, $"Server returned {(int)rsp.StatusCode} {rsp.ReasonPhrase}.");
            return new PingResult(true, "Connected.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new PingResult(false, "Server didn't respond in time.");
        }
        catch (HttpRequestException ex)
        {
            return new PingResult(false, $"Couldn't reach the server: {ex.Message}");
        }
        catch (Exception ex)
        {
            return new PingResult(false, ex.Message);
        }
    }

    /// <summary>
    /// Fetches the document-type catalogue. Pass the cached version stamp as
    /// <paramref name="ifNoneMatch"/> to short-circuit when the server says
    /// nothing changed.
    /// </summary>
    public async Task<CatalogueFetchResult> GetDocumentTypesAsync(string? ifNoneMatch, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(BaseUrl))
            return new CatalogueFetchResult(CatalogueFetchOutcome.Failed, null, "Server URL is empty.");

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/api/docflow/document-types");
            req.Headers.Add("X-Api-Key", _settings.ApiKey ?? "");
            if (!string.IsNullOrEmpty(ifNoneMatch))
                req.Headers.TryAddWithoutValidation("If-None-Match", $"\"{ifNoneMatch}\"");

            using var rsp = await _http.SendAsync(req, ct);

            if (rsp.StatusCode == HttpStatusCode.NotModified)
                return new CatalogueFetchResult(CatalogueFetchOutcome.Unchanged, null, "");
            if (rsp.StatusCode == HttpStatusCode.Unauthorized)
                return new CatalogueFetchResult(CatalogueFetchOutcome.Failed, null, "API key was rejected.");
            if (!rsp.IsSuccessStatusCode)
                return new CatalogueFetchResult(CatalogueFetchOutcome.Failed, null, $"Server returned {(int)rsp.StatusCode}.");

            var payload = await rsp.Content.ReadFromJsonAsync<CataloguePayload>(cancellationToken: ct)
                ?? throw new InvalidOperationException("Empty catalogue payload.");

            var cache = new DocumentTypeCache
            {
                Version = payload.Version ?? "",
                Entries = payload.Entries?.ToList() ?? new List<DocumentType>(),
                LastRefreshedUtc = DateTime.UtcNow,
            };
            return new CatalogueFetchResult(CatalogueFetchOutcome.Refreshed, cache, "");
        }
        catch (Exception ex)
        {
            return new CatalogueFetchResult(CatalogueFetchOutcome.Failed, null, ex.Message);
        }
    }

    /// <summary>
    /// Submits a scanned PDF. <paramref name="pdfPath"/> must point to a local
    /// file ≤25 MB; <paramref name="originatorEmail"/> is required (the server
    /// rejects empty values with 400).
    /// </summary>
    public async Task<UploadResult> UploadScanAsync(
        string pdfPath,
        string fileName,
        string originatorEmail,
        string originatorName,
        string declaredDocType,
        string notes,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(BaseUrl))
            return new UploadResult(false, null, null, "Server URL is empty.");

        var info = new FileInfo(pdfPath);
        if (!info.Exists)
            return new UploadResult(false, null, null, $"Local file '{pdfPath}' is missing.");
        if (info.Length > MaxScanBytes)
            return new UploadResult(false, null, null, $"PDF is larger than {MaxScanBytes / (1024 * 1024)} MB.");

        try
        {
            await using var fs = File.OpenRead(pdfPath);
            using var content = new MultipartFormDataContent();
            var fileContent = new StreamContent(fs);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            content.Add(fileContent, "file", fileName);
            content.Add(new StringContent(fileName),         "fileName");
            content.Add(new StringContent(originatorEmail),  "originatorEmail");
            content.Add(new StringContent(originatorName),   "originatorName");
            content.Add(new StringContent(declaredDocType),  "declaredDocType");
            content.Add(new StringContent(notes),            "notes");

            using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/api/docflow/desktop-scan")
            {
                Content = content,
            };
            req.Headers.Add("X-Api-Key", _settings.ApiKey ?? "");

            using var rsp = await _http.SendAsync(req, ct);

            if (rsp.StatusCode == HttpStatusCode.Unauthorized)
                return new UploadResult(false, null, null, "API key was rejected.");
            if (!rsp.IsSuccessStatusCode)
            {
                var body = await rsp.Content.ReadAsStringAsync(ct);
                return new UploadResult(false, null, null, $"Server returned {(int)rsp.StatusCode}: {body}");
            }

            var payload = await rsp.Content.ReadFromJsonAsync<UploadPayload>(cancellationToken: ct);
            return new UploadResult(true, payload?.DocumentId, payload?.TrackingUrl, "");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new UploadResult(false, null, null, "Upload timed out.");
        }
        catch (Exception ex)
        {
            return new UploadResult(false, null, null, ex.Message);
        }
    }

    public void Dispose() => _http.Dispose();

    public sealed record PingResult(bool Ok, string Message);
    public sealed record UploadResult(bool Ok, string? DocumentId, string? TrackingUrl, string Error);

    public enum CatalogueFetchOutcome { Refreshed, Unchanged, Failed }
    public sealed record CatalogueFetchResult(CatalogueFetchOutcome Outcome, DocumentTypeCache? Cache, string Error);

    private sealed class CataloguePayload
    {
        public string? Version { get; set; }
        public DocumentType[]? Entries { get; set; }
    }

    private sealed class UploadPayload
    {
        public string? DocumentId { get; set; }
        public string? TrackingUrl { get; set; }
    }
}
