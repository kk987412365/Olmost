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

    string ResolveModelPath(string preferredModelName = "");

    Task<string> TranscribeAsync(
        string wavePath,
        string preferredModelName = "",
        CancellationToken cancellationToken = default);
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
    public const string DefaultModelName = "ggml-medium.bin";

    private static readonly string[] PreferredModelNames =
    [
        DefaultModelName,
        "ggml-small.bin",
        "ggml-base.bin",
    ];

    public static IReadOnlyList<string> SupportedModelNames => GetSupportedModelNames();

    public string ResolveModelPath(string preferredModelName = "")
    {
        var normalizedModelName = NormalizeModelName(preferredModelName);
        var environmentPath = Environment.GetEnvironmentVariable("OLMOST_MODEL_PATH");

        if (!string.IsNullOrWhiteSpace(environmentPath) && File.Exists(environmentPath))
        {
            var fullEnvironmentPath = Path.GetFullPath(environmentPath);
            if (string.IsNullOrWhiteSpace(normalizedModelName) ||
                string.Equals(Path.GetFileName(fullEnvironmentPath), normalizedModelName, StringComparison.OrdinalIgnoreCase))
            {
                return fullEnvironmentPath;
            }
        }

        var candidateModelNames = string.IsNullOrWhiteSpace(normalizedModelName)
            ? PreferredModelNames
            : [normalizedModelName];

        foreach (var probeDirectory in EnumerateProbeDirectories())
        {
            foreach (var candidatePath in EnumerateCandidatePaths(probeDirectory, candidateModelNames))
            {
                if (File.Exists(candidatePath))
                {
                    return candidatePath;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(normalizedModelName))
        {
            throw new InvalidOperationException(
                "找不到指定的 Whisper 模型檔：" + normalizedModelName +
                "。請確認檔案存在於執行目錄、models 資料夾，或 OLMOST_MODEL_PATH 指向相同檔名。");
        }

        throw new InvalidOperationException(
            "找不到 Whisper 模型檔。請將需要的 ggml-*.bin 放在執行目錄或 models 資料夾，或設定 OLMOST_MODEL_PATH。");
    }

    private static string NormalizeModelName(string preferredModelName)
    {
        if (string.IsNullOrWhiteSpace(preferredModelName))
        {
            return string.Empty;
        }

        return Path.GetFileName(preferredModelName.Trim());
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

    private static IEnumerable<string> EnumerateCandidatePaths(string probeDirectory, IEnumerable<string> modelNames)
    {
        foreach (var modelName in modelNames)
        {
            yield return Path.Combine(probeDirectory, modelName);
            yield return Path.Combine(probeDirectory, "models", modelName);
        }
    }

    private static IReadOnlyList<string> GetSupportedModelNames()
    {
        var modelNames = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var preferredModelName in PreferredModelNames)
        {
            AddModelName(preferredModelName);
        }

        var environmentPath = Environment.GetEnvironmentVariable("OLMOST_MODEL_PATH");
        if (!string.IsNullOrWhiteSpace(environmentPath) && File.Exists(environmentPath))
        {
            AddModelName(Path.GetFileName(environmentPath));
        }

        foreach (var probeDirectory in EnumerateProbeDirectories())
        {
            foreach (var discoveredModelPath in EnumerateDiscoveredModelPaths(probeDirectory))
            {
                AddModelName(Path.GetFileName(discoveredModelPath));
            }
        }

        return modelNames;

        void AddModelName(string? modelName)
        {
            if (string.IsNullOrWhiteSpace(modelName))
            {
                return;
            }

            var normalizedModelName = Path.GetFileName(modelName.Trim());
            if (!string.IsNullOrWhiteSpace(normalizedModelName) && seen.Add(normalizedModelName))
            {
                modelNames.Add(normalizedModelName);
            }
        }
    }

    private static IEnumerable<string> EnumerateDiscoveredModelPaths(string probeDirectory)
    {
        foreach (var modelDirectory in EnumerateModelDirectories(probeDirectory))
        {
            IEnumerable<string> candidatePaths;

            try
            {
                candidatePaths = Directory.EnumerateFiles(modelDirectory, "ggml-*.bin", SearchOption.TopDirectoryOnly);
            }
            catch
            {
                continue;
            }

            foreach (var candidatePath in candidatePaths)
            {
                yield return candidatePath;
            }
        }
    }

    private static IEnumerable<string> EnumerateModelDirectories(string probeDirectory)
    {
        yield return probeDirectory;
        yield return Path.Combine(probeDirectory, "models");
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

    private const string TranscriptMarker = "逐字檔";

    private static readonly Regex TimestampSuffixRegex = new(
        @"^(?<base>.+?)_(?<timestamp>\d{14})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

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

        var resolvedModelPath = isSearchOnlyMode
            ? string.Empty
            : audioTranscriber.ResolveModelPath(request.PreferredModelName);
        var resolvedModelName = isSearchOnlyMode
            ? string.Empty
            : Path.GetFileName(resolvedModelPath);

        var response = new BatchProcessResponse();
        response.Summary.UsedExistingTranscriptsOnly = isSearchOnlyMode;
        response.Summary.AudioFilesDiscovered = audioFiles.Count;
        response.Summary.ModelPath = isSearchOnlyMode ? "N/A" : resolvedModelPath;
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
                    audioFiles,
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
                    $"開始轉錄與搜尋，共 {audioFiles.Count} 份音檔。");

                await ProcessAudioFilesAsync(
                    audioFiles,
                    tempDirectory,
                    outputTimestamp,
                    request,
                    resolvedModelName,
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
        string resolvedModelName,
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
                $"{index + 1}/{audioFiles.Count} 處理中：{fileName}");

            try
            {
                var tempWavePath = Path.Combine(tempDirectory, Path.GetFileNameWithoutExtension(audioFilePath) + "_" + index + ".wav");
                var transcriptPath = BuildTranscriptPathForAudio(audioFilePath, resolvedModelName);
                var reportPath = BuildReportPathForTranscript(transcriptPath, outputTimestamp);

                audioConverter.ConvertToWhisperWave(audioFilePath, tempWavePath);
                var transcript = await audioTranscriber.TranscribeAsync(
                    tempWavePath,
                    resolvedModelName,
                    cancellationToken);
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
                    $"{index + 1}/{audioFiles.Count} 已完成：{fileName}");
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
                    $"{index + 1}/{audioFiles.Count} 失敗：{fileName} | {ex.Message}");
            }
        }

        FinalizeAggregateReports(response, aggregateResponse);
    }

    private async Task ProcessExistingTranscriptsAsync(
        List<string> transcriptFiles,
        List<string> audioFiles,
        string outputTimestamp,
        BatchProcessRequest request,
        BatchProcessResponse response,
        IProgress<BatchProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        var aggregateResponse = CreateAggregateSearchResponse();
        var sourcePathMap = BuildTranscriptAudioSourceMap(transcriptFiles, audioFiles);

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
                $"{index + 1}/{transcriptFiles.Count} 搜尋中：{fileName}");

            try
            {
                var singleResponse = SearchEngine.ExecuteSingleTranscript(
                    new SearchRequest
                    {
                        RawKeywords = request.RawKeywords,
                        FolderPath = Path.GetDirectoryName(transcriptPath) ?? string.Empty,
                        SynonymsPath = request.SynonymsPath,
                        SourcePathMap = sourcePathMap,
                    },
                    transcriptPath);

                var reportPath = BuildReportPathForTranscript(transcriptPath, outputTimestamp);
                var savedReportPath = HtmlReportBuilder.SaveReportAs(singleResponse, reportPath);
                AttachReportPath(singleResponse, savedReportPath);

                response.Transcripts.Add(new TranscriptArtifact
                {
                    AudioFilePath = sourcePathMap.TryGetValue(transcriptPath, out var audioFilePath)
                        ? audioFilePath
                        : string.Empty,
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
                    $"{index + 1}/{transcriptFiles.Count} 已完成：{fileName}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ReportProgress(
                    progress,
                    index + 1,
                    transcriptFiles.Count,
                    transcriptPath,
                    $"{index + 1}/{transcriptFiles.Count} 失敗：{fileName} | {ex.Message}");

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
            DetailContextAfter = source.DetailContextAfter,
            MatchTimeRange = source.MatchTimeRange,
            MatchStartSeconds = source.MatchStartSeconds,
            HasLeadingEllipsis = source.HasLeadingEllipsis,
            HasTrailingEllipsis = source.HasTrailingEllipsis,
            HasDetailTrailingEllipsis = source.HasDetailTrailingEllipsis,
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
            throw new SearchValidationException("轉錄模式未找到可處理的音檔，請確認資料夾內有支援的音訊格式。");
        }

        return false;
    }

    private static bool ResolveSearchOnlyMode(int transcriptFileCount)
    {
        if (transcriptFileCount == 0)
        {
            throw new SearchValidationException("搜尋既有逐字稿模式未找到 .txt 逐字稿檔案。");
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

        throw new SearchValidationException("資料夾內找不到可處理的音檔或逐字稿檔案。");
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
            throw new SearchValidationException("摘要輸出路徑格式不正確。", ex);
        }

        if (File.Exists(fullPath))
        {
            throw new SearchValidationException("摘要輸出位置不能是現有檔案：" + fullPath);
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
            throw new SearchValidationException("列舉音檔時發生錯誤：" + audioFolderPath, ex);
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

    private static string BuildTranscriptPathForAudio(string audioFilePath, string modelName)
    {
        var directory = Path.GetDirectoryName(audioFilePath)!;
        var fileName = Path.GetFileNameWithoutExtension(audioFilePath);
        var safeModelName = NormalizeModelFileName(modelName);
        return Path.Combine(directory, fileName + "_" + safeModelName + "_" + TranscriptMarker + ".txt");
    }

    private static string BuildReportPathForTranscript(string transcriptPath, string outputTimestamp)
    {
        var directory = Path.GetDirectoryName(transcriptPath)!;
        var transcriptFileName = Path.GetFileNameWithoutExtension(transcriptPath);
        return Path.Combine(directory, transcriptFileName + "_Report_" + outputTimestamp + ".html");
    }

    private static Dictionary<string, string> BuildTranscriptAudioSourceMap(
        IEnumerable<string> transcriptFiles,
        IEnumerable<string> audioFiles)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var audioLookupByDirectoryAndName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var audioLookupByBaseName = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var audioFilePath in audioFiles)
        {
            var baseName = Path.GetFileNameWithoutExtension(audioFilePath);
            var directory = Path.GetDirectoryName(audioFilePath) ?? string.Empty;
            audioLookupByDirectoryAndName[BuildAudioLookupKey(directory, baseName)] = audioFilePath;

            if (!audioLookupByBaseName.TryGetValue(baseName, out var matches))
            {
                matches = [];
                audioLookupByBaseName[baseName] = matches;
            }

            matches.Add(audioFilePath);
        }

        foreach (var transcriptPath in transcriptFiles)
        {
            var transcriptDirectory = Path.GetDirectoryName(transcriptPath) ?? string.Empty;

            foreach (var candidateBaseName in EnumerateTranscriptAudioBaseNameCandidates(transcriptPath))
            {
                if (audioLookupByDirectoryAndName.TryGetValue(
                    BuildAudioLookupKey(transcriptDirectory, candidateBaseName),
                    out var sameDirectoryAudioPath))
                {
                    map[transcriptPath] = sameDirectoryAudioPath;
                    break;
                }

                if (audioLookupByBaseName.TryGetValue(candidateBaseName, out var matches) && matches.Count == 1)
                {
                    map[transcriptPath] = matches[0];
                    break;
                }
            }
        }

        return map;
    }

    private static IEnumerable<string> EnumerateTranscriptAudioBaseNameCandidates(string transcriptPath)
    {
        var fileName = Path.GetFileNameWithoutExtension(transcriptPath);
        var candidates = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddCandidate(string candidate)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && seen.Add(candidate))
            {
                candidates.Add(candidate);
            }
        }

        AddCandidate(fileName);

        if (TryParseGeneratedTranscriptName(fileName, out _, out var audioBaseName, out _, out _))
        {
            AddCandidate(audioBaseName);
        }

        var timestampMatch = TimestampSuffixRegex.Match(fileName);
        if (timestampMatch.Success)
        {
            AddCandidate(timestampMatch.Groups["base"].Value);
        }

        return candidates;
    }

    private static bool TryParseGeneratedTranscriptName(
        string transcriptFileName,
        out string reportBaseName,
        out string audioBaseName,
        out string modelName,
        out string transcriptTimestamp)
    {
        var markerWithPrefix = "_" + TranscriptMarker;
        var markerIndex = transcriptFileName.LastIndexOf(markerWithPrefix, StringComparison.OrdinalIgnoreCase);
        if (markerIndex <= 0)
        {
            reportBaseName = string.Empty;
            audioBaseName = string.Empty;
            modelName = string.Empty;
            transcriptTimestamp = string.Empty;
            return false;
        }

        var suffix = transcriptFileName[(markerIndex + markerWithPrefix.Length)..];
        transcriptTimestamp = string.Empty;
        if (suffix.Length > 0)
        {
            if (suffix.Length != 15 || suffix[0] != '_' || !suffix[1..].All(char.IsDigit))
            {
                reportBaseName = string.Empty;
                audioBaseName = string.Empty;
                modelName = string.Empty;
                return false;
            }

            transcriptTimestamp = suffix[1..];
        }

        reportBaseName = transcriptFileName[..markerIndex];
        if (string.IsNullOrWhiteSpace(reportBaseName))
        {
            audioBaseName = string.Empty;
            modelName = string.Empty;
            transcriptTimestamp = string.Empty;
            return false;
        }

        audioBaseName = reportBaseName;
        modelName = string.Empty;

        foreach (var supportedModelName in WhisperModelLocator.SupportedModelNames.OrderByDescending(name => name.Length))
        {
            var modelSuffix = "_" + supportedModelName;
            if (reportBaseName.EndsWith(modelSuffix, StringComparison.OrdinalIgnoreCase))
            {
                audioBaseName = reportBaseName[..^modelSuffix.Length];
                modelName = supportedModelName;
                break;
            }
        }

        return true;
    }

    private static string NormalizeModelFileName(string modelName)
    {
        var normalized = string.IsNullOrWhiteSpace(modelName)
            ? WhisperModelLocator.DefaultModelName
            : Path.GetFileName(modelName.Trim());
        return string.IsNullOrWhiteSpace(normalized)
            ? WhisperModelLocator.DefaultModelName
            : normalized;
    }

    private static string BuildAudioLookupKey(string directory, string baseName) =>
        directory + "|" + baseName;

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
