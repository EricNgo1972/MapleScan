# MapleScan

Desktop scanner bridge for **MapleKiosk DocFlow**. Lets staff with a TWAIN/WIA
scanner attached to their PC capture a multi-page document, review it on
screen, and submit it to DocFlow with one click — same destination as
"Upload doc" and "Mobile capture" in DocFlow itself, just initiated from a
desk instead of a browser.

- One Windows-only `.exe`, no install required
- Talks to MapleKiosk over plain HTTP/HTTPS with a shared API key
- Stitches multi-page scans into a single PDF locally (PdfSharpCore)
- Caches the document-type list locally; works offline once configured

## For end users

### 1. Install

Download `MapleScan-{version}.exe` from your MapleKiosk download site and
double-click it. There is no installer — the file is a self-contained
executable. Settings live under `%APPDATA%\MapleScan\` and survive upgrades.

### 2. Configure (once per PC)

Get the **Server URL** and **API key** from your administrator — they live in
the MapleKiosk DocFlow admin area at `/docflow/desktop-scanner`.

In MapleScan: click **Settings** in the toolbar, paste both values, optionally
fill in your name and email as scan defaults, then click **Test connection**.
A green "Connected." message means you're done.

Click **Refresh document types** to pull the catalogue from the server. The
list is cached locally so it works even if the server is briefly unreachable.

### 3. Scan a document

1. **Scan** — captures the first page from your default scanner (also the
   "start over" button — clears any pages already in flight).
2. **Add page** / **Remove** — append additional pages or drop a bad one.
3. **Move up** / **Move down** — reorder pages in the strip on the left.
4. Pick a **Document type** if you know it; otherwise leave it on
   *Auto-detect* and the server's classifier picks one.
5. Fill in **Originator email** (required) and **Notes** if relevant.
6. **Upload** — MapleScan stitches the pages into a PDF and posts it to
   DocFlow. On success it shows the document ID and a clickable tracking
   link.
   If the upload fails, MapleScan saves the PDF to its local outbox and keeps
   retrying in the background the next time the app is open.
7. **Outbox** — review pending uploads, retry a selected document immediately,
   open its PDF, or remove it from the retry queue.

### Scan bills straight to PDF (no upload)

Use this to digitise a stack of bills locally — no server or originator email
needed.

1. **Scan** every page of the first bill (one click per page).
2. **Save PDF** — writes those pages as one multi-page PDF named
   `Bill-yyyy-MM-dd-HHmmss.pdf` and clears the strip.
3. Repeat for the next bill. Click **Open PDF folder** to see the files.

PDFs go to `Documents\MapleScan` unless you choose another folder under
**Settings → Save PDF folder**.

### Troubleshooting

| Symptom | Most likely cause |
|---|---|
| `No WIA scanner was found.` | Scanner not powered on, USB unplugged, or driver not installed. |
| `API key was rejected.` | Key was rotated on the server. Open DocFlow → Desktop scanner setup, copy the new key, paste it into MapleScan → Settings. |
| `Couldn't reach the server` | Wrong **Server URL**, machine offline, or firewall blocking outbound HTTP. |
| Upload failed and was saved to the outbox | MapleScan kept the scanned PDF locally and will retry with the current Settings every 30 seconds while open. |
| Upload returns 400 "originatorEmail is required" | Fill the **Originator email** field; the server rejects empty values. |
| Document types dropdown is empty | First-time launch with no server connection — finish Settings first, click **Refresh document types**, the list will populate. |

Logs aren't written to disk in v1; if something misbehaves, screenshot the
status bar at the bottom of the form and send it to your admin.

## For developers

### Repository layout

```
spc-maplescan/
├── MapleScan/                    .NET 8 WinForms app (net8.0-windows)
│   ├── Catalogue/                local document-type cache
│   ├── Images/                   embedded SVG icons + maple.ico
│   ├── Pdf/PdfMerger.cs          JPEG list -> PDF (PdfSharpCore)
│   ├── Scanning/                 WIA scanner driver + per-session page list
│   ├── Settings/                 AppSettings POCO + JSON store
│   ├── UI/                       SVG -> Bitmap loader, programmatic glyph icons
│   ├── Upload/DocFlowClient.cs   HttpClient wrapper for the three endpoints
│   ├── MainForm.cs               toolbar / thumbnails / preview / metadata
│   └── SettingsForm.cs           server URL, API key, defaults
├── MapleScan.sln
├── publish.ps1                   build script (PowerShell)
├── publish.cmd                   one-click wrapper for publish.ps1
└── README.md
```

### Build (dev)

```pwsh
dotnet build MapleScan/MapleScan.csproj
dotnet run   --project MapleScan
```

Targets `net8.0-windows`; only Windows is supported (the WIA driver is COM
interop). Requires the .NET 8 SDK locally.

### Publish a release

```cmd
publish.cmd
```

Produces `dist\MapleScan-{version}.exe` (~70 MB self-contained) and prints
its size + SHA-256. Bump `<Version>` in `MapleScan/MapleScan.csproj` to stamp
a new filename.

The script wraps:

```pwsh
dotnet publish MapleScan/MapleScan.csproj `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=embedded
```

Trimming is intentionally off — WinForms and Svg.NET both rely on reflection
that trimming silently breaks.

### Server contract

MapleScan talks to three endpoints on the MapleKiosk server. All require an
`X-Api-Key` header matching `DesktopScanSettings.ApiKey`.

| Method | Path | Purpose |
|---|---|---|
| `GET`  | `/api/docflow/desktop-scan/ping` | Test-Connection target. Returns `{ ok, serverVersion }`. |
| `GET`  | `/api/docflow/document-types` | Catalogue with `version` ETag. Supports `If-None-Match` for cheap refresh. |
| `POST` | `/api/docflow/desktop-scan` | Multipart upload (`file`, `fileName`, `originatorEmail`, `originatorName`, `declaredDocType`, `notes`). Returns `{ documentId, trackingUrl }`. |

Server-side ingestion lands as `DocumentSourceType.Scan` and goes through the
same pipeline as uploads and mobile photos.

### Configuration files

| File | Purpose |
|---|---|
| `%APPDATA%\MapleScan\settings.json` | Server URL, API key, default originator |
| `%APPDATA%\MapleScan\document-types.json` | Cached catalogue + version stamp |
| `%APPDATA%\MapleScan\outbox\*.json` / `*.pdf` | Pending scans waiting for retry |

Both are plain JSON; safe to inspect or hand-edit.

## License

Internal SPC — same terms as MapleKiosk.
