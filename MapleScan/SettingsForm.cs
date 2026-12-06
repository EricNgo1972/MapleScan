using System.Runtime.Versioning;
using MapleScan.Catalogue;
using MapleScan.Settings;
using MapleScan.UI;
using MapleScan.Upload;

namespace MapleScan;

[SupportedOSPlatform("windows")]
public sealed class SettingsForm : Form
{
    private static readonly Font UiFont = new("Segoe UI", 10F);
    private static readonly Font LabelFont = new("Segoe UI", 10F, FontStyle.Bold);
    private static readonly Padding LabelMargin = new(0, 16, 0, 6);
    private static readonly Padding FieldMargin = new(0, 0, 0, 4);
    private static readonly Padding HelpMargin = new(0, 4, 0, 0);
    private const int FieldWidth = 560;

    private readonly TextBox _serverUrl = new();
    private readonly TextBox _apiKey = new() { UseSystemPasswordChar = true };
    private readonly CheckBox _revealKey = new() { Text = "Show", AutoSize = true, Margin = new Padding(12, 4, 0, 0) };
    private readonly TextBox _defaultName = new();
    private readonly TextBox _defaultEmail = new();
    private readonly TextBox _pdfFolder = new();
    private readonly Button _browsePdfFolder = new() { Text = "Browse…", AutoSize = true, Margin = new Padding(8, 0, 0, 0), Padding = new Padding(8, 0, 8, 0) };
    private readonly Button _testBtn = new() { Text = "Test connection", AutoSize = true, MinimumSize = new Size(160, 36), Margin = new Padding(0, 0, 12, 0), Padding = new Padding(8, 4, 8, 4) };
    private readonly Button _refreshBtn = new() { Text = "Refresh document types", AutoSize = true, MinimumSize = new Size(200, 36), Margin = new Padding(0, 0, 12, 0), Padding = new Padding(8, 4, 8, 4) };
    private readonly Label _testStatus = new() { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
    private readonly Label _refreshStatus = new() { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
    private readonly Button _ok = new() { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = new Size(110, 40), Margin = new Padding(8, 0, 0, 0), Padding = new Padding(8, 4, 8, 4) };
    private readonly Button _cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(110, 40), Padding = new Padding(8, 4, 8, 4) };

    public AppSettings Result { get; private set; }

    public SettingsForm(AppSettings current)
    {
        Result = new AppSettings
        {
            ServerUrl = current.ServerUrl,
            ApiKey = current.ApiKey,
            DefaultOriginatorName = current.DefaultOriginatorName,
            DefaultOriginatorEmail = current.DefaultOriginatorEmail,
            PdfOutputFolder = current.PdfOutputFolder,
            WindowPlacements = new Dictionary<string, WindowPlacement>(current.WindowPlacements),
        };

        Text = "MapleScan — Settings";
        Font = UiFont;
        Icon = IconLoader.LoadAppIcon();
        // Large enough to fit every field at the configured font without
        // clipping; resizable so high-DPI users can still grow if needed.
        ClientSize = new Size(720, 840);
        MinimumSize = new Size(720, 840);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        AcceptButton = _ok;
        CancelButton = _cancel;

        AttachButtonIcons();
        WindowPlacementManager.Attach(this, Result, nameof(SettingsForm), JsonSettingsStore.Save);
        BuildLayout();
        WireEvents();
        ApplyToControls();
    }

    private void AttachButtonIcons()
    {
        const int Px = 18;
        _testBtn.Image = IconLoader.Load("scan", Px);
        _testBtn.ImageAlign = ContentAlignment.MiddleLeft;
        _testBtn.TextImageRelation = TextImageRelation.ImageBeforeText;

        _refreshBtn.Image = IconLoader.Load("Refresh", Px);
        _refreshBtn.ImageAlign = ContentAlignment.MiddleLeft;
        _refreshBtn.TextImageRelation = TextImageRelation.ImageBeforeText;
    }

    private void BuildLayout()
    {
        // Bottom row: Save / Cancel. Docked first (added last) so the form's
        // Top-docked content panel never overlaps it even if content grows.
        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(20, 14, 20, 18),
            BackColor = SystemColors.Control,
        };
        bottom.Controls.Add(_ok);
        bottom.Controls.Add(_cancel);

        // Content column. Single-column TableLayoutPanel with AutoSize so each
        // section gets exactly the height its contents need; Top-docked so it
        // sits above the bottom button row.
        var col = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            AutoSize = true,
            AutoScroll = true,
            Padding = new Padding(24, 20, 0, 20),
        };
        col.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        col.Controls.Add(NewLabel("Server URL"));
        StretchInColumn(_serverUrl);
        col.Controls.Add(_serverUrl);
        col.Controls.Add(NewHelp("Base URL of the MapleKiosk server. Find this in DocFlow → Desktop scanner setup."));

