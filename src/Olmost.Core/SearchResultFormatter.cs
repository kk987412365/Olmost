using System.Text;

namespace Olmost.Core;

public sealed class SearchResultGroup
{
    public int FileGroupNumber { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string FilePath { get; set; } = string.Empty;

    public string OriginalSourcePath { get; set; } = string.Empty;

    public List<SearchResultItem> Results { get; init; } = [];
}

public static class SearchResultFormatter
{
    public static List<SearchResultGroup> GroupByFile(IEnumerable<SearchResultItem> results)
    {
        var safeResults = results ?? Enumerable.Empty<SearchResultItem>();
        var groups = new List<SearchResultGroup>();
        var groupedResults = safeResults
            .GroupBy(item => item.FilePath)
            .OrderBy(group => group.Min(item => item.SequenceNumber))
            .ToList();

        var fileGroupNumber = 1;
        foreach (var groupedResult in groupedResults)
        {
            var firstItem = groupedResult.First();
            groups.Add(new SearchResultGroup
            {
                FileGroupNumber = fileGroupNumber,
                FileName = firstItem.FileName,
                FilePath = firstItem.FilePath,
                OriginalSourcePath = firstItem.OriginalSourcePath,
                Results = groupedResult.OrderBy(item => item.SequenceNumber).ToList(),
            });
            fileGroupNumber++;
        }

        return groups;
    }

    public static string BuildTextLog(SearchResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var groups = GroupByFile(response.Results);
        if (groups.Count == 0)
        {
            return "沒有命中任何關鍵字。";
        }

        var log = new StringBuilder();

        foreach (var group in groups)
        {
            log.AppendLine($"[{group.FileGroupNumber}] {group.FileName}");
            log.AppendLine("Transcript: " + group.FilePath);

            if (!string.IsNullOrWhiteSpace(group.OriginalSourcePath))
            {
                log.AppendLine("Source audio: " + group.OriginalSourcePath);
            }

            foreach (var item in group.Results)
            {
                AppendOccurrence(log, item);
            }

            log.AppendLine();
        }

        return log.ToString().TrimEnd();
    }

    public static string BuildSummaryLog(SearchResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var summaryLines = new List<string>
        {
            "Search completed",
            "Keyword mode: " + (response.Summary.UsedAutomaticKeywords ? "Automatic from synonyms.json" : "Manual"),
            "Keywords: " + JoinValues(response.Summary.Keywords),
            "Expanded keywords: " + JoinValues(response.Summary.ExpandedKeywords),
            "Files scanned: " + response.Summary.TotalFilesScanned,
            "Matched files: " + response.Summary.MatchedFiles,
            "Match occurrences: " + response.Summary.TotalMatchOccurrences,
            "Failed transcript files: " + response.Summary.FailedFiles,
            "HTML reports: " + response.Summary.HtmlReportPaths.Count,
        };

        if (!string.IsNullOrWhiteSpace(response.Summary.HtmlReportPath))
        {
            summaryLines.Add("Primary HTML report: " + response.Summary.HtmlReportPath);
        }

        if (response.Summary.HtmlReportPaths.Count > 0)
        {
            summaryLines.Add(string.Empty);
            summaryLines.Add("Generated HTML reports:");

            foreach (var reportPath in response.Summary.HtmlReportPaths)
            {
                summaryLines.Add(reportPath);
            }
        }

        if (response.Summary.FailedFilePaths.Count > 0)
        {
            summaryLines.Add(string.Empty);
            summaryLines.Add("Failed transcript file paths:");

            foreach (var failedPath in response.Summary.FailedFilePaths)
            {
                summaryLines.Add(failedPath);
            }
        }

        return string.Join(Environment.NewLine, summaryLines);
    }

    private static void AppendOccurrence(StringBuilder log, SearchResultItem item)
    {
        log.AppendLine("  Matched: " + item.MatchedKeyword);
        log.AppendLine("  Source keywords: " + string.Join(", ", item.SourceKeywords));
        if (!string.IsNullOrWhiteSpace(item.MatchTimeRange))
        {
            log.AppendLine("  Time range: " + item.MatchTimeRange);
        }

        log.AppendLine("  Snippet: " + item.Snippet);
        log.AppendLine();
    }

    private static string JoinValues(ICollection<string> values) =>
        values.Count == 0
            ? string.Empty
            : string.Join(", ", values);
}
