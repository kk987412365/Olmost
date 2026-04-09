using System.Net;
using System.Text;

namespace Olmost.Core;

public static class HtmlReportBuilder
{
    public static string SaveReport(SearchResponse response, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(response);

        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new ArgumentException("outputDirectory");
        }

        Directory.CreateDirectory(outputDirectory);

        var fileName = "search_results_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".html";
        return SaveReportAs(response, Path.Combine(outputDirectory, fileName));
    }

    public static string SaveReportAs(SearchResponse response, string reportPath)
    {
        ArgumentNullException.ThrowIfNull(response);

        if (string.IsNullOrWhiteSpace(reportPath))
        {
            throw new ArgumentException("reportPath");
        }

        var fullPath = Path.GetFullPath(reportPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, BuildHtml(response), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return fullPath;
    }

    private static string BuildHtml(SearchResponse response)
    {
        var groups = SearchResultFormatter.GroupByFile(response.Results);
        var reportTitle = BuildReportTitle(groups);

        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html>");
        html.AppendLine("<html lang=\"zh-Hant\">");
        html.AppendLine("<head>");
        html.AppendLine("  <meta charset=\"utf-8\" />");
        html.AppendLine("  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />");
        html.AppendLine("  <title>" + Encode(reportTitle) + "</title>");
        html.AppendLine("  <style>");
        html.AppendLine("    body { font-family: 'Microsoft JhengHei UI', sans-serif; margin: 24px; background: #f4f7fb; color: #1f2937; }");
        html.AppendLine("    h1 { margin: 0 0 8px; font-size: 28px; }");
        html.AppendLine("    .summary, .file-group { background: #ffffff; border: 1px solid #d7deea; border-radius: 12px; padding: 16px 18px; box-shadow: 0 8px 24px rgba(15, 23, 42, 0.06); }");
        html.AppendLine("    .summary { margin-bottom: 18px; }");
        html.AppendLine("    .summary-row { margin: 6px 0; line-height: 1.6; word-break: break-word; }");
        html.AppendLine("    .file-group { margin-bottom: 14px; }");
        html.AppendLine("    .file-title { font-size: 18px; font-weight: 700; margin-bottom: 10px; }");
        html.AppendLine("    .meta { margin: 4px 0; line-height: 1.6; word-break: break-all; }");
        html.AppendLine("    .occurrence { margin-top: 14px; padding-top: 14px; border-top: 1px dashed #d7deea; }");
        html.AppendLine("    .occurrence:first-of-type { margin-top: 0; padding-top: 0; border-top: 0; }");
        html.AppendLine("    .snippet { margin-top: 12px; padding: 12px 14px; background: #f8fafc; border-left: 4px solid #2563eb; border-radius: 8px; line-height: 1.8; word-break: break-word; }");
        html.AppendLine("    .matched-text { color: #dc2626; font-weight: 700; }");
        html.AppendLine("    a { color: #1d4ed8; text-decoration: none; }");
        html.AppendLine("    a:hover { text-decoration: underline; }");
        html.AppendLine("    .empty { padding: 24px; background: #ffffff; border: 1px dashed #cbd5e1; border-radius: 12px; }");
        html.AppendLine("  </style>");
        html.AppendLine("</head>");
        html.AppendLine("<body>");
        html.AppendLine("  <h1>" + Encode(reportTitle) + "</h1>");
        html.AppendLine("  <div class=\"summary\">");
        html.AppendLine("    <div class=\"summary-row\"><strong>關鍵字模式：</strong>" + (response.Summary.UsedAutomaticKeywords ? "自動使用 synonyms.json" : "手動輸入") + "</div>");
        html.AppendLine("    <div class=\"summary-row\"><strong>原始關鍵字：</strong>" + Encode(string.Join(", ", response.Summary.Keywords)) + "</div>");
        html.AppendLine("    <div class=\"summary-row\"><strong>展開後關鍵字：</strong>" + Encode(string.Join(", ", response.Summary.ExpandedKeywords)) + "</div>");
        html.AppendLine("    <div class=\"summary-row\"><strong>掃描檔案數：</strong>" + response.Summary.TotalFilesScanned + "</div>");
        html.AppendLine("    <div class=\"summary-row\"><strong>命中檔案數：</strong>" + response.Summary.MatchedFiles + "</div>");
        html.AppendLine("    <div class=\"summary-row\"><strong>命中次數：</strong>" + response.Summary.TotalMatchOccurrences + "</div>");
        html.AppendLine("    <div class=\"summary-row\"><strong>讀取失敗檔案數：</strong>" + response.Summary.FailedFiles + "</div>");
        html.AppendLine("  </div>");

        if (groups.Count == 0)
        {
            html.AppendLine("  <div class=\"empty\">這份逐字稿沒有命中任何關鍵字。</div>");
        }
        else
        {
            foreach (var group in groups)
            {
                var transcriptUrl = BuildFileUrl(group.FilePath);
                html.AppendLine("  <div class=\"file-group\">");
                html.AppendLine("    <div class=\"file-title\">#" + group.FileGroupNumber + " <a href=\"" + transcriptUrl + "\">" + Encode(group.FileName) + "</a></div>");
                html.AppendLine("    <div class=\"meta\"><strong>逐字稿：</strong><a href=\"" + transcriptUrl + "\">" + Encode(group.FilePath) + "</a></div>");

                if (!string.IsNullOrWhiteSpace(group.OriginalSourcePath))
                {
                    var audioUrl = BuildFileUrl(group.OriginalSourcePath);
                    html.AppendLine("    <div class=\"meta\"><strong>來源音檔：</strong><a href=\"" + audioUrl + "\">" + Encode(group.OriginalSourcePath) + "</a></div>");
                }

                foreach (var item in group.Results)
                {
                    html.AppendLine("    <div class=\"occurrence\">");
                    html.AppendLine("      <div class=\"meta\"><strong>命中詞：</strong>" + Encode(item.MatchedKeyword) + "</div>");
                    html.AppendLine("      <div class=\"meta\"><strong>對應查詢詞：</strong>" + Encode(string.Join(", ", item.SourceKeywords)) + "</div>");
                    if (!string.IsNullOrWhiteSpace(item.MatchTimeRange))
                    {
                        html.AppendLine("      <div class=\"meta\"><strong>時間區間：</strong>" + Encode(item.MatchTimeRange) + "</div>");
                    }

                    html.AppendLine("      <div class=\"meta\"><strong>前後 20 字：</strong></div>");
                    html.AppendLine("      <div class=\"snippet\">" + BuildSnippetHtml(item) + "</div>");
                    html.AppendLine("    </div>");
                }

                html.AppendLine("  </div>");
            }
        }

        html.AppendLine("</body>");
        html.AppendLine("</html>");
        return html.ToString();
    }

    private static string BuildReportTitle(IReadOnlyCollection<SearchResultGroup> groups)
    {
        if (groups.Count == 1)
        {
            return "Olmost 搜尋報表 - " + groups.First().FileName;
        }

        return "Olmost 搜尋報表";
    }

    private static string BuildSnippetHtml(SearchResultItem item)
    {
        var html = new StringBuilder();

        if (item.HasLeadingEllipsis)
        {
            html.Append("...");
        }

        html.Append(Encode(item.ContextBefore));
        html.Append("<span class=\"matched-text\">");
        html.Append(Encode(item.MatchedText));
        html.Append("</span>");
        html.Append(Encode(item.ContextAfter));

        if (item.HasTrailingEllipsis)
        {
            html.Append("...");
        }

        return html.ToString();
    }

    private static string BuildFileUrl(string filePath) => new Uri(filePath).AbsoluteUri;

    private static string Encode(string value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
