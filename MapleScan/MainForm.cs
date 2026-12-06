using System.Diagnostics;
using System.Runtime.Versioning;
using MapleScan.Catalogue;
using MapleScan.Pdf;
using MapleScan.Scanning;
using MapleScan.Settings;
using MapleScan.UI;
using MapleScan.Upload;

namespace MapleScan;

[SupportedOSPlatform("windows")]
public sealed class MainForm : Form
{
    private static readonly Font UiFont = new("Segoe UI", 10F);
    private static readonly Font LabelFont = new("Segoe UI", 10F, FontStyle.Bold);
    private const int RightPanelWidth = 420;

    private AppSettings _settings;
    private DocumentTypeCache _catalogue;
    private ScanSession? _session;
    private readonly OutboxStore _outbox = new();
    private readonly SemaphoreSlim _outboxRetryGate = new(1, 1);
    private readonly System.Windows.Forms.Timer _outboxRetryTimer = new() { Interval = 30_000 };

    private readonly IScanDevice _scanner = new WiaScanDevice();

    // Top toolbar
    private readonly ToolStrip _toolbar = new();
    private readonly ToolStripButton _btnScan = new("Scan");
    private readonly ToolStripButton _btnRemove = new("Remove");
    private readonly ToolStripButton _btnUp = new("Move up");
    private readonly ToolStripButton _btnDown = new("Move down");
    private readonly ToolStripButton _btnSettings = new("Settings");
    private readonly ToolStripButton _btnAbout = new("About");

    // Pages strip + preview
    private readonly ListView _pagesList = new();
    private readonly ImageList _thumbs = new();
    private readonly PictureBox _preview = new();

    // Metadata
    private readonly ComboBox _docTypeBox = new();
    private readonly TextBox _originatorName = new();
    private readonly TextBox _originatorEmail = new();
    private readonly TextBox _notesBox = new();
    private readonly Button _uploadBtn = new()
    {
        Text = "Upload",
        AutoSize = false,
        Height = 48,
        Font = new Font("Segoe UI", 11F, FontStyle.Bold),
    };
    private readonly Button _savePdfBtn = new()
    {
        Text = "Save PDF",
        AutoSize = false,
        Height = 40,
    };
    private readonly Button _outboxBtn = new()
    {
        Text = "Outbox",
        AutoSize = false,
        Height = 40,
    };
    private readonly Label _statusLabel = new() { AutoSize = true, MaximumSize = new Size(RightPanelWidth - 40, 0) };
    private readonly LinkLabel _trackLink = new() { AutoSize = true, Visible = false, MaximumSize = new Size(RightPanelWidth - 40, 0) };

    public MainForm()
    {
        Text = "MapleScan — DocFlow desktop scanner";
        Font = UiFont;
        Icon = IconLoader.LoadAppIcon();
        ClientSize = new Size(1240, 760);
        MinimumSize = new Size(1024, 680);
        StartPosition = FormStartPosition.CenterScreen;

        _settings = JsonSettingsStore.Load();
        _catalogue = DocumentTypeCache.Load();
        WindowPlacementManager.Attach(this, _settings, nameof(MainForm), JsonSettingsStore.Save);

        BuildLayout();
        WireEvents();
        ApplySettingsToForm();
        RefreshDocTypeBox();
        UpdateButtons();
        UpdateOutboxStatus();

        // Fire-and-forget background fetch so the dropdown populates as soon
        // as possible without blocking the UI.
        _ = RefreshCatalogueAsync(silent: true);
        _ = RetryOutboxAsync(silent: true);
    }

