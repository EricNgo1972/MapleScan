using System.Diagnostics;
using System.Runtime.Versioning;
using MapleScan.Settings;
using MapleScan.UI;
using MapleScan.Upload;

namespace MapleScan;

[SupportedOSPlatform("windows")]
public sealed class OutboxForm : Form
{
    private static readonly Font UiFont = new("Segoe UI", 10F);
    private static readonly Font LabelFont = new("Segoe UI", 10F, FontStyle.Bold);

    private readonly AppSettings _settings;
    private readonly OutboxStore _outbox;
    private readonly ListView _items = new();
    private readonly TextBox _details = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly Button _retryBtn = new() { Text = "Retry now", AutoSize = true, MinimumSize = new Size(120, 36), Padding = new Padding(8, 4, 8, 4) };
    private readonly Button _openPdfBtn = new() { Text = "Open PDF", AutoSize = true, MinimumSize = new Size(110, 36), Padding = new Padding(8, 4, 8, 4) };
    private readonly Button _removeBtn = new() { Text = "Remove", AutoSize = true, MinimumSize = new Size(110, 36), Padding = new Padding(8, 4, 8, 4) };
    private readonly Button _refreshBtn = new() { Text = "Refresh", AutoSize = true, MinimumSize = new Size(110, 36), Padding = new Padding(8, 4, 8, 4) };
    private readonly Button _closeBtn = new() { Text = "Close", DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = new Size(100, 36), Padding = new Padding(8, 4, 8, 4) };
    private readonly Label _status = new() { AutoSize = true };

    private List<OutboxItem> _loaded = new();

    public OutboxForm(AppSettings settings, OutboxStore outbox)
    {
        _settings = settings;
        _outbox = outbox;

        Text = "MapleScan — Outbox";
        Font = UiFont;
        Icon = IconLoader.LoadAppIcon();
        ClientSize = new Size(980, 620);
        MinimumSize = new Size(820, 520);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        CancelButton = _closeBtn;

        AttachButtonIcons();
        WindowPlacementManager.Attach(this, _settings, nameof(OutboxForm), JsonSettingsStore.Save);
        BuildLayout();
        WireEvents();
        LoadItems();
    }

    private void AttachButtonIcons()
    {
        const int Px = 18;
        _retryBtn.Image = IconLoader.Load("Refresh", Px);
        _retryBtn.TextImageRelation = TextImageRelation.ImageBeforeText;
        _openPdfBtn.Image = IconLoader.Load("OpenJobs", Px);
        _openPdfBtn.TextImageRelation = TextImageRelation.ImageBeforeText;
        _refreshBtn.Image = IconLoader.Load("Refresh", Px);
        _refreshBtn.TextImageRelation = TextImageRelation.ImageBeforeText;
    }

    private void BuildLayout()
    {
        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(16, 14, 16, 10),
        };
        top.Controls.Add(_retryBtn);
        top.Controls.Add(_openPdfBtn);
        top.Controls.Add(_removeBtn);
        top.Controls.Add(_refreshBtn);
        top.Controls.Add(_status);

        _items.Dock = DockStyle.Fill;
        _items.View = View.Details;
        _items.FullRowSelect = true;
        _items.MultiSelect = false;
        _items.HideSelection = false;
        _items.Columns.Add("File", 210);
        _items.Columns.Add("Created", 150);
        _items.Columns.Add("Originator", 190);
        _items.Columns.Add("Attempts", 80);
        _items.Columns.Add("Next retry", 150);
        _items.Columns.Add("Last error", 360);

