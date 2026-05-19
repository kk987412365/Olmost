using System.Collections.ObjectModel;

namespace Olmost.Core;

public enum BatchProcessingMode
{
    AutoDetect = 0,
    TranscribeThenSearch = 1,
    SearchExistingTranscriptsOnly = 2,
}

public sealed class BatchProcessRequest
{
    public string RawKeywords { get; set; } = string.Empty;

    public string PreferredModelName { get; set; } = string.Empty;

    public string AudioFolderPath { get; set; } = string.Empty;

    public string SynonymsPath { get; set; } = string.Empty;

    public string OutputFolderPath { get; set; } = string.Empty;

    public BatchProcessingMode ProcessingMode { get; set; } = BatchProcessingMode.AutoDetect;
}

public sealed class BatchProgressInfo
{
    public int CurrentFileIndex { get; set; }

    public int TotalFiles { get; set; }

    public string CurrentFilePath { get; set; } = string.Empty;

    public string Message { get; set; } = string.Empty;
}

public sealed class TranscriptArtifact
{
    public string AudioFilePath { get; set; } = string.Empty;

    public string TranscriptFilePath { get; set; } = string.Empty;

    public string HtmlReportPath { get; set; } = string.Empty;
}

public sealed class BatchProcessSummary
{
    public bool UsedExistingTranscriptsOnly { get; set; }

    public int AudioFilesDiscovered { get; set; }

    public int AudioFilesProcessed { get; set; }

    public int TranscriptFilesCreated { get; set; }

    public int FailedAudioFiles { get; set; }

    public Collection<string> FailedAudioFilePaths { get; } = [];

    public string ModelPath { get; set; } = string.Empty;

    public string RunOutputDirectory { get; set; } = string.Empty;

    public string TranscriptOutputDirectory { get; set; } = string.Empty;

    public string ReportOutputDirectory { get; set; } = string.Empty;

    public string TempOutputDirectory { get; set; } = string.Empty;

    public string HtmlReportPath { get; set; } = string.Empty;

    public Collection<string> HtmlReportPaths { get; } = [];

    public string TextSummaryPath { get; set; } = string.Empty;
}

public sealed class BatchProcessResponse
{
    public BatchProcessSummary Summary { get; init; } = new();

    public SearchResponse SearchResponse { get; set; } = new();

    public Collection<TranscriptArtifact> Transcripts { get; } = [];
}

public sealed class SearchRequest
{
    public string RawKeywords { get; set; } = string.Empty;

    public string FolderPath { get; set; } = string.Empty;

    public string SynonymsPath { get; set; } = string.Empty;

    public IReadOnlyDictionary<string, string>? SourcePathMap { get; set; }
}

public sealed class SynonymRule
{
    public string GroupName { get; set; } = string.Empty;

    public bool Enabled { get; set; }

    public Collection<string> Terms { get; } = [];

    public string Remark { get; set; } = string.Empty;
}

public sealed class SearchResultItem
{
    public int SequenceNumber { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string FilePath { get; set; } = string.Empty;

    public string MatchedKeyword { get; set; } = string.Empty;

    public Collection<string> SourceKeywords { get; } = [];

    public string ContextBefore { get; set; } = string.Empty;

    public string MatchedText { get; set; } = string.Empty;

    public string ContextAfter { get; set; } = string.Empty;

    public string DetailContextAfter { get; set; } = string.Empty;

    public string MatchTimeRange { get; set; } = string.Empty;

    public int? MatchStartSeconds { get; set; }

    public bool HasLeadingEllipsis { get; set; }

    public bool HasTrailingEllipsis { get; set; }

    public bool HasDetailTrailingEllipsis { get; set; }

    public int MatchIndex { get; set; }

    public string OriginalSourcePath { get; set; } = string.Empty;

    public string Snippet =>
        (HasLeadingEllipsis ? "..." : string.Empty) +
        ContextBefore +
        MatchedText +
        ContextAfter +
        (HasTrailingEllipsis ? "..." : string.Empty);
}

public sealed class SearchSummary
{
    public int TotalFilesScanned { get; set; }

    public int MatchedFiles { get; set; }

    public int FailedFiles { get; set; }

    public int TotalMatchOccurrences { get; set; }

    public Collection<string> Keywords { get; } = [];

    public Collection<string> ExpandedKeywords { get; } = [];

    public Collection<string> FailedFilePaths { get; } = [];

    public string HtmlReportPath { get; set; } = string.Empty;

    public Collection<string> HtmlReportPaths { get; } = [];

    public bool UsedAutomaticKeywords { get; set; }
}

public sealed class SearchResponse
{
    public Collection<SearchResultItem> Results { get; } = [];

    public SearchSummary Summary { get; init; } = new();
}

public sealed class SearchValidationException : Exception
{
    public SearchValidationException(string message)
        : base(message)
    {
    }

    public SearchValidationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