    private void BuildLayout()
    {
        // Toolbar — bigger icons + text and explicit padding so buttons don't
        // crowd each other on high-DPI displays.
        const int IconPx = 20;
        // Scan always appends to the current session — capturing the first
        // page on a fresh session and adding to an in-progress one share the
        // same gesture, so a single button covers both.
        _btnScan.Image     = IconLoader.Load("scan",     IconPx);
        _btnRemove.Image   = GlyphIcons.PageRemove(IconPx);
        // Same chevron asset rotated; keeps both arrows visually consistent.
        _btnUp.Image       = IconLoader.Load("first",    IconPx, RotateFlipType.Rotate270FlipNone);
        _btnDown.Image     = IconLoader.Load("first",    IconPx, RotateFlipType.Rotate90FlipNone);
        _btnSettings.Image = IconLoader.Load("settings", IconPx);

        // Group order: Scan | Remove · Move up · Move down | Settings · About.
        _toolbar.Items.AddRange(new ToolStripItem[]
        {
            _btnScan,
            new ToolStripSeparator(),
            _btnRemove, _btnUp, _btnDown,
            new ToolStripSeparator(),
            _btnSettings, _btnAbout,
        });
        _toolbar.GripStyle = ToolStripGripStyle.Hidden;
        _toolbar.RenderMode = ToolStripRenderMode.System;
        _toolbar.Dock = DockStyle.Top;
        _toolbar.Padding = new Padding(8, 6, 8, 6);
        _toolbar.AutoSize = true;
        _toolbar.ImageScalingSize = new Size(IconPx, IconPx);
        foreach (ToolStripItem item in _toolbar.Items)
        {
            item.Padding = new Padding(8, 6, 8, 6);
            item.Margin = new Padding(2, 0, 2, 0);
            item.Font = UiFont;
            if (item is ToolStripButton b)
                b.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
        }

        // Right column — metadata fields. Built first so it docks before the
        // center, keeping the center panel as the fill region.
        var right = new TableLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = RightPanelWidth,
            Padding = new Padding(20, 20, 20, 20),
            ColumnCount = 1,
            AutoSize = false,
            BackColor = Color.FromArgb(250, 250, 250),
        };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        right.Controls.Add(NewSectionLabel("Document type"));
        _docTypeBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _docTypeBox.Width = RightPanelWidth - 40;
        _docTypeBox.Margin = new Padding(0, 6, 0, 18);
        right.Controls.Add(_docTypeBox);

        right.Controls.Add(NewSectionLabel("Originator name"));
        _originatorName.Width = RightPanelWidth - 40;
        _originatorName.Margin = new Padding(0, 6, 0, 18);
        right.Controls.Add(_originatorName);

        right.Controls.Add(NewSectionLabel("Originator email"));
        _originatorEmail.Width = RightPanelWidth - 40;
        _originatorEmail.Margin = new Padding(0, 6, 0, 18);
        right.Controls.Add(_originatorEmail);

        right.Controls.Add(NewSectionLabel("Notes"));
        _notesBox.Width = RightPanelWidth - 40;
        _notesBox.Multiline = true;
        _notesBox.Height = 120;
        _notesBox.ScrollBars = ScrollBars.Vertical;
        _notesBox.Margin = new Padding(0, 6, 0, 24);
        right.Controls.Add(_notesBox);

        _uploadBtn.Width = RightPanelWidth - 40;
        _uploadBtn.Margin = new Padding(0, 4, 0, 12);
        _uploadBtn.Image = IconLoader.Load("Outbox", 22);
        _uploadBtn.ImageAlign = ContentAlignment.MiddleLeft;
        _uploadBtn.TextAlign = ContentAlignment.MiddleCenter;
        _uploadBtn.TextImageRelation = TextImageRelation.ImageBeforeText;
        _uploadBtn.Padding = new Padding(12, 0, 12, 0);
        right.Controls.Add(_uploadBtn);

