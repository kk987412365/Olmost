using System.Text;
using System.Text.RegularExpressions;

namespace Olmost.Core;

public interface IAudioConverter
{
    void ConvertToWhisperWave(string inputPath, string outputPath);
}

public interface IAudioTranscriber
{
    string ModelPath { get; }

    Task<string> TranscribeAsync(string wavePath, CancellationToken cancellationToken = default);
}

public interface IAudioBatchProcessor
{
    Task<BatchProcessResponse> ProcessAsync(
        BatchProcessRequest request,
        IProgress<BatchProgressInfo>? progress = null,
        CancellationToken cancellationToken = default);
}

public sealed class WhisperModelLocator
{
    private static readonly string[] PreferredModelNames =
    [
        "ggml-medium.bin",
        "ggml-small.bin",
        "ggml-base.bin",
    ];

    public string ResolveModelPath()
    {
        var environmentPath = Environment.GetEnvironmentVariable("OLMOST_MODEL_PATH");
        if (!string.IsNullOrWhiteSpace(environmentPath) && File.Exists(environmentPath))
        {
            return Path.GetFullPath(environmentPath);
        }

        foreach (var probeDirectory in EnumerateProbeDirectories())
        {
            foreach (var candidatePath in EnumerateCandidatePaths(probeDirectory))
            {
                if (File.Exists(candidatePath))
                {
                    return candidatePath;
                }
            }
        }

        throw new InvalidOperationException(
            "找不到 Whisper 模型檔。請把 ggml-base.bin / ggml-small.bin / ggml-medium.bin 放到程式資料夾、models 資料夾，或設定 OLMOST_MODEL_PATH。");
    }

    private static IEnumerable<string> EnumerateProbeDirectories()
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var currentDirectories = new[]
        {
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory(),
        };

        foreach (var currentDirectory in currentDirectories)
        {
            var directory = new DirectoryInfo(currentDirectory);

            while (directory is not null)
            {
                if (visited.Add(directory.FullName))
                {
                    yield return directory.FullName;
                }

                directory = directory.Parent;
            }
        }
    }

    private static IEnumerable<string> EnumerateCandidatePaths(string probeDirectory)
    {
        foreach (var modelName in PreferredModelNames)
        {
            yield return Path.Combine(probeDirectory, modelName);
            yield return Path.Combine(probeDirectory, "models", modelName);
        }
    }
}

public sealed class AudioBatchProcessor : IAudioBatchProcessor
{
    private static readonly string[] SupportedAudioExtensions =
    [
        ".wav",
        ".mp3",
        ".m4a",
        ".aac",
        ".flac",
        ".wma",
    ];

    private readonly IAudioConverter audioConverter;
    private readonly IAudioTranscriber audioTranscriber;

    public AudioBatchProcessor(IAudioConverter audioConverter, IAudioTranscriber audioTranscriber)
    {
        this.audioConverter = audioConverter;
        this.audioTranscriber = audioTranscriber;
    }

