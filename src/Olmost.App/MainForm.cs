using System.Diagnostics;
using Olmost.Core;

namespace Olmost.App;

public sealed class MainForm : Form
{
    private readonly IAudioBatchProcessor batchProcessor;
    private readonly TextBox keywordsTextBox;
    private readonly TextBox sourceFolderTextBox;
    private readonly TextBox synonymsTextBox;
    private readonly Button fullProcessButton;
    private readonly Button searchOnlyButton;
    private readonly Button clearButton;
    private readonly Button browseSourceFolderButton;
    private readonly Button browseSynonymsButton;
    private readonly Button openOutputFolderButton;
    private readonly ProgressBar progressBar;
    private readonly Label progressSummaryLabel;
    private readonly TextBox progressLogTextBox;
    private readonly ToolStripStatusLabel statusLabel;

    private string lastOutputDirectory = string.Empty;
    private string lastProgressMessage = string.Empty;

    public MainForm(IAudioBatchProcessor batchProcessor)
    {
        this.batchProcessor = batchProcessor;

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
        inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88F));
        inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));

        keywordsTextBox = CreateTextBox("可輸入多組關鍵字，例如 遺產||繼承；留白則自動使用 synonyms.json");
        sourceFolderTextBox = CreateTextBox("完整處理可放音檔；重複搜尋可放既有逐字稿 .txt");
        synonymsTextBox = CreateTextBox("選擇 synonyms.json");

        browseSourceFolderButton = CreateActionButton("選擇", BrowseSourceFolderButton_Click);
        browseSynonymsButton = CreateActionButton("選擇", BrowseSynonymsButton_Click);

        inputLayout.Controls.Add(CreateFieldLabel("關鍵字"), 0, 0);
        inputLayout.Controls.Add(keywordsTextBox, 1, 0);
        inputLayout.SetColumnSpan(keywordsTextBox, 2);

        inputLayout.Controls.Add(CreateFieldLabel("來源資料夾"), 0, 1);
        inputLayout.Controls.Add(sourceFolderTextBox, 1, 1);
        inputLayout.Controls.Add(browseSourceFolderButton, 2, 1);

        inputLayout.Controls.Add(CreateFieldLabel("synonyms.json"), 0, 2);
        inputLayout.Controls.Add(synonymsTextBox, 1, 2);
        inputLayout.Controls.Add(browseSynonymsButton, 2, 2);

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
        clearButton = CreateActionButton("清除進度", ClearButton_Click);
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
            Text = "等待開始...",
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
            Text = "按下開始後，這裡會顯示逐檔處理進度。",
        };

        progressLayout.Controls.Add(progressBar, 0, 0);
        progressLayout.Controls.Add(progressSummaryLabel, 0, 1);
        progressLayout.Controls.Add(progressLogTextBox, 0, 2);
        progressGroup.Controls.Add(progressLayout);

        var statusStrip = new StatusStrip();
        statusLabel = new ToolStripStatusLabel
        {
            Text = "請選擇來源資料夾與 synonyms.json。",
        };
        statusStrip.Items.Add(statusLabel);

        rootLayout.Controls.Add(inputGroup, 0, 0);
        rootLayout.Controls.Add(actionPanel, 0, 1);
        rootLayout.Controls.Add(progressGroup, 0, 2);
        rootLayout.Controls.Add(statusStrip, 0, 3);

        Controls.Add(rootLayout);
        ApplyDefaultPaths();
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
            var request = new BatchProcessRequest
            {
                RawKeywords = keywordsTextBox.Text,
                AudioFolderPath = sourceFolderTextBox.Text,
                SynonymsPath = synonymsTextBox.Text,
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

            progressSummaryLabel.Text = $"已完成。模式: {modeLabel}";
            progressBar.Value = progressBar.Maximum;
            SetStatus($"處理完成。模式: {modeLabel}，共產生 {response.Summary.HtmlReportPaths.Count} 份報表。");

            AppendProgressLine($"完成，共產生 {response.Summary.HtmlReportPaths.Count} 份報表。");

            if (!string.IsNullOrWhiteSpace(response.Summary.TextSummaryPath))
            {
                AppendProgressLine("已輸出批次摘要: " + response.Summary.TextSummaryPath);
            }

            if (response.Summary.HtmlReportPaths.Count > 0)
            {
                AppendProgressLine("第一個報表: " + response.Summary.HtmlReportPaths[0]);
            }

            MessageBox.Show(
                this,
                "批次處理完成。" + Environment.NewLine +
                "你可以直接到來源資料夾查看 `*_逐字檔_yyyyMMddHHmmss.txt` 與 `*_Report_yyyyMMddHHmmss.html`。",
                "完成",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (SearchValidationException ex)
        {
            MessageBox.Show(this, ex.Message, "輸入資料有問題", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            progressSummaryLabel.Text = "處理失敗，請檢查欄位設定。";
            AppendProgressLine("失敗: " + ex.Message);
            SetStatus("處理失敗，請檢查欄位設定。");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "發生錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
            progressSummaryLabel.Text = "處理中發生未預期錯誤。";
            AppendProgressLine("錯誤: " + ex.Message);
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
            ? $"目前進度: {Math.Min(info.CurrentFileIndex, info.TotalFiles)}/{info.TotalFiles}"
            : "目前進度: 準備中";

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
            Description = "選擇來源資料夾。完整處理可放音檔，只搜尋既有逐字稿可放 .txt。",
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

    private void BrowseSynonymsButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "選擇 synonyms.json",
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };

        if (!string.IsNullOrWhiteSpace(synonymsTextBox.Text))
        {
            dialog.FileName = synonymsTextBox.Text.Trim();
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            synonymsTextBox.Text = dialog.FileName;
        }
    }

    private void ClearButton_Click(object? sender, EventArgs e)
    {
        lastProgressMessage = string.Empty;
        progressBar.Minimum = 0;
        progressBar.Maximum = 1;
        progressBar.Value = 0;
        progressSummaryLabel.Text = "等待開始...";
        progressLogTextBox.Text = "按下開始後，這裡會顯示逐檔處理進度。";
        SetStatus("進度已清除。");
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
        browseSynonymsButton.Enabled = !isBusy;
        openOutputFolderButton.Enabled = !isBusy && Directory.Exists(lastOutputDirectory);
        keywordsTextBox.Enabled = !isBusy;
        sourceFolderTextBox.Enabled = !isBusy;
        synonymsTextBox.Enabled = !isBusy;
        UseWaitCursor = isBusy;
    }

    private void SetStatus(string message)
    {
        statusLabel.Text = message;
    }

    private void ApplyDefaultPaths()
    {
        foreach (var baseDirectory in EnumerateProbeDirectories())
        {
            var candidatePath = Path.Combine(baseDirectory, "synonyms.json");
            if (File.Exists(candidatePath))
            {
                synonymsTextBox.Text = candidatePath;
                return;
            }
        }
    }

    private static IEnumerable<string> EnumerateProbeDirectories()
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var currentDirectory = new DirectoryInfo(AppContext.BaseDirectory);

        while (currentDirectory is not null)
        {
            if (visited.Add(currentDirectory.FullName))
            {
                yield return currentDirectory.FullName;
            }

            currentDirectory = currentDirectory.Parent;
        }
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

    private static Button CreateActionButton(string text, EventHandler clickHandler)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(84, 34),
            Margin = new Padding(0, 4, 0, 4),
        };
        button.Click += clickHandler;
        return button;
    }
}