        // Local-only path: write the current pages as one PDF into the
        // configured folder and clear the strip for the next document.
        _savePdfBtn.Width = RightPanelWidth - 40;
        _savePdfBtn.Margin = new Padding(0, 0, 0, 12);
        _savePdfBtn.Image = IconLoader.Load("OpenJobs", 18);
        _savePdfBtn.ImageAlign = ContentAlignment.MiddleLeft;
        _savePdfBtn.TextAlign = ContentAlignment.MiddleCenter;
        _savePdfBtn.TextImageRelation = TextImageRelation.ImageBeforeText;
        _savePdfBtn.Padding = new Padding(12, 0, 12, 0);
        right.Controls.Add(_savePdfBtn);

        _outboxBtn.Width = RightPanelWidth - 40;
        _outboxBtn.Margin = new Padding(0, 0, 0, 12);
        _outboxBtn.Image = IconLoader.Load("Outbox", 18);
        _outboxBtn.ImageAlign = ContentAlignment.MiddleLeft;
        _outboxBtn.TextAlign = ContentAlignment.MiddleCenter;
        _outboxBtn.TextImageRelation = TextImageRelation.ImageBeforeText;
        _outboxBtn.Padding = new Padding(12, 0, 12, 0);
        right.Controls.Add(_outboxBtn);

        _statusLabel.Margin = new Padding(0, 12, 0, 4);
        right.Controls.Add(_statusLabel);

        _trackLink.Margin = new Padding(0, 4, 0, 0);
        right.Controls.Add(_trackLink);

        // Pages list (left of center)
        _thumbs.ImageSize = new Size(112, 112);
        _thumbs.ColorDepth = ColorDepth.Depth24Bit;
        _pagesList.View = View.LargeIcon;
        _pagesList.LargeImageList = _thumbs;
        _pagesList.MultiSelect = false;
        _pagesList.Width = 260;
        _pagesList.Dock = DockStyle.Left;
        _pagesList.LabelEdit = false;
        _pagesList.HideSelection = false;
        _pagesList.BorderStyle = BorderStyle.FixedSingle;
        _pagesList.Padding = new Padding(8);

        // Preview fills the remaining center space
        _preview.Dock = DockStyle.Fill;
        _preview.SizeMode = PictureBoxSizeMode.Zoom;
        _preview.BackColor = Color.FromArgb(245, 245, 245);
        _preview.Padding = new Padding(8);

