using System.Globalization;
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
        html.AppendLine("    :root { color-scheme: light; --bg: #f4f7fb; --panel: #ffffff; --panel-muted: #eff5ff; --border: #d7deea; --text: #1f2937; --subtle: #5b6472; --primary: #1d4ed8; --primary-soft: #dbeafe; --danger: #b91c1c; --danger-soft: #fee2e2; --shadow: 0 12px 28px rgba(15, 23, 42, 0.08); }");
        html.AppendLine("    * { box-sizing: border-box; }");
        html.AppendLine("    body { margin: 0; padding: 24px; font-family: 'Microsoft JhengHei UI', sans-serif; background: linear-gradient(180deg, #f8fbff 0%, var(--bg) 100%); color: var(--text); }");
        html.AppendLine("    .page { max-width: 1080px; margin: 0 auto; }");
        html.AppendLine("    h1 { margin: 0 0 8px; font-size: 28px; }");
        html.AppendLine("    .summary, .file-group { background: var(--panel); border: 1px solid var(--border); border-radius: 16px; padding: 18px 20px; box-shadow: var(--shadow); }");
        html.AppendLine("    .summary { margin-bottom: 18px; }");
        html.AppendLine("    .summary-row, .meta { margin: 6px 0; line-height: 1.7; word-break: break-word; }");
        html.AppendLine("    .file-group { margin-bottom: 18px; }");
        html.AppendLine("    .file-title { font-size: 18px; font-weight: 700; margin-bottom: 8px; }");
        html.AppendLine("    .audio-panel { margin: 16px 0 18px; padding: 16px; border: 1px solid #c7d7f7; border-radius: 14px; background: linear-gradient(180deg, #f8fbff 0%, var(--panel-muted) 100%); }");
        html.AppendLine("    .audio-panel.audio-panel-empty { border-style: dashed; background: #f8fafc; }");
        html.AppendLine("    .audio-title { font-size: 16px; font-weight: 700; margin-bottom: 6px; }");
        html.AppendLine("    .audio-subtitle { color: var(--subtle); line-height: 1.6; word-break: break-all; margin-bottom: 12px; }");
        html.AppendLine("    .audio-panel audio { width: 100%; margin-bottom: 10px; }");
        html.AppendLine("    .audio-actions { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 10px; }");
        html.AppendLine("    .audio-step-button, .jump-button { appearance: none; border: 0; border-radius: 999px; cursor: pointer; font: inherit; }");
        html.AppendLine("    .audio-step-button { padding: 8px 14px; background: #e2e8f0; color: var(--text); }");
        html.AppendLine("    .audio-step-button:hover, .jump-button:hover { filter: brightness(0.98); }");
        html.AppendLine("    .audio-status { color: var(--subtle); line-height: 1.6; }");
        html.AppendLine("    .audio-status[data-state='error'] { color: var(--danger); }");
        html.AppendLine("    .occurrence { margin-top: 16px; padding-top: 16px; border-top: 1px dashed var(--border); }");
        html.AppendLine("    .occurrence:first-of-type { margin-top: 0; padding-top: 0; border-top: 0; }");
        html.AppendLine("    .occurrence-top { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; margin-bottom: 8px; }");
        html.AppendLine("    .jump-button { padding: 8px 14px; background: var(--primary); color: #ffffff; font-weight: 700; }");
        html.AppendLine("    .time-chip { display: inline-flex; align-items: center; min-height: 36px; padding: 8px 14px; border-radius: 999px; background: var(--primary-soft); color: var(--primary); font-weight: 700; }");
        html.AppendLine("    .time-chip.time-chip-muted { background: #e5e7eb; color: #4b5563; }");
        html.AppendLine("    .time-hint { color: var(--subtle); }");
        html.AppendLine("    .snippet { margin-top: 12px; padding: 12px 14px; background: #f8fafc; border-left: 4px solid #2563eb; border-radius: 10px; line-height: 1.8; word-break: break-word; }");
        html.AppendLine("    .matched-text { color: #dc2626; font-weight: 700; }");
        html.AppendLine("    a { color: var(--primary); text-decoration: none; }");
        html.AppendLine("    a:hover { text-decoration: underline; }");
        html.AppendLine("    .empty { padding: 24px; background: var(--panel); border: 1px dashed #cbd5e1; border-radius: 16px; box-shadow: var(--shadow); }");
        html.AppendLine("    @media (max-width: 720px) { body { padding: 16px; } .summary, .file-group { padding: 16px; } .occurrence-top { align-items: stretch; } .jump-button, .time-chip { width: 100%; justify-content: center; } }");
        html.AppendLine("  </style>");
        html.AppendLine("</head>");
        html.AppendLine("<body>");
        html.AppendLine("  <div class=\"page\">");
        html.AppendLine("    <h1>" + Encode(reportTitle) + "</h1>");
        html.AppendLine("    <div class=\"summary\">");
        html.AppendLine("      <div class=\"summary-row\"><strong>關鍵字模式：</strong>" + (response.Summary.UsedAutomaticKeywords ? "自動讀取 synonyms.json" : "手動輸入") + "</div>");
        html.AppendLine("      <div class=\"summary-row\"><strong>原始關鍵字：</strong>" + Encode(string.Join(", ", response.Summary.Keywords)) + "</div>");
        html.AppendLine("      <div class=\"summary-row\"><strong>展開後關鍵字：</strong>" + Encode(string.Join(", ", response.Summary.ExpandedKeywords)) + "</div>");
        html.AppendLine("      <div class=\"summary-row\"><strong>掃描檔案數：</strong>" + response.Summary.TotalFilesScanned + "</div>");
        html.AppendLine("      <div class=\"summary-row\"><strong>命中檔案數：</strong>" + response.Summary.MatchedFiles + "</div>");
        html.AppendLine("      <div class=\"summary-row\"><strong>命中次數：</strong>" + response.Summary.TotalMatchOccurrences + "</div>");
        html.AppendLine("      <div class=\"summary-row\"><strong>讀取失敗檔案數：</strong>" + response.Summary.FailedFiles + "</div>");
        html.AppendLine("    </div>");

        if (groups.Count == 0)
        {
            html.AppendLine("    <div class=\"empty\">沒有找到符合條件的搜尋結果。</div>");
        }
        else
        {
            foreach (var group in groups)
            {
                AppendFileGroup(html, group);
            }
        }

        html.AppendLine("  </div>");
        html.AppendLine("  <script>");
        html.AppendLine(BuildClientScript());
        html.AppendLine("  </script>");
        html.AppendLine("</body>");
        html.AppendLine("</html>");
        return html.ToString();
    }

    private static void AppendFileGroup(StringBuilder html, SearchResultGroup group)
    {
        var transcriptUrl = BuildFileUrl(group.FilePath);
        var audioPlayerId = "audio-player-" + group.FileGroupNumber.ToString(CultureInfo.InvariantCulture);

        html.AppendLine("    <div class=\"file-group\">");
        html.AppendLine("      <div class=\"file-title\">#" + group.FileGroupNumber.ToString(CultureInfo.InvariantCulture) + " <a href=\"" + transcriptUrl + "\">" + Encode(group.FileName) + "</a></div>");
        html.AppendLine("      <div class=\"meta\"><strong>逐字稿：</strong><a href=\"" + transcriptUrl + "\">" + Encode(group.FilePath) + "</a></div>");

        if (!string.IsNullOrWhiteSpace(group.OriginalSourcePath))
        {
            var audioUrl = BuildFileUrl(group.OriginalSourcePath);
            html.AppendLine("      <div class=\"meta\"><strong>來源音檔：</strong><a href=\"" + audioUrl + "\">" + Encode(group.OriginalSourcePath) + "</a></div>");
            AppendAudioPanel(html, group.OriginalSourcePath, audioUrl, audioPlayerId);
        }
        else
        {
            AppendEmptyAudioPanel(html);
        }

        foreach (var item in group.Results)
        {
            AppendOccurrence(html, item, string.IsNullOrWhiteSpace(group.OriginalSourcePath) ? null : audioPlayerId);
        }

        html.AppendLine("    </div>");
    }

    private static void AppendAudioPanel(StringBuilder html, string audioPath, string audioUrl, string audioPlayerId)
    {
        var audioFileName = Path.GetFileName(audioPath);

        html.AppendLine("      <div class=\"audio-panel\">");
        html.AppendLine("        <div class=\"audio-title\">錄音播放器</div>");
        html.AppendLine("        <div class=\"audio-subtitle\">" + Encode(audioFileName) + " ・ <a href=\"" + audioUrl + "\">開啟音檔</a></div>");
        html.AppendLine("        <audio id=\"" + audioPlayerId + "\" data-audio-player=\"true\" controls preload=\"metadata\" src=\"" + audioUrl + "\"></audio>");
        html.AppendLine("        <div class=\"audio-actions\">");
        html.AppendLine("          <button type=\"button\" class=\"audio-step-button\" data-audio-target=\"" + audioPlayerId + "\" data-audio-adjust=\"-10\">-10 秒</button>");
        html.AppendLine("          <button type=\"button\" class=\"audio-step-button\" data-audio-target=\"" + audioPlayerId + "\" data-audio-adjust=\"10\">+10 秒</button>");
        html.AppendLine("        </div>");
        html.AppendLine("        <div class=\"audio-status\" data-audio-status-for=\"" + audioPlayerId + "\">點擊下方時間點可從對應位置開始播放。</div>");
        html.AppendLine("      </div>");
    }

    private static void AppendEmptyAudioPanel(StringBuilder html)
    {
        html.AppendLine("      <div class=\"audio-panel audio-panel-empty\">");
        html.AppendLine("        <div class=\"audio-title\">錄音播放器</div>");
        html.AppendLine("        <div class=\"audio-status\" data-state=\"error\">無音檔</div>");
        html.AppendLine("      </div>");
    }

    private static void AppendOccurrence(StringBuilder html, SearchResultItem item, string? audioPlayerId)
    {
        html.AppendLine("      <div class=\"occurrence\">");
        html.AppendLine("        <div class=\"occurrence-top\">");

        if (!string.IsNullOrWhiteSpace(audioPlayerId) && item.MatchStartSeconds.HasValue)
        {
            html.AppendLine(
                "          <button type=\"button\" class=\"jump-button\" data-audio-target=\"" + audioPlayerId +
                "\" data-start-seconds=\"" + item.MatchStartSeconds.Value.ToString(CultureInfo.InvariantCulture) + "\">" +
                Encode(FormatSeconds(item.MatchStartSeconds.Value)) + "</button>");
            html.AppendLine("          <div class=\"time-hint\">點擊可從此時間開始播放</div>");
        }
        else if (item.MatchStartSeconds.HasValue)
        {
            html.AppendLine("          <span class=\"time-chip\">" + Encode(FormatSeconds(item.MatchStartSeconds.Value)) + "</span>");
            html.AppendLine("          <div class=\"time-hint\">此筆結果有時間點，但目前沒有可用音檔。</div>");
        }
        else
        {
            html.AppendLine("          <span class=\"time-chip time-chip-muted\">無時間點</span>");
        }

        html.AppendLine("        </div>");
        html.AppendLine("        <div class=\"meta\"><strong>命中詞：</strong>" + Encode(item.MatchedKeyword) + "</div>");
        html.AppendLine("        <div class=\"meta\"><strong>對應查詢詞：</strong>" + Encode(string.Join(", ", item.SourceKeywords)) + "</div>");

        if (!string.IsNullOrWhiteSpace(item.MatchTimeRange))
        {
            html.AppendLine("        <div class=\"meta\"><strong>時間區間：</strong>" + Encode(item.MatchTimeRange) + "</div>");
        }

        html.AppendLine("        <div class=\"meta\"><strong>前後 20 字：</strong></div>");
        html.AppendLine("        <div class=\"snippet\">" + BuildSnippetHtml(item) + "</div>");
        html.AppendLine("      </div>");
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

    private static string BuildClientScript() =>
        """
        (() => {
          const clamp = (value, min, max) => Math.min(max, Math.max(min, value));
        
          const formatSeconds = (value) => {
            const totalSeconds = Math.max(0, Math.floor(value));
            const hours = String(Math.floor(totalSeconds / 3600)).padStart(2, "0");
            const minutes = String(Math.floor((totalSeconds % 3600) / 60)).padStart(2, "0");
            const seconds = String(totalSeconds % 60).padStart(2, "0");
            return `${hours}:${minutes}:${seconds}`;
          };
        
          const getAudio = (audioId) => document.getElementById(audioId);
        
          const getStatus = (audioId) =>
            document.querySelector(`[data-audio-status-for="${audioId}"]`);
        
          const setStatus = (audioId, message, state) => {
            const statusElement = getStatus(audioId);
            if (!statusElement) {
              return;
            }
        
            statusElement.textContent = message;
            if (state) {
              statusElement.dataset.state = state;
            } else {
              delete statusElement.dataset.state;
            }
          };
        
          const updateCurrentPosition = (audio) => {
            setStatus(audio.id, `目前位置：${formatSeconds(audio.currentTime)}`);
          };
        
          const seekAndPlay = (audio, startSeconds) => {
            if (!Number.isFinite(startSeconds) || startSeconds < 0) {
              setStatus(audio.id, "時間點無效。", "error");
              return;
            }
        
            const applySeek = () => {
              if (Number.isFinite(audio.duration) && startSeconds > audio.duration) {
                setStatus(audio.id, "時間點超出音檔長度。", "error");
                return;
              }
        
              audio.currentTime = startSeconds;
              const playPromise = audio.play();
              if (playPromise && typeof playPromise.catch === "function") {
                playPromise.catch(() => {
                  setStatus(audio.id, "已定位到指定時間，但瀏覽器未開始播放。", "error");
                });
              }
        
              setStatus(audio.id, `已跳到 ${formatSeconds(startSeconds)}，開始播放。`);
            };
        
            if (audio.readyState === 0) {
              const onLoadedMetadata = () => {
                audio.removeEventListener("loadedmetadata", onLoadedMetadata);
                applySeek();
              };
        
              audio.addEventListener("loadedmetadata", onLoadedMetadata);
              audio.load();
              return;
            }
        
            applySeek();
          };
        
          const stepAudio = (audio, deltaSeconds) => {
            const duration = Number.isFinite(audio.duration) ? audio.duration : null;
            const nextTime = duration === null
              ? Math.max(0, audio.currentTime + deltaSeconds)
              : clamp(audio.currentTime + deltaSeconds, 0, duration);
        
            audio.currentTime = nextTime;
            updateCurrentPosition(audio);
          };
        
          document.querySelectorAll("audio[data-audio-player]").forEach((audio) => {
            audio.addEventListener("loadedmetadata", () => {
              setStatus(audio.id, "點擊下方時間點可從對應位置開始播放。");
            });
        
            audio.addEventListener("error", () => {
              setStatus(audio.id, "音檔無法載入，請確認檔案仍在原位置。", "error");
            });
          });
        
          document.addEventListener("click", (event) => {
            const stepButton = event.target.closest("[data-audio-adjust]");
            if (stepButton) {
              const audio = getAudio(stepButton.dataset.audioTarget);
              if (audio instanceof HTMLAudioElement) {
                stepAudio(audio, Number(stepButton.dataset.audioAdjust));
              }
        
              return;
            }
        
            const jumpButton = event.target.closest("[data-start-seconds]");
            if (!jumpButton) {
              return;
            }
        
            const audio = getAudio(jumpButton.dataset.audioTarget);
            if (!(audio instanceof HTMLAudioElement)) {
              return;
            }
        
            seekAndPlay(audio, Number(jumpButton.dataset.startSeconds));
          });
        })();
        """;

    private static string BuildFileUrl(string filePath) => new Uri(filePath).AbsoluteUri;

    private static string Encode(string value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private static string FormatSeconds(int totalSeconds) =>
        TimeSpan.FromSeconds(Math.Max(0, totalSeconds)).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
}
