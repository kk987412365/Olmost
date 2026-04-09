using System.Diagnostics;
using Olmost.Core;

namespace Olmost.App;

public sealed class MainForm : Form
{
    private readonly IAudioBatchProcessor batchProcessor;
    private readonly ManagedSynonymFileStore synonymStore;
    private readonly TextBox keywordsTextBox;
    private readonly TextBox sourceFolderTextBox;
    private readonly TextBox synonymsSummaryTextBox;
    private readonly Button fullProcessButton;
    private readonly Button searchOnlyButton;
    private readonly Button clearButton;
    private readonly Button browseSourceFolderButton;
    private readonly Button importSynonymsButton;
    private readonly Button exportSynonymsButton;
    private readonly Button openOutputFolderButton;
    private readonly ProgressBar progressBar;
    private readonly Label progressSummaryLabel;
    private readonly TextBox progressLogTextBox;
    private readonly ToolStripStatusLabel statusLabel;
    private readonly ToolTip toolTip;

    private string lastOutputDirectory = string.Empty;
    private string lastProgressMessage = string.Empty;

    public MainForm(IAudioBatchProcessor batchProcessor, ManagedSynonymFileStore synonymStore)
    {
        this.batchProcessor = batchProcessor;
        this.synonymStore = synonymStore;
        toolTip = new ToolTip();

        var workingArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1600, 900);