    public async Task<BatchProcessResponse> ProcessAsync(
        BatchProcessRequest request,
        IProgress<BatchProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var sourceFolderPath = SearchEngine.ValidateFolder(request.AudioFolderPath);
        var summaryOutputDirectory = EnsureOptionalSummaryOutputFolder(request.OutputFolderPath);
        var audioFiles = EnumerateAudioFiles(sourceFolderPath);
        var transcriptFiles = SearchEngine.IterTextFiles(sourceFolderPath);
        var isSearchOnlyMode = ResolveProcessingMode(request.ProcessingMode, audioFiles.Count, transcriptFiles.Count);
        var batchId = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        var outputTimestamp = DateTime.Now.ToString("yyyyMMddHHmmss");
        var tempDirectory = isSearchOnlyMode
            ? string.Empty
            : Path.Combine(Path.GetTempPath(), "Olmost", "temp_" + batchId);

        var response = new BatchProcessResponse();
        response.Summary.UsedExistingTranscriptsOnly = isSearchOnlyMode;
        response.Summary.AudioFilesDiscovered = audioFiles.Count;
        response.Summary.ModelPath = isSearchOnlyMode ? "N/A" : audioTranscriber.ModelPath;
        response.Summary.RunOutputDirectory = sourceFolderPath;
        response.Summary.TranscriptOutputDirectory = sourceFolderPath;
        response.Summary.ReportOutputDirectory = sourceFolderPath;
        response.Summary.TempOutputDirectory = tempDirectory;

        try
        {
            if (isSearchOnlyMode)
            {
                ReportProgress(
                    progress,
                    0,
                    transcriptFiles.Count,
                    string.Empty,
                    $"開始搜尋既有逐字稿，共 {transcriptFiles.Count} 份。");

                await ProcessExistingTranscriptsAsync(
                    transcriptFiles,
                    outputTimestamp,
                    request,
                    response,
                    progress,
                    cancellationToken);
            }
            else
            {
                Directory.CreateDirectory(tempDirectory);

                ReportProgress(
                    progress,
                    0,
                    audioFiles.Count,
                    string.Empty,
                    $"開始完整處理，共 {audioFiles.Count} 個音檔。");

                await ProcessAudioFilesAsync(
                    audioFiles,
                    tempDirectory,
                    outputTimestamp,
                    request,
                    response,
                    progress,
                    cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(summaryOutputDirectory))
            {
                response.Summary.TextSummaryPath = await SaveBatchSummaryAsync(
                    response,
                    summaryOutputDirectory,
                    batchId,
                    cancellationToken);

                ReportProgress(
                    progress,
                    response.SearchResponse.Summary.TotalFilesScanned,
                    response.SearchResponse.Summary.TotalFilesScanned,
                    response.Summary.TextSummaryPath,
                    "已輸出批次摘要。");
            }

            ReportProgress(
                progress,
                response.SearchResponse.Summary.TotalFilesScanned,
                response.SearchResponse.Summary.TotalFilesScanned,
                string.Empty,
                $"處理完成，共產生 {response.Summary.HtmlReportPaths.Count} 份報表。");

            return response;
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(tempDirectory))
            {
                TryDeleteDirectory(tempDirectory);
                response.Summary.TempOutputDirectory = string.Empty;
            }
        }
    }

    private async Task ProcessAudioFilesAsync(
        List<string> audioFiles,
        string tempDirectory,
        string outputTimestamp,
        BatchProcessRequest request,
        BatchProcessResponse response,
        IProgress<BatchProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        var aggregateResponse = CreateAggregateSearchResponse();

        for (var index = 0; index < audioFiles.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var audioFilePath = audioFiles[index];
            var fileName = Path.GetFileName(audioFilePath);
            ReportProgress(
                progress,
                index + 1,
                audioFiles.Count,
                audioFilePath,
                $"{index + 1}/{audioFiles.Count} 正在處理 {fileName}");

            try
            {
                var tempWavePath = Path.Combine(tempDirectory, Path.GetFileNameWithoutExtension(audioFilePath) + "_" + index + ".wav");
                var transcriptPath = BuildTranscriptPathForAudio(audioFilePath, outputTimestamp);
                var reportPath = BuildReportPathForAudio(audioFilePath, outputTimestamp);

                audioConverter.ConvertToWhisperWave(audioFilePath, tempWavePath);
                var transcript = await audioTranscriber.TranscribeAsync(tempWavePath, cancellationToken);
                await File.WriteAllTextAsync(
                    transcriptPath,
                    transcript,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
                    cancellationToken);

                var singleResponse = SearchEngine.ExecuteSingleTranscript(
                    new SearchRequest
                    {
                        RawKeywords = request.RawKeywords,
                        FolderPath = Path.GetDirectoryName(transcriptPath) ?? string.Empty,
                        SynonymsPath = request.SynonymsPath,
                        SourcePathMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        {
                            [transcriptPath] = audioFilePath,
                        },
                    },
                    transcriptPath);

                var savedReportPath = HtmlReportBuilder.SaveReportAs(singleResponse, reportPath);
                AttachReportPath(singleResponse, savedReportPath);

                response.Summary.AudioFilesProcessed++;
                response.Summary.TranscriptFilesCreated++;
                response.Transcripts.Add(new TranscriptArtifact
                {
                    AudioFilePath = audioFilePath,
                    TranscriptFilePath = transcriptPath,
                    HtmlReportPath = savedReportPath,
                });
                response.Summary.HtmlReportPaths.Add(savedReportPath);

                MergeSearchResponse(aggregateResponse, singleResponse);

                ReportProgress(
                    progress,
                    index + 1,
                    audioFiles.Count,
                    audioFilePath,
                    $"{index + 1}/{audioFiles.Count} 已完成 {fileName}");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                response.Summary.FailedAudioFiles++;
                response.Summary.FailedAudioFilePaths.Add(audioFilePath + " | " + ex.Message);

                ReportProgress(
                    progress,
                    index + 1,
                    audioFiles.Count,
                    audioFilePath,
                    $"{index + 1}/{audioFiles.Count} 處理失敗 {fileName} | {ex.Message}");
            }
        }

        FinalizeAggregateReports(response, aggregateResponse);
    }

