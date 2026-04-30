using System.Diagnostics;
using Olmost.Core;

namespace Olmost.App;

public sealed class MainForm : Form
{
    private readonly IAudioBatchProcessor batchProcessor;
    private readonly ManagedSynonymFileStore synonymStore;
    private readonly TextBox keywordsTextBox;
    private readonly TextBox sourceFolderTextBox;
    private readonly ComboBox modelComboBox;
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

        Text = "Olmost 語音逐字搜尋工具";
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
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 220F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var inputGroup = new GroupBox
        {
            Text = "搜尋設定",
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 12, 14, 12),
            Margin = Padding.Empty,
        };

        var inputLayout = new TableLayoutPanel
        {
            ColumnCount = 3,
            RowCount = 4,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160F));
        inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220F));
        inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));

        keywordsTextBox = CreateTextBox("輸入關鍵字，可用 || 分隔多組，例如 保單 || 理賠");
        sourceFolderTextBox = CreateTextBox("選擇含語音檔或既有逐字檔的資料夾");
        modelComboBox = CreateModelComboBox();
        synonymsSummaryTextBox = CreateReadOnlyTextBox();

        browseSourceFolderButton = CreateActionButton("瀏覽資料夾", BrowseSourceFolderButton_Click);
        importSynonymsButton = CreateActionButton("匯入同義詞", ImportSynonymsButton_Click);
        exportSynonymsButton = CreateActionButton("匯出同義詞", ExportSynonymsButton_Click);

        inputLayout.Controls.Add(CreateFieldLabel("關鍵字"), 0, 0);
        inputLayout.Controls.Add(keywordsTextBox, 1, 0);
        inputLayout.SetColumnSpan(keywordsTextBox, 2);

        inputLayout.Controls.Add(CreateFieldLabel("來源資料夾"), 0, 1);
        inputLayout.Controls.Add(sourceFolderTextBox, 1, 1);
        inputLayout.Controls.Add(CreateActionHostPanel(browseSourceFolderButton), 2, 1);

        inputLayout.Controls.Add(CreateFieldLabel("Whisper 模型"), 0, 2);
        inputLayout.Controls.Add(modelComboBox, 1, 2);
        inputLayout.Controls.Add(new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty }, 2, 2);

        inputLayout.Controls.Add(CreateFieldLabel("同義詞摘要"), 0, 3);
        inputLayout.Controls.Add(synonymsSummaryTextBox, 1, 3);
        inputLayout.Controls.Add(CreateActionHostPanel(importSynonymsButton, exportSynonymsButton), 2, 3);

        inputGroup.Controls.Add(inputLayout);

        var actionPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0, 12, 0, 12),
        };

        fullProcessButton = CreateActionButton("語音轉逐字後搜尋", FullProcessButton_Click);
        searchOnlyButton = CreateActionButton("只搜尋既有逐字稿", SearchOnlyButton_Click);
        clearButton = CreateActionButton("清除畫面", ClearButton_Click);
        openOutputFolderButton = CreateActionButton("開啟輸出資料夾", OpenOutputFolderButton_Click);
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
            Text = "等待開始",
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
            Text = "這裡會顯示每一步的處理訊息。",
        };

        progressLayout.Controls.Add(progressBar, 0, 0);
        progressLayout.Controls.Add(progressSummaryLabel, 0, 1);
        progressLayout.Controls.Add(progressLogTextBox, 0, 2);
        progressGroup.Controls.Add(progressLayout);

        var statusStrip = new StatusStrip();
        statusLabel = new ToolStripStatusLabel
        {
            Text = "請先選擇來源資料夾。",
        };
        statusStrip.Items.Add(statusLabel);

        rootLayout.Controls.Add(inputGroup, 0, 0);
        rootLayout.Controls.Add(actionPanel, 0, 1);
        rootLayout.Controls.Add(progressGroup, 0, 2);
        rootLayout.Controls.Add(statusStrip, 0, 3);

        Controls.Add(rootLayout);

        InitializeManagedSynonyms();
        RefreshModelOptions();
        SetStatus("準備完成，請輸入關鍵字並選擇來源資料夾。");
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
                PreferredModelName = GetSelectedModelName(),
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
                : "語音轉逐字後搜尋";

            progressSummaryLabel.Text = "處理完成：" + modeLabel;
            progressBar.Value = progressBar.Maximum;
            SetStatus($"處理完成：{modeLabel}，共輸出 {response.Summary.HtmlReportPaths.Count} 份報告。");

            AppendProgressLine($"處理完成，共輸出 {response.Summary.HtmlReportPaths.Count} 份報告。");

            if (!string.IsNullOrWhiteSpace(response.Summary.TextSummaryPath))
            {
                AppendProgressLine("摘要檔：" + response.Summary.TextSummaryPath);
            }

            if (response.Summary.HtmlReportPaths.Count > 0)
            {
                AppendProgressLine("第一份報告：" + response.Summary.HtmlReportPaths[0]);
            }

            MessageBox.Show(
                this,
                "批次處理完成。",                 
                "處理完成",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (SearchValidationException ex)
        {
            MessageBox.Show(this, ex.Message, "輸入資料有誤", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            progressSummaryLabel.Text = "處理失敗：請檢查輸入資料";
            AppendProgressLine("失敗：" + ex.Message);
            SetStatus("處理失敗：請檢查輸入資料。");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "發生未預期錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
            progressSummaryLabel.Text = "處理失敗：發生未預期錯誤";
            AppendProgressLine("例外：" + ex.Message);
            SetStatus("處理失敗：發生未預期錯誤。");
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
            ? $"處理進度：{Math.Min(info.CurrentFileIndex, info.TotalFiles)}/{info.TotalFiles}"
            : "處理中...";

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
            ? "準備搜尋既有逐字稿..."
            : "準備進行語音轉逐字...";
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
            Description = "選擇含語音檔或逐字檔的資料夾。",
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
                ? "匯入完成，已更新目前使用的同義詞檔。"
                : "匯入完成，已更新目前使用的同義詞檔，並建立備份：" + Environment.NewLine + result.BackupFilePath;

            AppendProgressLine("已匯入同義詞：" + dialog.FileName);
            SetStatus("匯入同義詞完成。");
            MessageBox.Show(this, message, "匯入完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (SearchValidationException ex)
        {
            MessageBox.Show(this, ex.Message, "匯入失敗", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            SetStatus("匯入同義詞失敗。");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "匯入失敗", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetStatus("匯入同義詞時發生未預期錯誤。");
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

            AppendProgressLine("已匯出同義詞：" + exportedPath);
            SetStatus("匯出同義詞完成。");
            MessageBox.Show(
                this,
                "目前使用中的同義詞檔已匯出到：" + Environment.NewLine + exportedPath,
                "匯出完成",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (SearchValidationException ex)
        {
            MessageBox.Show(this, ex.Message, "匯出失敗", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            SetStatus("匯出同義詞失敗。");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "匯出失敗", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetStatus("匯出同義詞時發生未預期錯誤。");
        }
    }

    private void ClearButton_Click(object? sender, EventArgs e)
    {
        lastProgressMessage = string.Empty;
        progressBar.Minimum = 0;
        progressBar.Maximum = 1;
        progressBar.Value = 0;
        progressSummaryLabel.Text = "等待開始";
        progressLogTextBox.Text = "這裡會顯示每一步的處理訊息。";
        SetStatus("已清除處理紀錄。");
    }

    private void OpenOutputFolderButton_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(lastOutputDirectory) || !Directory.Exists(lastOutputDirectory))
        {
            MessageBox.Show(this, "目前沒有可開啟的輸出資料夾。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
        modelComboBox.Enabled = !isBusy;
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
            synonymsSummaryTextBox.Text = "無法讀取同義詞設定。";
            toolTip.SetToolTip(synonymsSummaryTextBox, ex.Message);
        }
    }

    private void RefreshSynonymSummary(SynonymFileSummary summary)
    {
        synonymsSummaryTextBox.Text =
            $"群組 {summary.TotalGroups} 組，啟用 {summary.EnabledGroups} 組，更新時間 {summary.LastUpdatedTime:yyyy/MM/dd HH:mm:ss}";
        toolTip.SetToolTip(synonymsSummaryTextBox, summary.ManagedFilePath);
    }

    private string GetSelectedModelName() =>
        modelComboBox.SelectedItem is ModelOption option
            ? option.ModelName
            : WhisperModelLocator.DefaultModelName;

    private void RefreshModelOptions()
    {
        var selectedModelName = modelComboBox.SelectedItem is ModelOption option
            ? option.ModelName
            : WhisperModelLocator.DefaultModelName;
        var modelOptions = WhisperModelLocator.SupportedModelNames
            .Select(modelName => new ModelOption(modelName))
            .ToArray();

        modelComboBox.BeginUpdate();

        try
        {
            modelComboBox.Items.Clear();
            modelComboBox.Items.AddRange(modelOptions);

            var selectedOption = modelOptions.FirstOrDefault(item =>
                                     string.Equals(item.ModelName, selectedModelName, StringComparison.OrdinalIgnoreCase))
                                 ?? modelOptions.FirstOrDefault(item =>
                                     string.Equals(item.ModelName, WhisperModelLocator.DefaultModelName, StringComparison.OrdinalIgnoreCase))
                                 ?? modelOptions.FirstOrDefault();

            modelComboBox.SelectedItem = selectedOption;
        }
        finally
        {
            modelComboBox.EndUpdate();
        }

        toolTip.SetToolTip(
            modelComboBox,
            "模型清單會自動掃描執行目錄與 models 資料夾。新增 ggml-*.bin 後，重新展開下拉選單就能看到。");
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

    private ComboBox CreateModelComboBox()
    {
        var comboBox = new ComboBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 10, 4),
            DropDownStyle = ComboBoxStyle.DropDownList,
        };

        comboBox.DropDown += (_, _) => RefreshModelOptions();
        return comboBox;
    }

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
            MinimumSize = new Size(96, 34),
            Margin = new Padding(0, 4, 8, 4),
        };
        button.Click += clickHandler;
        return button;
    }

    private sealed class ModelOption
    {
        public ModelOption(string modelName)
        {
            ModelName = modelName;
        }

        public string ModelName { get; }

        public string DisplayName => Path.GetFileNameWithoutExtension(ModelName);

        public override string ToString() => DisplayName;
    }
}