        Text = "Olmost 語音轉文字與模糊搜尋";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1280, 860);
        Size = new Size(
            Math.Max(1280, (int)(workingArea.Width * 0.45)),
            Math.Max(860, (int)(workingArea.Height * 0.42)));
        Font = new Font("Microsoft JhengHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

        var rootLayout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 4,
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
        };
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 176F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var inputGroup = new GroupBox
        {
            Text = "批次處理設定",
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 12, 14, 12),
            Margin = Padding.Empty,
        };

        var inputLayout = new TableLayoutPanel
        {
            ColumnCount = 3,
            RowCount = 3,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160F));
        inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 196F));
        inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));

        keywordsTextBox = CreateTextBox("可輸入多組關鍵字，例如 遺產||繼承；留白則自動使用 synonyms.json");
        sourceFolderTextBox = CreateTextBox("完整處理可放音檔；重複搜尋可放既有逐字稿 .txt");
        synonymsSummaryTextBox = CreateReadOnlyTextBox();

        browseSourceFolderButton = CreateActionButton("選擇", BrowseSourceFolderButton_Click);
        importSynonymsButton = CreateActionButton("匯入", ImportSynonymsButton_Click);
        exportSynonymsButton = CreateActionButton("匯出", ExportSynonymsButton_Click);

        inputLayout.Controls.Add(CreateFieldLabel("關鍵字"), 0, 0);
        inputLayout.Controls.Add(keywordsTextBox, 1, 0);
        inputLayout.SetColumnSpan(keywordsTextBox, 2);

        inputLayout.Controls.Add(CreateFieldLabel("來源資料夾"), 0, 1);
        inputLayout.Controls.Add(sourceFolderTextBox, 1, 1);
        inputLayout.Controls.Add(CreateActionHostPanel(browseSourceFolderButton), 2, 1);

        inputLayout.Controls.Add(CreateFieldLabel("同義詞資料"), 0, 2);
        inputLayout.Controls.Add(synonymsSummaryTextBox, 1, 2);
        inputLayout.Controls.Add(CreateActionHostPanel(importSynonymsButton, exportSynonymsButton), 2, 2);

        inputGroup.Controls.Add(inputLayout);

        var actionPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0, 12, 0, 12),
        };

        fullProcessButton = CreateActionButton("開始完整處理", FullProcessButton_Click);
        searchOnlyButton = CreateActionButton("只搜尋既有逐字稿", SearchOnlyButton_Click);
        clearButton = CreateActionButton("清除結果", ClearButton_Click);
        openOutputFolderButton = CreateActionButton("開啟來源資料夾", OpenOutputFolderButton_Click);
        openOutputFolderButton.Enabled = false;

        actionPanel.Controls.Add(fullProcessButton);
        actionPanel.Controls.Add(searchOnlyButton);
        actionPanel.Controls.Add(clearButton);
        actionPanel.Controls.Add(openOutputFolderButton);

        var progressGroup = new GroupBox
        {
            Text = "處理進度",
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 12, 14, 14),
        };

        var progressLayout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 3,
            Dock = DockStyle.Fill,
        };
        progressLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        progressLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        progressLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        progressBar = new ProgressBar
        {
            Dock = DockStyle.Fill,
            Height = 18,
            Minimum = 0,
            Maximum = 1,
            Style = ProgressBarStyle.Continuous,
            Margin = new Padding(0, 0, 0, 10),
        };

        progressSummaryLabel = new Label
        {
            Dock = DockStyle.Fill,
            Height = 26,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Microsoft JhengHei UI", 9.5F, FontStyle.Bold, GraphicsUnit.Point),
            Text = "尚未開始",
            Margin = new Padding(0, 0, 0, 10),
        };

        progressLogTextBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = SystemColors.Window,
            WordWrap = false,
            Font = new Font("Consolas", 10F, FontStyle.Regular, GraphicsUnit.Point),
            Text = "這裡會顯示每一個檔案的處理進度。",
        };

        progressLayout.Controls.Add(progressBar, 0, 0);
        progressLayout.Controls.Add(progressSummaryLabel, 0, 1);
        progressLayout.Controls.Add(progressLogTextBox, 0, 2);
        progressGroup.Controls.Add(progressLayout);

        var statusStrip = new StatusStrip();
        statusLabel = new ToolStripStatusLabel
        {
            Text = "請選擇來源資料夾。",
        };
        statusStrip.Items.Add(statusLabel);

        rootLayout.Controls.Add(inputGroup, 0, 0);
        rootLayout.Controls.Add(actionPanel, 0, 1);
        rootLayout.Controls.Add(progressGroup, 0, 2);
        rootLayout.Controls.Add(statusStrip, 0, 3);

        Controls.Add(rootLayout);

        InitializeManagedSynonyms();
        SetStatus("請選擇來源資料夾，內建同義詞資料已準備完成。");
    }

    private async void FullProcessButton_Click(object? sender, EventArgs e)
    {
        await RunBatchAsync(BatchProcessingMode.TranscribeThenSearch);
    }

    private async void SearchOnlyButton_Click(object? sender, EventArgs e)
    {
        await RunBatchAsync(BatchProcessingMode.SearchExistingTranscriptsOnly);
    }

    private async Task RunBatchAsync(BatchProcessingMode mode)
    {
        ResetProgressUi(mode);
        ToggleBusyState(true);

        try
        {
            var synonymSummary = synonymStore.EnsureReady();
            RefreshSynonymSummary(synonymSummary);

            var request = new BatchProcessRequest
            {
                RawKeywords = keywordsTextBox.Text,
                AudioFolderPath = sourceFolderTextBox.Text,
                SynonymsPath = synonymSummary.ManagedFilePath,
                OutputFolderPath = string.Empty,
                ProcessingMode = mode,
            };

            var progress = new Progress<BatchProgressInfo>(HandleProgressUpdate);
            var response = await Task.Run(async () => await batchProcessor.ProcessAsync(request, progress));

            lastOutputDirectory = response.Summary.RunOutputDirectory;
            openOutputFolderButton.Enabled = Directory.Exists(lastOutputDirectory);

            var modeLabel = response.Summary.UsedExistingTranscriptsOnly
                ? "只搜尋既有逐字稿"
                : "完整處理";

            progressSummaryLabel.Text = "處理完成：" + modeLabel;
            progressBar.Value = progressBar.Maximum;
            SetStatus($"處理完成：{modeLabel}，共產出 {response.Summary.HtmlReportPaths.Count} 份報表。");

            AppendProgressLine($"處理完成，共產出 {response.Summary.HtmlReportPaths.Count} 份報表。");

            if (!string.IsNullOrWhiteSpace(response.Summary.TextSummaryPath))
            {
                AppendProgressLine("批次摘要：" + response.Summary.TextSummaryPath);
            }

            if (response.Summary.HtmlReportPaths.Count > 0)
            {
                AppendProgressLine("第一份報表：" + response.Summary.HtmlReportPaths[0]);
            }

            MessageBox.Show(
                this,
                "批次處理已完成。" + Environment.NewLine +
                "逐字檔與報表會直接輸出在來源檔案旁，檔名格式為 `*_逐字檔_yyyyMMddHHmmss.txt` 與 `*_Report_yyyyMMddHHmmss.html`。",
                "處理完成",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (SearchValidationException ex)
        {
            MessageBox.Show(this, ex.Message, "設定驗證失敗", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            progressSummaryLabel.Text = "處理失敗，請檢查設定。";
            AppendProgressLine("失敗：" + ex.Message);
            SetStatus("處理失敗，請檢查設定。");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "未預期錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
            progressSummaryLabel.Text = "處理中發生未預期錯誤。";
            AppendProgressLine("錯誤：" + ex.Message);
            SetStatus("處理中發生未預期錯誤。");
        }
        finally
        {
            ToggleBusyState(false);
        }
    }

    private void HandleProgressUpdate(BatchProgressInfo info)
    {
        var safeTotal = Math.Max(1, info.TotalFiles);
        progressBar.Maximum = safeTotal;
        progressBar.Value = Math.Max(0, Math.Min(info.CurrentFileIndex, safeTotal));

        progressSummaryLabel.Text = info.TotalFiles > 0
            ? $"目前進度：{Math.Min(info.CurrentFileIndex, info.TotalFiles)}/{info.TotalFiles}"
            : "目前進度：準備中";

        SetStatus(info.Message);

        if (!string.Equals(lastProgressMessage, info.Message, StringComparison.Ordinal))
        {
            AppendProgressLine(info.Message);
            lastProgressMessage = info.Message;
        }
    }

    private void ResetProgressUi(BatchProcessingMode mode)
    {
        lastProgressMessage = string.Empty;
        progressBar.Minimum = 0;
        progressBar.Maximum = 1;
        progressBar.Value = 0;
        progressLogTextBox.Clear();
        progressSummaryLabel.Text = mode == BatchProcessingMode.SearchExistingTranscriptsOnly
            ? "準備開始搜尋既有逐字稿..."
            : "準備開始完整處理...";
        AppendProgressLine(progressSummaryLabel.Text);
        SetStatus(progressSummaryLabel.Text);
    }

    private void AppendProgressLine(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";

        if (string.IsNullOrWhiteSpace(progressLogTextBox.Text))
        {
            progressLogTextBox.Text = line;
        }
        else
        {
            progressLogTextBox.AppendText(Environment.NewLine + line);
        }

        progressLogTextBox.SelectionStart = progressLogTextBox.TextLength;
        progressLogTextBox.ScrollToCaret();
    }

    private void BrowseSourceFolderButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "選擇來源資料夾。完整處理可放音檔；只搜尋既有逐字稿可放 .txt。",
            ShowNewFolderButton = false,
        };

        if (!string.IsNullOrWhiteSpace(sourceFolderTextBox.Text))
        {
            dialog.SelectedPath = sourceFolderTextBox.Text.Trim();
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            sourceFolderTextBox.Text = dialog.SelectedPath;
        }
    }

    private void ImportSynonymsButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "匯入 synonyms.json",
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var result = synonymStore.ImportFrom(dialog.FileName);
            RefreshSynonymSummary(result.Summary);

            var message = string.IsNullOrWhiteSpace(result.BackupFilePath)
                ? "已匯入新的同義詞設定。"
                : "已匯入新的同義詞設定，原設定已備份到：" + Environment.NewLine + result.BackupFilePath;

            AppendProgressLine("已匯入同義詞設定：" + dialog.FileName);
            SetStatus("已匯入新的同義詞設定。");
            MessageBox.Show(this, message, "匯入完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (SearchValidationException ex)
        {
            MessageBox.Show(this, ex.Message, "匯入失敗", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            SetStatus("匯入同義詞設定失敗。");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "匯入失敗", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetStatus("匯入同義詞設定時發生錯誤。");
        }
    }

    private void ExportSynonymsButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "匯出 synonyms.json",
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
            FileName = "synonyms_" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".json",
            AddExtension = true,
            DefaultExt = "json",
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var exportedPath = synonymStore.ExportTo(dialog.FileName);
            var summary = synonymStore.EnsureReady();
            RefreshSynonymSummary(summary);

            AppendProgressLine("已匯出同義詞設定：" + exportedPath);
            SetStatus("已匯出同義詞設定。");
            MessageBox.Show(
                this,
                "已匯出目前的同義詞設定：" + Environment.NewLine + exportedPath,
                "匯出完成",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (SearchValidationException ex)
        {
            MessageBox.Show(this, ex.Message, "匯出失敗", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            SetStatus("匯出同義詞設定失敗。");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "匯出失敗", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetStatus("匯出同義詞設定時發生錯誤。");
        }
    }

    private void ClearButton_Click(object? sender, EventArgs e)
    {
        lastProgressMessage = string.Empty;
        progressBar.Minimum = 0;
        progressBar.Maximum = 1;
        progressBar.Value = 0;
        progressSummaryLabel.Text = "尚未開始";
        progressLogTextBox.Text = "這裡會顯示每一個檔案的處理進度。";
        SetStatus("已清除進度記錄。");
    }

    private void OpenOutputFolderButton_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(lastOutputDirectory) || !Directory.Exists(lastOutputDirectory))
        {
            MessageBox.Show(this, "目前沒有可開啟的來源資料夾。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = lastOutputDirectory,
            UseShellExecute = true,
        });
    }

    private void ToggleBusyState(bool isBusy)
    {
        fullProcessButton.Enabled = !isBusy;
        searchOnlyButton.Enabled = !isBusy;
        clearButton.Enabled = !isBusy;
        browseSourceFolderButton.Enabled = !isBusy;
        importSynonymsButton.Enabled = !isBusy;
        exportSynonymsButton.Enabled = !isBusy;
        openOutputFolderButton.Enabled = !isBusy && Directory.Exists(lastOutputDirectory);
        keywordsTextBox.Enabled = !isBusy;
        sourceFolderTextBox.Enabled = !isBusy;
        UseWaitCursor = isBusy;
    }

    private void SetStatus(string message)
    {
        statusLabel.Text = message;
    }

    private void InitializeManagedSynonyms()
    {
        try
        {
            var summary = synonymStore.EnsureReady();
            RefreshSynonymSummary(summary);
        }
        catch (Exception ex)
        {
            synonymsSummaryTextBox.Text = "內建同義詞資料初始化失敗。";
            toolTip.SetToolTip(synonymsSummaryTextBox, ex.Message);
        }
    }

    private void RefreshSynonymSummary(SynonymFileSummary summary)
    {
        synonymsSummaryTextBox.Text =
            $"內建同義詞 {summary.TotalGroups} 組，啟用 {summary.EnabledGroups} 組，最後更新 {summary.LastUpdatedTime:yyyy/MM/dd HH:mm:ss}";
        toolTip.SetToolTip(synonymsSummaryTextBox, summary.ManagedFilePath);
    }

    private static Label CreateFieldLabel(string text) =>
        new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 10, 0),
        };

    private static TextBox CreateTextBox(string placeholderText) =>
        new()
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 10, 4),
            PlaceholderText = placeholderText,
        };

    private static TextBox CreateReadOnlyTextBox() =>
        new()
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 10, 4),
            ReadOnly = true,
            TabStop = false,
            BackColor = SystemColors.Window,
        };

    private static FlowLayoutPanel CreateActionHostPanel(params Control[] controls)
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };

        foreach (var control in controls)
        {
            panel.Controls.Add(control);
        }

        return panel;
    }

    private static Button CreateActionButton(string text, EventHandler clickHandler)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(84, 34),
            Margin = new Padding(0, 4, 8, 4),
        };
        button.Click += clickHandler;
        return button;
    }
}