        var center = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 12, 12, 12) };
        center.Controls.Add(_preview);
        center.Controls.Add(_pagesList);

        // Order: toolbar (top), right column, then center fills the rest.
        Controls.Add(center);
        Controls.Add(right);
        Controls.Add(_toolbar);
    }

    private static Label NewSectionLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = LabelFont,
        Margin = new Padding(0, 8, 0, 0),
    };

    private void WireEvents()
    {
        _btnScan.Click       += async (_, _) => await ScanAsync();
        _btnRemove.Click     += (_, _) => RemoveSelectedPage();
        _btnUp.Click         += (_, _) => MoveSelectedPage(-1);
        _btnDown.Click       += (_, _) => MoveSelectedPage(+1);
        _btnSettings.Click   += (_, _) => OpenSettings();
        _btnAbout.Click      += (_, _) => ShowAbout();
        _uploadBtn.Click     += async (_, _) => await UploadAsync();
        _savePdfBtn.Click    += async (_, _) => await SavePdfAsync();
        _outboxBtn.Click     += (_, _) => OpenOutbox();
        _pagesList.SelectedIndexChanged += (_, _) => UpdatePreview();
        _trackLink.LinkClicked += (_, e) =>
        {
            // Holds either a tracking URL or a local folder path; the shell
            // opens both.
            if (e.Link?.LinkData is string target) OpenInBrowser(target);
        };
        _originatorEmail.TextChanged += (_, _) => UpdateButtons();
        _outboxRetryTimer.Tick += async (_, _) => await RetryOutboxAsync(silent: true);
        _outboxRetryTimer.Start();
        FormClosing += (_, _) =>
        {
            _outboxRetryTimer.Stop();
            _session?.Dispose();
        };
    }

    private void ApplySettingsToForm()
    {
        _originatorName.Text = _settings.DefaultOriginatorName;
        _originatorEmail.Text = _settings.DefaultOriginatorEmail;
    }

    private void RefreshDocTypeBox()
    {
        _docTypeBox.BeginUpdate();
        try
        {
            _docTypeBox.Items.Clear();
            _docTypeBox.Items.Add(new DocumentType { DocType = "", DisplayName = "Auto-detect" });
            foreach (var t in _catalogue.Entries)
                _docTypeBox.Items.Add(t);
            _docTypeBox.SelectedIndex = 0;
        }
        finally
        {
            _docTypeBox.EndUpdate();
        }
    }

    private async Task ScanAsync()
    {
        // No server check here: scanning straight to local PDFs (Save PDF)
        // works without DocFlow configured. Upload checks it instead.
        // Single-button model: each click captures another page and appends
        // it to the session. To start a new document, finish uploading or
        // hit Remove on the existing pages — there's no "start over" button
        // because that's exactly what those two flows already do.
        _session ??= new ScanSession();
        _trackLink.Visible = false;
        SetStatus("Scanning…");
        try
        {
            UseWaitCursor = true;
            var path = _session.AllocatePagePath();
            await _scanner.ScanPageAsync(path, CancellationToken.None);
            _session.AddPage(path);
            AppendThumbnail(path);
            _pagesList.Items[^1].Selected = true;
            SetStatus($"{_session.Count} page{(_session.Count == 1 ? "" : "s")} captured.");
        }
        catch (Exception ex)
        {
            SetStatus("Scan failed.");
            MessageBox.Show(this, ex.Message, "MapleScan — scan failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UseWaitCursor = false;
            UpdateButtons();
        }
    }

    private void AppendThumbnail(string path)
    {
        try
        {
            using var src = Image.FromFile(path);
            var thumb = ResizeToFit(src, _thumbs.ImageSize);
            _thumbs.Images.Add(thumb);
            var item = new ListViewItem(_pagesList.Items.Count + 1 + ".") { ImageIndex = _thumbs.Images.Count - 1 };
            _pagesList.Items.Add(item);
        }
        catch
        {
            var item = new ListViewItem($"Page {_pagesList.Items.Count + 1}");
            _pagesList.Items.Add(item);
        }
    }

    private static Image ResizeToFit(Image src, Size box)
    {
        var scale = Math.Min((double)box.Width / src.Width, (double)box.Height / src.Height);
        var w = Math.Max(1, (int)(src.Width * scale));
        var h = Math.Max(1, (int)(src.Height * scale));
        var bmp = new Bitmap(box.Width, box.Height);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.White);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(src, (box.Width - w) / 2, (box.Height - h) / 2, w, h);
        return bmp;
    }

    private void UpdatePreview()
    {
        _preview.Image?.Dispose();
        _preview.Image = null;
        if (_session is null || _pagesList.SelectedIndices.Count == 0) return;
        var idx = _pagesList.SelectedIndices[0];
        if (idx < 0 || idx >= _session.PagePaths.Count) return;
        try
        {
            using var fs = File.OpenRead(_session.PagePaths[idx]);
            _preview.Image = Image.FromStream(fs);
        }
        catch { _preview.Image = null; }
    }

    private void RemoveSelectedPage()
    {
        if (_session is null || _pagesList.SelectedIndices.Count == 0) return;
        var idx = _pagesList.SelectedIndices[0];
        _session.RemovePage(idx);
        RebuildPagesList();
        UpdateButtons();
    }

    private void MoveSelectedPage(int delta)
    {
        if (_session is null || _pagesList.SelectedIndices.Count == 0) return;
        var from = _pagesList.SelectedIndices[0];
        var to = from + delta;
        if (to < 0 || to >= _session.Count) return;
        _session.MovePage(from, to);
        RebuildPagesList();
        if (to < _pagesList.Items.Count)
            _pagesList.Items[to].Selected = true;
    }

    private void RebuildPagesList()
    {
        _pagesList.Items.Clear();
        _thumbs.Images.Clear();
        if (_session is null) { _preview.Image?.Dispose(); _preview.Image = null; return; }
        foreach (var p in _session.PagePaths)
            AppendThumbnail(p);
        UpdatePreview();
    }

    private void OpenSettings()
    {
        using var dlg = new SettingsForm(_settings);
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _settings = dlg.Result;
            JsonSettingsStore.Save(_settings);
            ApplySettingsToForm();
            // Reload catalogue from disk in case Settings refreshed it
            _catalogue = DocumentTypeCache.Load();
            RefreshDocTypeBox();
        }
    }

    private void OpenOutbox()
    {
        _outboxRetryTimer.Stop();
        try
        {
            using var dlg = new OutboxForm(_settings, _outbox);
            dlg.ShowDialog(this);
            UpdateOutboxButton();
            UpdateOutboxStatus();
        }
        finally
        {
            _outboxRetryTimer.Start();
            _ = RetryOutboxAsync(silent: true);
        }
    }

    private void ShowAbout()
    {
        var version = typeof(MainForm).Assembly.GetName().Version?.ToString() ?? "1.0.0";
        MessageBox.Show(this,
            $"MapleScan {version}\n\nDesktop scanner bridge for MapleKiosk DocFlow.\nSettings file: {JsonSettingsStore.FilePath}",
            "About MapleScan",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private async Task UploadAsync()
    {
        if (_session is null || _session.Count == 0)
        {
            SetStatus("Scan at least one page first.");
            return;
        }
        if (string.IsNullOrWhiteSpace(_originatorEmail.Text))
        {
            SetStatus("Originator email is required.");
            return;
        }
        if (string.IsNullOrWhiteSpace(_settings.ServerUrl) || string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            MessageBox.Show(this,
                "Open Settings and paste the Server URL and API key from the DocFlow Desktop scanner setup page.\n\n" +
                "To keep the scan locally instead, use Save PDF.",
                "MapleScan", MessageBoxButtons.OK, MessageBoxIcon.Information);
            OpenSettings();
            return;
        }

        var docType = (_docTypeBox.SelectedItem as DocumentType)?.DocType ?? "";
        var name    = _originatorName.Text.Trim();
        var email   = _originatorEmail.Text.Trim();
        var notes   = _notesBox.Text.Trim();

        var fileName = $"Scan-{DateTime.Now:yyyy-MM-dd-HHmmss}.pdf";
        var pdfPath  = Path.Combine(_session.WorkingFolder, fileName);

        UseWaitCursor = true;
        _uploadBtn.Enabled = false;
        try
        {
            SetStatus("Stitching pages into PDF…");
            await PdfMerger.MergeAsync(_session.PagePaths, pdfPath, fileName, CancellationToken.None);

            SetStatus("Uploading…");
            using var client = new DocFlowClient(_settings);
            var result = await client.UploadScanAsync(
                pdfPath, fileName, email, name, docType, notes, CancellationToken.None);

            if (!result.Ok)
            {
                QueueCurrentScanForRetry(pdfPath, fileName, email, name, docType, notes, result.Error);
                return;
            }

            FinishSuccessfulUpload(result);

            // Opportunistic catalogue refresh after a successful submit.
            _ = RefreshCatalogueAsync(silent: true);
            _ = RetryOutboxAsync(silent: true);
        }
        catch (Exception ex)
        {
            if (File.Exists(pdfPath))
                QueueCurrentScanForRetry(pdfPath, fileName, email, name, docType, notes, ex.Message);
            else
                SetStatus($"Upload failed: {ex.Message}");
        }
        finally
        {
            UseWaitCursor = false;
            _uploadBtn.Enabled = true;
            UpdateButtons();
        }
    }

    private async Task SavePdfAsync()
    {
        if (_session is null || _session.Count == 0)
        {
            SetStatus("Scan at least one page first.");
            return;
        }

        var folder = _settings.ResolvePdfOutputFolder();
        var pageCount = _session.Count;
        UseWaitCursor = true;
        _savePdfBtn.Enabled = false;
        _uploadBtn.Enabled = false;
        try
        {
            Directory.CreateDirectory(folder);
            var pdfPath = NextAvailablePdfPath(folder, $"Bill-{DateTime.Now:yyyy-MM-dd-HHmmss}");
            var title = Path.GetFileNameWithoutExtension(pdfPath);

            SetStatus("Saving PDF…");
            await PdfMerger.MergeAsync(_session.PagePaths, pdfPath, title, CancellationToken.None);

            ResetCurrentScan(clearNotes: false);
            SetStatus($"Saved {Path.GetFileName(pdfPath)} ({pageCount} page{(pageCount == 1 ? "" : "s")}). Scan the next document.");
            _trackLink.Links.Clear();
            _trackLink.Text = "Open PDF folder";
            _trackLink.Links.Add(0, _trackLink.Text.Length, folder);
            _trackLink.Visible = true;
        }
        catch (Exception ex)
        {
            // Pages stay in the strip so nothing is lost; the user can fix the
            // folder in Settings and try again.
            SetStatus($"Save failed: {ex.Message}");
        }
        finally
        {
            UseWaitCursor = false;
            UpdateButtons();
        }
    }

    private static string NextAvailablePdfPath(string folder, string baseName)
    {
        var path = Path.Combine(folder, baseName + ".pdf");
        for (var n = 2; File.Exists(path); n++)
            path = Path.Combine(folder, $"{baseName}-{n}.pdf");
        return path;
    }

    private void QueueCurrentScanForRetry(
        string pdfPath,
        string fileName,
        string email,
        string name,
        string docType,
        string notes,
        string error)
    {
        try
        {
            _outbox.Enqueue(pdfPath, fileName, email, name, docType, notes);
            ResetCurrentScan(clearNotes: true);
            UpdateOutboxButton();
            SetStatus($"Upload failed and was saved to the outbox. MapleScan will keep retrying. Last error: {error}");
            _ = RetryOutboxAsync(silent: true);
        }
        catch (Exception ex)
        {
            SetStatus($"Upload failed: {error}. Could not save to outbox: {ex.Message}");
        }
    }

    private void FinishSuccessfulUpload(DocFlowClient.UploadResult result)
    {
        SetStatus($"Submitted as {result.DocumentId}. The originator will receive a tracking email.");
        ShowTrackingLink(result.TrackingUrl);
        ResetCurrentScan(clearNotes: true);
    }

    private void ShowTrackingLink(string? trackingUrl)
    {
        _trackLink.Visible = false;
        _trackLink.Links.Clear();

        if (!string.IsNullOrEmpty(trackingUrl))
        {
            _trackLink.Text = "Track this document";
            _trackLink.Links.Add(0, _trackLink.Text.Length, trackingUrl);
            _trackLink.Visible = true;
        }
    }

    private void ResetCurrentScan(bool clearNotes)
    {
        _session?.Dispose();
        _session = null;
        _pagesList.Items.Clear();
        _thumbs.Images.Clear();
        _preview.Image?.Dispose();
        _preview.Image = null;
        if (clearNotes) _notesBox.Clear();
        UpdateButtons();
    }

    private async Task RetryOutboxAsync(bool silent)
    {
        if (!await _outboxRetryGate.WaitAsync(0)) return;

        try
        {
            if (string.IsNullOrWhiteSpace(_settings.ServerUrl) || string.IsNullOrWhiteSpace(_settings.ApiKey))
            {
                UpdateOutboxStatus();
                return;
            }

            var dueItems = _outbox.LoadAll()
                .Where(i => i.NextAttemptUtc <= DateTime.UtcNow)
                .ToList();

            if (dueItems.Count == 0)
            {
                UpdateOutboxStatus();
                return;
            }

            using var client = new DocFlowClient(_settings);
            foreach (var item in dueItems)
            {
                if (!File.Exists(item.PdfPath))
                {
                    _outbox.MarkFailed(item, "Pending PDF is missing.");
                    continue;
                }

                if (!silent) SetStatus($"Retrying pending upload {item.FileName}…");

                var result = await client.UploadScanAsync(
                    item.PdfPath,
                    item.FileName,
                    item.OriginatorEmail,
                    item.OriginatorName,
                    item.DeclaredDocType,
                    item.Notes,
                    CancellationToken.None);

                if (result.Ok)
                {
                    _outbox.Remove(item);
                    UpdateOutboxButton();
                    SetStatus($"Pending upload submitted as {result.DocumentId}.");
                    ShowTrackingLink(result.TrackingUrl);
                }
                else
                {
                    _outbox.MarkFailed(item, result.Error);
                    if (!silent) SetStatus($"Pending upload still failed: {result.Error}");
                    break;
                }
            }

            UpdateOutboxStatus();
        }
        catch (Exception ex)
        {
            if (!silent) SetStatus($"Outbox retry failed: {ex.Message}");
            UpdateOutboxStatus();
        }
        finally
        {
            _outboxRetryGate.Release();
        }
    }

    private void UpdateOutboxStatus()
    {
        var pending = _outbox.CountPending();
        if (pending > 0 && string.IsNullOrWhiteSpace(_statusLabel.Text))
            SetStatus($"{pending} pending upload{(pending == 1 ? "" : "s")} in outbox.");
        UpdateOutboxButton();
    }

    private void UpdateOutboxButton()
    {
        var pending = _outbox.CountPending();
        _outboxBtn.Text = pending == 0 ? "Outbox" : $"Outbox ({pending})";
    }

    public async Task RefreshCatalogueAsync(bool silent)
    {
        if (string.IsNullOrWhiteSpace(_settings.ServerUrl) || string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            if (!silent) SetStatus("Configure Server URL and API key first.");
            return;
        }
        try
        {
            using var client = new DocFlowClient(_settings);
            var result = await client.GetDocumentTypesAsync(_catalogue.Version);
            switch (result.Outcome)
            {
                case DocFlowClient.CatalogueFetchOutcome.Refreshed when result.Cache is not null:
                    _catalogue = result.Cache;
                    _catalogue.Save();
                    BeginInvoke(RefreshDocTypeBox);
                    if (!silent) SetStatus($"Document types refreshed ({_catalogue.Entries.Count}).");
                    break;
                case DocFlowClient.CatalogueFetchOutcome.Unchanged:
                    if (!silent) SetStatus("Document types are already up to date.");
                    break;
                case DocFlowClient.CatalogueFetchOutcome.Failed:
                    if (!silent) SetStatus($"Couldn't refresh document types: {result.Error}");
                    break;
            }
        }
        catch (Exception ex)
        {
            if (!silent) SetStatus($"Refresh failed: {ex.Message}");
        }
    }

    private void UpdateButtons()
    {
        var hasPages = _session is { Count: > 0 };
        _btnRemove.Enabled = hasPages;
        _btnUp.Enabled = hasPages;
        _btnDown.Enabled = hasPages;
        _uploadBtn.Enabled = hasPages && !string.IsNullOrWhiteSpace(_originatorEmail.Text);
        _savePdfBtn.Enabled = hasPages;
    }

    private void SetStatus(string text)
    {
        if (_statusLabel.InvokeRequired) _statusLabel.BeginInvoke(() => _statusLabel.Text = text);
        else _statusLabel.Text = text;
    }

    private static void OpenInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { /* user can copy from the link tooltip */ }
    }
}