    private async Task ProcessExistingTranscriptsAsync(
        List<string> transcriptFiles,
        string outputTimestamp,
        BatchProcessRequest request,
        BatchProcessResponse response,
        IProgress<BatchProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        var aggregateResponse = CreateAggregateSearchResponse();

        for (var index = 0; index < transcriptFiles.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var transcriptPath = transcriptFiles[index];
            var fileName = Path.GetFileName(transcriptPath);
            ReportProgress(
                progress,
                index + 1,
                transcriptFiles.Count,
                transcriptPath,
                $"{index + 1}/{transcriptFiles.Count} 正在搜尋 {fileName}");

            try
            {
                var singleResponse = SearchEngine.ExecuteSingleTranscript(
                    new SearchRequest
                    {
                        RawKeywords = request.RawKeywords,
                        FolderPath = Path.GetDirectoryName(transcriptPath) ?? string.Empty,
                        SynonymsPath = request.SynonymsPath,
                    },
                    transcriptPath);

                var reportPath = BuildReportPathForTranscript(transcriptPath, outputTimestamp);
                var savedReportPath = HtmlReportBuilder.SaveReportAs(singleResponse, reportPath);
                AttachReportPath(singleResponse, savedReportPath);

                response.Transcripts.Add(new TranscriptArtifact
                {
                    TranscriptFilePath = transcriptPath,
                    HtmlReportPath = savedReportPath,
                });
                response.Summary.HtmlReportPaths.Add(savedReportPath);

                MergeSearchResponse(aggregateResponse, singleResponse);

                ReportProgress(
                    progress,
                    index + 1,
                    transcriptFiles.Count,
                    transcriptPath,
                    $"{index + 1}/{transcriptFiles.Count} 已完成 {fileName}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ReportProgress(
                    progress,
                    index + 1,
                    transcriptFiles.Count,
                    transcriptPath,
                    $"{index + 1}/{transcriptFiles.Count} 處理失敗 {fileName} | {ex.Message}");

                throw;
            }

            await Task.Yield();
        }

        FinalizeAggregateReports(response, aggregateResponse);
    }

    private static void ReportProgress(
        IProgress<BatchProgressInfo>? progress,
        int currentFileIndex,
        int totalFiles,
        string currentFilePath,
        string message)
    {
        progress?.Report(new BatchProgressInfo
        {
            CurrentFileIndex = currentFileIndex,
            TotalFiles = totalFiles,
            CurrentFilePath = currentFilePath,
            Message = message,
        });
    }

    private static SearchResponse CreateAggregateSearchResponse() => new();