        var detailsPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 170,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(16, 8, 16, 12),
        };
        detailsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        detailsPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailsPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        detailsPanel.Controls.Add(new Label { Text = "Selected item", AutoSize = true, Font = LabelFont, Margin = new Padding(0, 0, 0, 6) });
        _details.Dock = DockStyle.Fill;
        detailsPanel.Controls.Add(_details);

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 10, 16, 14),
        };
        bottom.Controls.Add(_closeBtn);

        Controls.Add(_items);
        Controls.Add(detailsPanel);
        Controls.Add(bottom);
        Controls.Add(top);
    }

    private void WireEvents()
    {
        _items.SelectedIndexChanged += (_, _) => UpdateSelection();
        _items.DoubleClick += async (_, _) => await RetrySelectedAsync();
        _retryBtn.Click += async (_, _) => await RetrySelectedAsync();
        _openPdfBtn.Click += (_, _) => OpenSelectedPdf();
        _removeBtn.Click += (_, _) => RemoveSelected();
        _refreshBtn.Click += (_, _) => LoadItems();
        _closeBtn.Click += (_, _) => Close();
    }

    private void LoadItems()
    {
        _loaded = _outbox.LoadAll();
        _items.BeginUpdate();
        try
        {
            _items.Items.Clear();
            foreach (var item in _loaded)
            {
                var row = new ListViewItem(item.FileName);
                row.SubItems.Add(ToLocalText(item.CreatedUtc));
                row.SubItems.Add(item.OriginatorEmail);
                row.SubItems.Add(item.AttemptCount.ToString());
                row.SubItems.Add(ToLocalText(item.NextAttemptUtc));
                row.SubItems.Add(item.LastError);
                row.Tag = item.Id;
                _items.Items.Add(row);
            }
        }
        finally
        {
            _items.EndUpdate();
        }

        _status.Text = _loaded.Count == 0
            ? "No pending uploads."
            : $"{_loaded.Count} pending upload{(_loaded.Count == 1 ? "" : "s")}.";
        _status.ForeColor = SystemColors.ControlText;
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        var selected = SelectedItem();
        var hasSelection = selected is not null;
        _retryBtn.Enabled = hasSelection;
        _openPdfBtn.Enabled = hasSelection && File.Exists(selected!.PdfPath);
        _removeBtn.Enabled = hasSelection;

        if (selected is null)
        {
            _details.Clear();
            return;
        }

        _details.Text =
            $"File: {selected.FileName}{Environment.NewLine}" +
            $"PDF: {selected.PdfPath}{Environment.NewLine}" +
            $"Originator: {selected.OriginatorName} <{selected.OriginatorEmail}>{Environment.NewLine}" +
            $"Document type: {Display(selected.DeclaredDocType, "Auto-detect")}{Environment.NewLine}" +
            $"Created: {ToLocalText(selected.CreatedUtc)}{Environment.NewLine}" +
            $"Attempts: {selected.AttemptCount}{Environment.NewLine}" +
            $"Next retry: {ToLocalText(selected.NextAttemptUtc)}{Environment.NewLine}" +
            $"Last error: {Display(selected.LastError, "None")}{Environment.NewLine}" +
            $"Notes: {Display(selected.Notes, "None")}";
    }

    private async Task RetrySelectedAsync()
    {
        var item = SelectedItem();
        if (item is null) return;

        if (string.IsNullOrWhiteSpace(_settings.ServerUrl) || string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            SetStatus("Configure Server URL and API key first.", isError: true);
            return;
        }

        if (!File.Exists(item.PdfPath))
        {
            _outbox.MarkFailed(item, "Pending PDF is missing.");
            LoadItems();
            SetStatus("Pending PDF is missing.", isError: true);
            return;
        }

        UseWaitCursor = true;
        SetBusy(true);
        try
        {
            SetStatus($"Retrying {item.FileName}...", isError: false);
            using var client = new DocFlowClient(_settings);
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
                LoadItems();
                SetStatus($"Submitted as {result.DocumentId}.", isError: false);
            }
            else
            {
                _outbox.MarkFailed(item, result.Error);
                LoadItems();
                SetStatus($"Retry failed: {result.Error}", isError: true);
            }
        }
        catch (Exception ex)
        {
            _outbox.MarkFailed(item, ex.Message);
            LoadItems();
            SetStatus($"Retry failed: {ex.Message}", isError: true);
        }
        finally
        {
            SetBusy(false);
            UseWaitCursor = false;
        }
    }

    private void OpenSelectedPdf()
    {
        var item = SelectedItem();
        if (item is null) return;

        try
        {
            Process.Start(new ProcessStartInfo(item.PdfPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus($"Could not open PDF: {ex.Message}", isError: true);
        }
    }

    private void RemoveSelected()
    {
        var item = SelectedItem();
        if (item is null) return;

        var answer = MessageBox.Show(this,
            $"Remove '{item.FileName}' from the outbox? This deletes the pending PDF.",
            "Remove pending upload",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes) return;

        _outbox.Remove(item);
        LoadItems();
        SetStatus("Pending upload removed.", isError: false);
    }

    private OutboxItem? SelectedItem()
    {
        if (_items.SelectedItems.Count == 0) return null;
        var id = _items.SelectedItems[0].Tag as string;
        return _loaded.FirstOrDefault(i => i.Id == id);
    }

    private void SetBusy(bool busy)
    {
        _retryBtn.Enabled = !busy && SelectedItem() is not null;
        _openPdfBtn.Enabled = !busy && SelectedItem() is { } item && File.Exists(item.PdfPath);
        _removeBtn.Enabled = !busy && SelectedItem() is not null;
        _refreshBtn.Enabled = !busy;
        _items.Enabled = !busy;
    }

    private void SetStatus(string text, bool isError)
    {
        _status.Text = text;
        _status.ForeColor = isError ? Color.Firebrick : Color.SeaGreen;
    }

    private static string ToLocalText(DateTime utc)
    {
        if (utc == default) return "";
        return DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("g");
    }

    private static string Display(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value;
}