        col.Controls.Add(NewLabel("API key"));
        // Two-column row: TextBox stretches to fill, "Show" checkbox auto-
        // sizes on the right. Anchored Left|Right so the row itself grows
        // with the column.
        var keyRow = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = FieldMargin,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
        };
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        keyRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _apiKey.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _apiKey.Margin = new Padding(0);
        keyRow.Controls.Add(_apiKey, 0, 0);
        _revealKey.Anchor = AnchorStyles.Left;
        keyRow.Controls.Add(_revealKey, 1, 0);
        col.Controls.Add(keyRow);
        col.Controls.Add(NewHelp("Shared secret. Sent as the X-Api-Key header on every upload."));

        col.Controls.Add(NewLabel("Default originator name"));
        StretchInColumn(_defaultName);
        col.Controls.Add(_defaultName);

        col.Controls.Add(NewLabel("Default originator email"));
        StretchInColumn(_defaultEmail);
        col.Controls.Add(_defaultEmail);
        col.Controls.Add(NewHelp("Pre-fills every scan; staff can still override per-scan."));

        col.Controls.Add(NewLabel("Save PDF folder"));
        var folderRow = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = FieldMargin,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
        };
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _pdfFolder.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _pdfFolder.Margin = new Padding(0);
        _pdfFolder.PlaceholderText = AppSettings.DefaultPdfOutputFolder;
        folderRow.Controls.Add(_pdfFolder, 0, 0);
        _browsePdfFolder.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom;
        folderRow.Controls.Add(_browsePdfFolder, 1, 0);
        col.Controls.Add(folderRow);
        col.Controls.Add(NewHelp("Where \"Save PDF\" writes scanned documents. Leave blank for Documents\\MapleScan."));

        // Test connection block
        var spacer1 = new Panel { Height = 18, Width = 1, Margin = new Padding(0) };
        col.Controls.Add(spacer1);

        var testRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
        };
        testRow.Controls.Add(_testBtn);
        testRow.Controls.Add(_testStatus);
        col.Controls.Add(testRow);

        var refreshRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0, 12, 0, 0),
        };
        refreshRow.Controls.Add(_refreshBtn);
        refreshRow.Controls.Add(_refreshStatus);
        col.Controls.Add(refreshRow);

        // Order matters: bottom is docked first to reserve height, then the
        // content fills the remaining space.
        Controls.Add(col);
        Controls.Add(bottom);
    }

    private static Label NewLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Margin = LabelMargin,
        Font = LabelFont,
    };

    private static Label NewHelp(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = SystemColors.GrayText,
        Margin = HelpMargin,
        // Auto-wraps when the parent TableLayoutPanel column is narrower than
        // the natural string; AutoSize handles the height.
        AutoEllipsis = false,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
    };

    /// <summary>
    /// Configure an input control so it stretches across the single-column
    /// TableLayoutPanel that hosts every field. Replaces the old explicit-Width
    /// pattern that left dead space on the right of the dialog.
    /// </summary>
    private static void StretchInColumn(Control field)
    {
        field.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        field.Margin = FieldMargin;
    }

    private void WireEvents()
    {
        _revealKey.CheckedChanged += (_, _) => _apiKey.UseSystemPasswordChar = !_revealKey.Checked;
        _testBtn.Click += async (_, _) => await TestAsync();
        _refreshBtn.Click += async (_, _) => await RefreshAsync();
        _ok.Click += (_, _) => CommitToResult();
        _browsePdfFolder.Click += (_, _) => BrowsePdfFolder();
    }

    private void ApplyToControls()
    {
        _serverUrl.Text = Result.ServerUrl;
        _apiKey.Text = Result.ApiKey;
        _defaultName.Text = Result.DefaultOriginatorName;
        _defaultEmail.Text = Result.DefaultOriginatorEmail;
        _pdfFolder.Text = Result.PdfOutputFolder;
    }

    private void BrowsePdfFolder()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Folder for saved PDFs",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
        };
        var current = string.IsNullOrWhiteSpace(_pdfFolder.Text) ? AppSettings.DefaultPdfOutputFolder : _pdfFolder.Text.Trim();
        if (Directory.Exists(current)) dlg.SelectedPath = current;
        if (dlg.ShowDialog(this) == DialogResult.OK)
            _pdfFolder.Text = dlg.SelectedPath;
    }

    private void CommitToResult()
    {
        Result.ServerUrl = _serverUrl.Text.Trim().TrimEnd('/');
        Result.ApiKey = _apiKey.Text.Trim();
        Result.DefaultOriginatorName = _defaultName.Text.Trim();
        Result.DefaultOriginatorEmail = _defaultEmail.Text.Trim();
        Result.PdfOutputFolder = _pdfFolder.Text.Trim();
    }

    private async Task TestAsync()
    {
        CommitToResult();
        _testStatus.Text = "Testing…";
        _testStatus.ForeColor = SystemColors.GrayText;
        try
        {
            using var client = new DocFlowClient(Result);
            var ping = await client.PingAsync();
            _testStatus.Text = ping.Message;
            _testStatus.ForeColor = ping.Ok ? Color.SeaGreen : Color.Firebrick;
        }
        catch (Exception ex)
        {
            _testStatus.Text = ex.Message;
            _testStatus.ForeColor = Color.Firebrick;
        }
    }

    private async Task RefreshAsync()
    {
        CommitToResult();
        _refreshStatus.Text = "Refreshing…";
        _refreshStatus.ForeColor = SystemColors.GrayText;
        try
        {
            using var client = new DocFlowClient(Result);
            // Force-refresh by passing empty If-None-Match.
            var result = await client.GetDocumentTypesAsync(ifNoneMatch: null);
            if (result.Outcome == DocFlowClient.CatalogueFetchOutcome.Refreshed && result.Cache is not null)
            {
                result.Cache.Save();
                _refreshStatus.Text = $"Saved {result.Cache.Entries.Count} document types.";
                _refreshStatus.ForeColor = Color.SeaGreen;
            }
            else if (result.Outcome == DocFlowClient.CatalogueFetchOutcome.Unchanged)
            {
                _refreshStatus.Text = "Already up to date.";
                _refreshStatus.ForeColor = Color.SeaGreen;
            }
            else
            {
                _refreshStatus.Text = result.Error;
                _refreshStatus.ForeColor = Color.Firebrick;
            }
        }
        catch (Exception ex)
        {
            _refreshStatus.Text = ex.Message;
            _refreshStatus.ForeColor = Color.Firebrick;
        }
    }
}