    private static void MergeSearchResponse(SearchResponse aggregateResponse, SearchResponse singleResponse)
    {
        if (aggregateResponse.Summary.Keywords.Count == 0)
        {
            foreach (var keyword in singleResponse.Summary.Keywords)
            {
                aggregateResponse.Summary.Keywords.Add(keyword);
            }

            foreach (var expandedKeyword in singleResponse.Summary.ExpandedKeywords)
            {
                aggregateResponse.Summary.ExpandedKeywords.Add(expandedKeyword);
            }

            aggregateResponse.Summary.UsedAutomaticKeywords = singleResponse.Summary.UsedAutomaticKeywords;
        }

        aggregateResponse.Summary.TotalFilesScanned += singleResponse.Summary.TotalFilesScanned;
        aggregateResponse.Summary.MatchedFiles += singleResponse.Summary.MatchedFiles;
        aggregateResponse.Summary.FailedFiles += singleResponse.Summary.FailedFiles;
        aggregateResponse.Summary.TotalMatchOccurrences += singleResponse.Summary.TotalMatchOccurrences;

        foreach (var failedPath in singleResponse.Summary.FailedFilePaths)
        {
            aggregateResponse.Summary.FailedFilePaths.Add(failedPath);
        }

        foreach (var reportPath in singleResponse.Summary.HtmlReportPaths)
        {
            aggregateResponse.Summary.HtmlReportPaths.Add(reportPath);
        }

        foreach (var result in singleResponse.Results)
        {
            aggregateResponse.Results.Add(CloneResultItem(result, aggregateResponse.Results.Count + 1));
        }
    }

    private static SearchResultItem CloneResultItem(SearchResultItem source, int sequenceNumber)
    {
        var clone = new SearchResultItem
        {
            SequenceNumber = sequenceNumber,
            FileName = source.FileName,
            FilePath = source.FilePath,
            MatchedKeyword = source.MatchedKeyword,
            ContextBefore = source.ContextBefore,
            MatchedText = source.MatchedText,
            ContextAfter = source.ContextAfter,
            MatchTimeRange = source.MatchTimeRange,
            HasLeadingEllipsis = source.HasLeadingEllipsis,
            HasTrailingEllipsis = source.HasTrailingEllipsis,
            MatchIndex = source.MatchIndex,
            OriginalSourcePath = source.OriginalSourcePath,
        };

        foreach (var keyword in source.SourceKeywords)
        {
            clone.SourceKeywords.Add(keyword);
        }

        return clone;
    }

    private static void AttachReportPath(SearchResponse response, string reportPath)
    {
        response.Summary.HtmlReportPath = reportPath;
        response.Summary.HtmlReportPaths.Add(reportPath);
    }

    private static void FinalizeAggregateReports(BatchProcessResponse response, SearchResponse aggregateResponse)
    {
        response.SearchResponse = aggregateResponse;

        if (response.Summary.HtmlReportPaths.Count > 0)
        {
            response.Summary.HtmlReportPath = response.Summary.HtmlReportPaths[0];
        }

        if (aggregateResponse.Summary.HtmlReportPaths.Count > 0)
        {
            aggregateResponse.Summary.HtmlReportPath = aggregateResponse.Summary.HtmlReportPaths[0];
        }
    }

    private static bool ResolveProcessingMode(BatchProcessingMode mode, int audioFileCount, int transcriptFileCount)
    {
        return mode switch
        {
            BatchProcessingMode.TranscribeThenSearch => ResolveTranscribeMode(audioFileCount),
            BatchProcessingMode.SearchExistingTranscriptsOnly => ResolveSearchOnlyMode(transcriptFileCount),
            _ => ResolveAutoMode(audioFileCount, transcriptFileCount),
        };
    }

    private static bool ResolveTranscribeMode(int audioFileCount)
    {
        if (audioFileCount == 0)
        {
            throw new SearchValidationException("完整處理模式需要來源資料夾內至少有一個支援的語音檔。");
        }

        return false;
    }

    private static bool ResolveSearchOnlyMode(int transcriptFileCount)
    {
        if (transcriptFileCount == 0)
        {
            throw new SearchValidationException("只搜尋既有逐字稿模式需要來源資料夾內至少有一個 .txt 文字檔。");
        }

        return true;
    }

