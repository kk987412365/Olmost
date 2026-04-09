namespace Olmost.Core;

public static class BatchResultFormatter
{
    public static string BuildSummaryLog(BatchProcessResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var lines = new List<string>
        {
            "Batch completed",
            "Mode: " + (response.Summary.UsedExistingTranscriptsOnly ? "Search existing transcripts only" : "Transcribe then search"),
            "Audio files discovered: " + response.Summary.AudioFilesDiscovered,
            "Audio files processed: " + response.Summary.AudioFilesProcessed,
            "Transcript files created: " + response.Summary.TranscriptFilesCreated,
            "Failed audio files: " + response.Summary.FailedAudioFiles,
            "Model path: " + response.Summary.ModelPath,
            "Source folder: " + response.Summary.RunOutputDirectory,
            "Transcript output location: next to each source file",
            "HTML reports generated: " + response.Summary.HtmlReportPaths.Count,
            "Text summary: " + (string.IsNullOrWhiteSpace(response.Summary.TextSummaryPath) ? "(not saved)" : response.Summary.TextSummaryPath),
            string.Empty,
            SearchResultFormatter.BuildSummaryLog(response.SearchResponse),
        };

        if (response.Summary.HtmlReportPaths.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Generated HTML reports:");

            foreach (var reportPath in response.Summary.HtmlReportPaths)
            {
                lines.Add(reportPath);
            }
        }

        if (response.Summary.FailedAudioFilePaths.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Failed audio files:");

            foreach (var failedPath in response.Summary.FailedAudioFilePaths)
            {
                lines.Add(failedPath);
            }
        }

        return string.Join(Environment.NewLine, lines);
    }
}