    private static bool ResolveAutoMode(int audioFileCount, int transcriptFileCount)
    {
        if (audioFileCount > 0)
        {
            return false;
        }

        if (transcriptFileCount > 0)
        {
            return true;
        }

        throw new SearchValidationException("指定的來源資料夾內找不到支援的語音檔，也找不到可重複搜尋的逐字稿文字檔。");
    }

    private static string EnsureOptionalSummaryOutputFolder(string outputFolderPath)
    {
        if (string.IsNullOrWhiteSpace(outputFolderPath))
        {
            return string.Empty;
        }

        string fullPath;

        try
        {
            fullPath = Path.GetFullPath(outputFolderPath.Trim());
        }
        catch (Exception ex)
        {
            throw new SearchValidationException("摘要資料夾路徑格式不正確。", ex);
        }

        if (File.Exists(fullPath))
        {
            throw new SearchValidationException("摘要輸出路徑目前是檔案，不是資料夾: " + fullPath);
        }

        Directory.CreateDirectory(fullPath);
        return fullPath;
    }

    private static List<string> EnumerateAudioFiles(string audioFolderPath)
    {
        try
        {
            return Directory
                .EnumerateFiles(audioFolderPath, "*", SearchOption.AllDirectories)
                .Where(path => SupportedAudioExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            throw new SearchValidationException("讀取來源資料夾失敗: " + audioFolderPath, ex);
        }
    }

    private static async Task<string> SaveBatchSummaryAsync(
        BatchProcessResponse response,
        string summaryOutputDirectory,
        string batchId,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(summaryOutputDirectory);

        var summaryFilePath = Path.Combine(summaryOutputDirectory, "batch_summary_" + batchId + ".txt");
        await File.WriteAllTextAsync(
            summaryFilePath,
            BatchResultFormatter.BuildSummaryLog(response),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
            cancellationToken);

        return summaryFilePath;
    }

    private static string BuildTranscriptPathForAudio(string audioFilePath, string outputTimestamp)
    {
        var directory = Path.GetDirectoryName(audioFilePath)!;
        var fileName = Path.GetFileNameWithoutExtension(audioFilePath);
        return Path.Combine(directory, fileName + "_逐字檔_" + outputTimestamp + ".txt");
    }

    private static string BuildReportPathForAudio(string audioFilePath, string outputTimestamp)
    {
        var directory = Path.GetDirectoryName(audioFilePath)!;
        var fileName = Path.GetFileNameWithoutExtension(audioFilePath);
        return Path.Combine(directory, fileName + "_Report_" + outputTimestamp + ".html");
    }

    private static string BuildReportPathForTranscript(string transcriptPath, string outputTimestamp)
    {
        var directory = Path.GetDirectoryName(transcriptPath)!;
        var transcriptFileName = Path.GetFileNameWithoutExtension(transcriptPath);
        var match = Regex.Match(
            transcriptFileName,
            @"^(?<base>.+?)_逐字檔(?:_(?<transcriptTimestamp>\d{14}))?$",
            RegexOptions.CultureInvariant);

        if (match.Success)
        {
            var baseName = match.Groups["base"].Value;
            var transcriptTimestamp = match.Groups["transcriptTimestamp"].Success
                ? match.Groups["transcriptTimestamp"].Value
                : string.Empty;

            var reportFileName = string.IsNullOrWhiteSpace(transcriptTimestamp)
                ? baseName + "_Report_" + outputTimestamp + ".html"
                : baseName + "_Report_" + transcriptTimestamp + "_" + outputTimestamp + ".html";

            return Path.Combine(directory, reportFileName);
        }

        return Path.Combine(directory, transcriptFileName + "_Report_" + outputTimestamp + ".html");
    }

    private static void TryDeleteDirectory(string directoryPath)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(directoryPath) && Directory.Exists(directoryPath))
            {
                Directory.Delete(directoryPath, true);
            }
        }
        catch
        {
        }
    }
}
