using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Globalization;

namespace Olmost.Core;

public static class SearchEngine
{
    private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;
    private static readonly Encoding[] CandidateEncodings = CreateCandidateEncodings();
    private static readonly Regex TimestampLineRegex = new(
        @"^\[(?<start>[^\]]+?)\s*->\s*(?<end>[^\]]+?)\]:\s*(?<text>.*)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private const int MaxWildcardLength = 10;

    public static SearchResponse Execute(SearchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var folderPath = ValidateFolder(request.FolderPath);
        var rules = LoadRules(request.SynonymsPath);
        var keywords = ResolveKeywords(request.RawKeywords, rules);
        var expandedKeywords = ExpandKeywords(keywords, rules, out var expansionMap);

        var response = SearchFolder(
            expandedKeywords,
            folderPath,
            expansionMap,
            request.SourcePathMap);

        FillSummaryKeywords(response, keywords, expandedKeywords, request.RawKeywords);
        return response;
    }

    public static SearchResponse ExecuteSingleTranscript(SearchRequest request, string transcriptPath)
    {
        ArgumentNullException.ThrowIfNull(request);

        var filePath = ValidateTranscriptFile(transcriptPath);
        var rules = LoadRules(request.SynonymsPath);
        var keywords = ResolveKeywords(request.RawKeywords, rules);
        var expandedKeywords = ExpandKeywords(keywords, rules, out var expansionMap);

        var response = SearchTranscriptFile(
            expandedKeywords,
            filePath,
            expansionMap,
            request.SourcePathMap);

        FillSummaryKeywords(response, keywords, expandedKeywords, request.RawKeywords);
        return response;
    }

    public static List<string> ResolveKeywords(string rawKeywords, List<SynonymRule> rules)
    {
        if (!string.IsNullOrWhiteSpace(rawKeywords))
        {
            return ParseKeywords(rawKeywords);
        }

        var automaticKeywords = rules
            .Where(rule => rule.Enabled)
            .SelectMany(rule => rule.Terms)
            .Select(term => term.Trim())
            .Where(term => !string.IsNullOrWhiteSpace(term))
            .Distinct(Comparer)
            .ToList();

        if (automaticKeywords.Count == 0)
        {
            throw new SearchValidationException("關鍵字留白時，請在 synonyms.json 至少提供一組 enabled = true 的詞條。");
        }

        foreach (var keyword in automaticKeywords)
        {
            ValidateKeywordPattern(keyword);
        }

        return automaticKeywords;
    }

    public static List<string> ParseKeywords(string rawKeywords)
    {
        if (string.IsNullOrWhiteSpace(rawKeywords))
        {
            throw new SearchValidationException("請輸入至少一個關鍵字，或留白改用 synonyms.json 的自動關鍵字。");
        }

        var keywords = rawKeywords
            .Split(["||"], StringSplitOptions.None)
            .Select(segment => segment.Trim())
            .Where(segment => !string.IsNullOrWhiteSpace(segment))
            .Distinct(Comparer)
            .ToList();

        if (keywords.Count == 0)
        {
            throw new SearchValidationException("關鍵字格式不正確，請至少提供一個有效關鍵字。");
        }

        foreach (var keyword in keywords)
        {
            ValidateKeywordPattern(keyword);
        }

        return keywords;
    }

    public static List<SynonymRule> LoadSynonymRules(string jsonPath)
    {
        var validatedPath = ValidateSynonymPath(jsonPath);
        var jsonText = ReadAllTextWithFallback(validatedPath);

        try
        {
            var rules = JsonSerializer.Deserialize<List<SynonymRuleFileModel>>(
                jsonText,
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true,
                });

            if (rules is null)
            {
                throw new SearchValidationException("synonyms.json 內容是空的，無法解析。");
            }

            return ValidateSynonymRules(rules);
        }
        catch (JsonException ex)
        {
            throw new SearchValidationException("synonyms.json 格式錯誤，請檢查 JSON 內容。", ex);
        }
    }

    public static List<string> ExpandKeywords(
        List<string> keywords,
        List<SynonymRule> rules,
        out Dictionary<string, List<string>> expansionMap)
    {
        expansionMap = new Dictionary<string, List<string>>(Comparer);
        var expandedKeywords = new List<string>();
        var enabledRules = rules.Where(rule => rule.Enabled).ToList();

        foreach (var keyword in keywords)
        {
            if (IsWildcardKeyword(keyword))
            {
                var wildcardRule = FindWildcardMatchedRule(keyword, enabledRules);
                if (wildcardRule is null)
                {
                    AddExpandedKeyword(expandedKeywords, expansionMap, keyword, keyword);
                    continue;
                }

                foreach (var expandedWildcard in ExpandWildcardKeywordWithRule(keyword, wildcardRule))
                {
                    AddExpandedKeyword(expandedKeywords, expansionMap, expandedWildcard, keyword);
                }

                continue;
            }

            var matchedRule = enabledRules.FirstOrDefault(
                rule => rule.Terms.Any(term => Comparer.Equals(term, keyword)));

            if (matchedRule is null)
            {
                AddExpandedKeyword(expandedKeywords, expansionMap, keyword, keyword);
                continue;
            }

            foreach (var term in matchedRule.Terms)
            {
                AddExpandedKeyword(expandedKeywords, expansionMap, term, keyword);
            }
        }

        return expandedKeywords;
    }

    public static SearchResponse SearchFolder(
        List<string> expandedKeywords,
        string folderPath,
        Dictionary<string, List<string>> expansionMap,
        IReadOnlyDictionary<string, string>? sourcePathMap = null)
    {
        var response = new SearchResponse();
        var transcriptFiles = IterTextFiles(folderPath);
        var matchedFiles = new HashSet<string>(Comparer);
        var currentSequence = 1;

        response.Summary.TotalFilesScanned = transcriptFiles.Count;

        foreach (var filePath in transcriptFiles)
        {
            var readResult = ReadTextFile(filePath);

            if (!readResult.Success)
            {
                response.Summary.FailedFiles++;
                response.Summary.FailedFilePaths.Add(filePath);
                continue;
            }

            var searchDocument = BuildSearchDocument(readResult.Content);
            var hits = FindMatches(searchDocument.SearchContent, expandedKeywords);
            if (hits.Count == 0)
            {
                continue;
            }

            matchedFiles.Add(filePath);

            foreach (var hit in hits)
            {
                var resultItem = BuildResultItem(
                    currentSequence,
                    filePath,
                    searchDocument,
                    hit,
                    expansionMap,
                    sourcePathMap);
                response.Results.Add(resultItem);
                currentSequence++;
            }
        }

        response.Summary.MatchedFiles = matchedFiles.Count;
        response.Summary.TotalMatchOccurrences = response.Results.Count;
        return response;
    }

    public static List<string> IterTextFiles(string folderPath)
    {
        try
        {
            return Directory
                .EnumerateFiles(folderPath, "*", SearchOption.AllDirectories)
                .Where(path => Comparer.Equals(Path.GetExtension(path), ".txt"))
                .OrderBy(path => path, Comparer)
                .ToList();
        }
        catch (Exception ex)
        {
            throw new SearchValidationException("讀取文字檔資料夾失敗: " + folderPath, ex);
        }
    }

    public static ReadTextResult ReadTextFile(string filePath)
    {
        foreach (var encoding in CandidateEncodings)
        {
            try
            {
                var content = File.ReadAllText(filePath, encoding);
                return new ReadTextResult(true, content, null);
            }
            catch
            {
            }
        }

        return new ReadTextResult(false, string.Empty, "無法以支援的編碼讀取文字檔。");
    }

    public static List<MatchHit> FindMatches(string content, List<string> keywords)
    {
        var hits = new List<MatchHit>();

        for (var keywordOrder = 0; keywordOrder < keywords.Count; keywordOrder++)
        {
            var keyword = keywords[keywordOrder];
            var keywordHits = IsWildcardKeyword(keyword)
                ? FindWildcardMatches(content, keyword, keywordOrder)
                : FindLiteralMatches(content, keyword, keywordOrder);

            hits.AddRange(keywordHits);
        }

        return hits
            .OrderBy(hit => hit.Index)
            .ThenBy(hit => hit.Order)
            .ToList();
    }

    public static string ValidateFolder(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            throw new SearchValidationException("請提供來源資料夾路徑。");
        }

        string fullPath;

        try
        {
            fullPath = Path.GetFullPath(folderPath.Trim());
        }
        catch (Exception ex)
        {
            throw new SearchValidationException("來源資料夾路徑格式不正確。", ex);
        }

        if (File.Exists(fullPath))
        {
            throw new SearchValidationException("來源路徑目前是檔案，不是資料夾: " + fullPath);
        }

        if (!Directory.Exists(fullPath))
        {
            throw new SearchValidationException("找不到來源資料夾: " + fullPath);
        }

        return fullPath;
    }

    private static List<SynonymRule> LoadRules(string synonymsPath) =>
        string.IsNullOrWhiteSpace(synonymsPath)
            ? []
            : LoadSynonymRules(synonymsPath);

    private static SearchResponse SearchTranscriptFile(
        List<string> expandedKeywords,
        string transcriptPath,
        Dictionary<string, List<string>> expansionMap,
        IReadOnlyDictionary<string, string>? sourcePathMap)
    {
        var response = new SearchResponse();
        response.Summary.TotalFilesScanned = 1;

        var readResult = ReadTextFile(transcriptPath);
        if (!readResult.Success)
        {
            response.Summary.FailedFiles = 1;
            response.Summary.FailedFilePaths.Add(transcriptPath);
            return response;
        }

        var searchDocument = BuildSearchDocument(readResult.Content);
        var hits = FindMatches(searchDocument.SearchContent, expandedKeywords);
        if (hits.Count == 0)
        {
            return response;
        }

        response.Summary.MatchedFiles = 1;
        response.Summary.TotalMatchOccurrences = hits.Count;

        var sequenceNumber = 1;
        foreach (var hit in hits)
        {
            response.Results.Add(BuildResultItem(
                sequenceNumber,
                transcriptPath,
                searchDocument,
                hit,
                expansionMap,
                sourcePathMap));
            sequenceNumber++;
        }

        return response;
    }

    private static void FillSummaryKeywords(
        SearchResponse response,
        IEnumerable<string> keywords,
        IEnumerable<string> expandedKeywords,
        string rawKeywords)
    {
        foreach (var keyword in keywords)
        {
            response.Summary.Keywords.Add(keyword);
        }

        foreach (var expandedKeyword in expandedKeywords)
        {
            response.Summary.ExpandedKeywords.Add(expandedKeyword);
        }

        response.Summary.UsedAutomaticKeywords = string.IsNullOrWhiteSpace(rawKeywords);
    }

    private static string ReadAllTextWithFallback(string filePath)
    {
        foreach (var encoding in CandidateEncodings)
        {
            try
            {
                return File.ReadAllText(filePath, encoding);
            }
            catch
            {
            }
        }

        throw new SearchValidationException("無法以支援的編碼讀取檔案: " + filePath);
    }

    private static string ValidateSynonymPath(string jsonPath)
    {
        if (string.IsNullOrWhiteSpace(jsonPath))
        {
            throw new SearchValidationException("請提供 synonyms.json 路徑。");
        }

        string fullPath;

        try
        {
            fullPath = Path.GetFullPath(jsonPath.Trim());
        }
        catch (Exception ex)
        {
            throw new SearchValidationException("synonyms.json 路徑格式不正確。", ex);
        }

        if (!File.Exists(fullPath))
        {
            throw new SearchValidationException("找不到 synonyms.json: " + fullPath);
        }

        if (!Comparer.Equals(Path.GetExtension(fullPath), ".json"))
        {
            throw new SearchValidationException("synonyms 設定檔必須是 .json。");
        }

        return fullPath;
    }

    private static string ValidateTranscriptFile(string transcriptPath)
    {
        if (string.IsNullOrWhiteSpace(transcriptPath))
        {
            throw new SearchValidationException("請提供逐字稿文字檔路徑。");
        }

        string fullPath;

        try
        {
            fullPath = Path.GetFullPath(transcriptPath.Trim());
        }
        catch (Exception ex)
        {
            throw new SearchValidationException("逐字稿文字檔路徑格式不正確。", ex);
        }

        if (!File.Exists(fullPath))
        {
            throw new SearchValidationException("找不到逐字稿文字檔: " + fullPath);
        }

        if (!Comparer.Equals(Path.GetExtension(fullPath), ".txt"))
        {
            throw new SearchValidationException("逐字稿必須是 .txt 文字檔。");
        }

        return fullPath;
    }

    private static SearchDocument BuildSearchDocument(string content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return new SearchDocument(string.Empty, []);
        }

        var segments = ParseTranscriptSegments(content);
        if (segments.Count == 0 || segments.All(segment => !segment.HasTimeRange))
        {
            return BuildPlainSearchDocument(content);
        }

        var builder = new StringBuilder();
        var characterTimeRanges = new List<TimeRange?>();

        for (var index = 0; index < segments.Count; index++)
        {
            var segment = segments[index];
            if (builder.Length > 0)
            {
                builder.Append('\n');
                characterTimeRanges.Add(null);
            }

            foreach (var character in segment.Text)
            {
                builder.Append(character);
                characterTimeRanges.Add(segment.HasTimeRange
                    ? new TimeRange(segment.StartTime!.Value, segment.EndTime!.Value)
                    : null);
            }
        }

        return new SearchDocument(builder.ToString(), characterTimeRanges);
    }

    private static SearchDocument BuildPlainSearchDocument(string content)
    {
        var characterTimeRanges = new List<TimeRange?>(content.Length);
        for (var index = 0; index < content.Length; index++)
        {
            characterTimeRanges.Add(null);
        }

        return new SearchDocument(content, characterTimeRanges);
    }

    private static List<TranscriptSegment> ParseTranscriptSegments(string content)
    {
        using var reader = new StringReader(content);
        var segments = new List<TranscriptSegment>();

        while (reader.ReadLine() is { } line)
        {
            if (TryParseTimestampLine(line, out var segment))
            {
                segments.Add(segment);
                continue;
            }

            var trimmedLine = line.Trim();
            if (trimmedLine.Length == 0)
            {
                continue;
            }

            segments.Add(new TranscriptSegment(trimmedLine, null, null));
        }

        return segments;
    }

    private static bool TryParseTimestampLine(string line, out TranscriptSegment segment)
    {
        var match = TimestampLineRegex.Match(line);
        if (match.Success &&
            TryParseTimeValue(match.Groups["start"].Value, out var startTime) &&
            TryParseTimeValue(match.Groups["end"].Value, out var endTime))
        {
            segment = new TranscriptSegment(
                match.Groups["text"].Value.Trim(),
                startTime,
                endTime);
            return true;
        }

        segment = new TranscriptSegment(string.Empty, null, null);
        return false;
    }

    private static bool TryParseTimeValue(string value, out TimeSpan parsedTime)
    {
        var normalized = value.Trim();
        return TimeSpan.TryParse(normalized, CultureInfo.InvariantCulture, out parsedTime) ||
               TimeSpan.TryParse(normalized, out parsedTime);
    }

    private static List<SynonymRule> ValidateSynonymRules(List<SynonymRuleFileModel> rawRules)
    {
        var rules = new List<SynonymRule>();

        for (var index = 0; index < rawRules.Count; index++)
        {
            var rawRule = rawRules[index];
            var ruleNumber = index + 1;

            if (string.IsNullOrWhiteSpace(rawRule.GroupName))
            {
                throw new SearchValidationException($"synonyms.json 第 {ruleNumber} 筆缺少 group_name。");
            }

            if (rawRule.Enabled is null)
            {
                throw new SearchValidationException($"synonyms.json 第 {ruleNumber} 筆缺少 enabled。");
            }

            if (rawRule.Terms is null)
            {
                throw new SearchValidationException($"synonyms.json 第 {ruleNumber} 筆缺少 terms。");
            }

            var normalizedTerms = rawRule.Terms
                .Select(term => term?.Trim() ?? string.Empty)
                .Where(term => !string.IsNullOrWhiteSpace(term))
                .Distinct(Comparer)
                .ToList();

            if (normalizedTerms.Count < 2)
            {
                throw new SearchValidationException($"synonyms.json 第 {ruleNumber} 筆的 terms 至少要有 2 個詞。");
            }

            var rule = new SynonymRule
            {
                GroupName = rawRule.GroupName.Trim(),
                Enabled = rawRule.Enabled.Value,
                Remark = rawRule.Remark?.Trim() ?? string.Empty,
            };

            foreach (var term in normalizedTerms)
            {
                rule.Terms.Add(term);
            }

            rules.Add(rule);
        }

        ValidateCrossGroupConflicts(rules);
        return rules;
    }

    private static void ValidateCrossGroupConflicts(List<SynonymRule> rules)
    {
        var ownerMap = new Dictionary<string, string>(Comparer);

        foreach (var rule in rules.Where(item => item.Enabled))
        {
            foreach (var term in rule.Terms)
            {
                if (ownerMap.TryGetValue(term, out var existingGroupName))
                {
                    throw new SearchValidationException(
                        "enabled 群組之間有重複詞條衝突: " + term +
                        "，出現在 " + existingGroupName + " 與 " + rule.GroupName + "。");
                }

                ownerMap[term] = rule.GroupName;
            }
        }
    }

    private static void AddExpandedKeyword(
        List<string> expandedKeywords,
        Dictionary<string, List<string>> expansionMap,
        string expandedKeyword,
        string sourceKeyword)
    {
        if (!expandedKeywords.Any(keyword => Comparer.Equals(keyword, expandedKeyword)))
        {
            expandedKeywords.Add(expandedKeyword);
        }

        if (!expansionMap.TryGetValue(expandedKeyword, out var sourceKeywords))
        {
            sourceKeywords = [];
            expansionMap[expandedKeyword] = sourceKeywords;
        }

        if (!sourceKeywords.Any(keyword => Comparer.Equals(keyword, sourceKeyword)))
        {
            sourceKeywords.Add(sourceKeyword);
        }
    }

    private static SynonymRule? FindWildcardMatchedRule(string keyword, List<SynonymRule> enabledRules)
    {
        var collapsedKeyword = CollapseWildcardKeyword(keyword);
        if (collapsedKeyword.Length == 0)
        {
            return null;
        }

        return enabledRules.FirstOrDefault(
            rule => rule.Terms.Any(term => Comparer.Equals(term, collapsedKeyword)));
    }

    private static IEnumerable<string> ExpandWildcardKeywordWithRule(string keyword, SynonymRule rule)
    {
        foreach (var term in rule.Terms)
        {
            yield return BuildWildcardPatternForTerm(keyword, term);
        }
    }

    private static string CollapseWildcardKeyword(string keyword) =>
        keyword.Replace("*", string.Empty, StringComparison.Ordinal).Trim();

    private static string BuildWildcardPatternForTerm(string originalKeyword, string term)
    {
        var parts = originalKeyword.Split(['*'], StringSplitOptions.None);
        var starCount = originalKeyword.Count(character => character == '*');

        if (starCount != 1)
        {
            return originalKeyword;
        }

        var prefixLength = parts[0].Length;
        var suffixLength = parts[^1].Length;

        var prefix = prefixLength == 0
            ? string.Empty
            : term[..Math.Min(prefixLength, term.Length)];
        var suffix = suffixLength == 0
            ? string.Empty
            : term[^Math.Min(suffixLength, term.Length)..];

        return prefix + "*" + suffix;
    }

    private static void ValidateKeywordPattern(string keyword)
    {
        if (!IsWildcardKeyword(keyword))
        {
            return;
        }

        var literalPart = keyword.Replace("*", string.Empty, StringComparison.Ordinal).Trim();
        if (literalPart.Length == 0)
        {
            throw new SearchValidationException("萬用字元關鍵字不能只有 *。");
        }
    }

    private static bool IsWildcardKeyword(string keyword) => keyword.Contains('*');

    private static List<MatchHit> FindLiteralMatches(string content, string keyword, int keywordOrder)
    {
        var hits = new List<MatchHit>();
        var regex = BuildLiteralRegex(keyword);
        var searchStartIndex = 0;

        while (searchStartIndex < content.Length)
        {
            var match = regex.Match(content, searchStartIndex);
            if (!match.Success)
            {
                break;
            }

            hits.Add(new MatchHit(keyword, match.Value, match.Index, keywordOrder));
            searchStartIndex = match.Index + 1;
        }

        return hits;
    }

    private static List<MatchHit> FindWildcardMatches(string content, string keyword, int keywordOrder)
    {
        var hits = new List<MatchHit>();
        var regex = BuildWildcardRegex(keyword);
        var searchStartIndex = 0;

        while (searchStartIndex < content.Length)
        {
            var match = regex.Match(content, searchStartIndex);
            if (!match.Success)
            {
                break;
            }

            if (match.Length == 0)
            {
                searchStartIndex = match.Index + 1;
                continue;
            }

            hits.Add(new MatchHit(keyword, match.Value, match.Index, keywordOrder));
            searchStartIndex = match.Index + 1;
        }

        return hits;
    }

    private static Regex BuildWildcardRegex(string keyword)
    {
        var tokenPatterns = keyword
            .Select(character => character == '*'
                ? $"(?:[^\\r\\n](?:\\r\\n|\\r|\\n)*){{0,{MaxWildcardLength}}}"
                : Regex.Escape(character.ToString()))
            .ToArray();
        var pattern = string.Join("(?:\\r\\n|\\r|\\n)*", tokenPatterns);
        return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static Regex BuildLiteralRegex(string keyword)
    {
        var pattern = string.Join("(?:\\r\\n|\\r|\\n)*", keyword.Select(character => Regex.Escape(character.ToString())));
        return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static SearchResultItem BuildResultItem(
        int sequenceNumber,
        string filePath,
        SearchDocument document,
        MatchHit hit,
        Dictionary<string, List<string>> expansionMap,
        IReadOnlyDictionary<string, string>? sourcePathMap)
    {
        var result = new SearchResultItem
        {
            SequenceNumber = sequenceNumber,
            FileName = Path.GetFileName(filePath),
            FilePath = filePath,
            MatchedKeyword = NormalizeSnippetPart(hit.MatchedText),
            MatchIndex = hit.Index,
            OriginalSourcePath = ResolveOriginalSourcePath(filePath, sourcePathMap),
        };

        foreach (var keyword in MapMatchToSourceKeywords(hit.SearchKeyword, expansionMap))
        {
            result.SourceKeywords.Add(keyword);
        }

        FillSnippetParts(result, document.SearchContent, hit.Index, hit.MatchedText.Length);
        FillMatchTimeRange(result, document, hit.Index, hit.MatchedText.Length);
        return result;
    }

    private static string ResolveOriginalSourcePath(
        string filePath,
        IReadOnlyDictionary<string, string>? sourcePathMap)
    {
        if (sourcePathMap is null)
        {
            return string.Empty;
        }

        return sourcePathMap.TryGetValue(filePath, out var originalSourcePath)
            ? originalSourcePath
            : string.Empty;
    }

    private static List<string> MapMatchToSourceKeywords(
        string searchKeyword,
        Dictionary<string, List<string>> expansionMap)
    {
        if (expansionMap.TryGetValue(searchKeyword, out var mappedKeywords))
        {
            return [.. mappedKeywords];
        }

        return [searchKeyword];
    }

    private static void FillSnippetParts(SearchResultItem result, string content, int matchIndex, int matchLength)
    {
        const int ContextLength = 20;
        const int DetailContextAfterLength = 100;

        var beforeStartIndex = Math.Max(0, matchIndex - ContextLength);
        var beforeLength = matchIndex - beforeStartIndex;
        var afterStartIndex = matchIndex + matchLength;
        var afterLength = Math.Min(ContextLength, Math.Max(0, content.Length - afterStartIndex));
        var detailAfterLength = Math.Min(DetailContextAfterLength, Math.Max(0, content.Length - afterStartIndex));

        result.ContextBefore = NormalizeSnippetPart(content.Substring(beforeStartIndex, beforeLength));
        result.MatchedText = NormalizeSnippetPart(content.Substring(matchIndex, matchLength));
        result.ContextAfter = NormalizeSnippetPart(content.Substring(afterStartIndex, afterLength));
        result.DetailContextAfter = NormalizeSnippetPart(content.Substring(afterStartIndex, detailAfterLength));
        result.HasLeadingEllipsis = beforeStartIndex > 0;
        result.HasTrailingEllipsis = afterStartIndex + afterLength < content.Length;
        result.HasDetailTrailingEllipsis = afterStartIndex + detailAfterLength < content.Length;
    }

    private static void FillMatchTimeRange(SearchResultItem result, SearchDocument document, int matchIndex, int matchLength)
    {
        TimeSpan? start = null;
        TimeSpan? end = null;
        var maxIndex = Math.Min(document.CharacterTimeRanges.Count, matchIndex + matchLength);

        for (var index = Math.Max(0, matchIndex); index < maxIndex; index++)
        {
            var timeRange = document.CharacterTimeRanges[index];
            if (timeRange is null)
            {
                continue;
            }

            start ??= timeRange.Start;
            end = timeRange.End;
        }

        if (start.HasValue && end.HasValue)
        {
            result.MatchStartSeconds = (int)Math.Floor(start.Value.TotalSeconds);
            result.MatchTimeRange = FormatTimeRange(start.Value, end.Value);
        }
    }

    private static string NormalizeSnippetPart(string value)
    {
        var normalized = value
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\t', ' ');

        while (normalized.Contains("  ", StringComparison.Ordinal))
        {
            normalized = normalized.Replace("  ", " ", StringComparison.Ordinal);
        }

        return normalized;
    }

    private static string FormatTimeRange(TimeSpan startTime, TimeSpan endTime) =>
        $"{FormatTimeValue(startTime)} -> {FormatTimeValue(endTime)}";

    private static string FormatTimeValue(TimeSpan value) =>
        value.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);

    private static Encoding[] CreateCandidateEncodings() =>
        CreateEncodings();

    private static Encoding[] CreateEncodings()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        return
        [
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
            Encoding.GetEncoding(950, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
            Encoding.GetEncoding("big5", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
        ];
    }

    public sealed class ReadTextResult(bool success, string content, string? errorMessage)
    {
        public bool Success { get; } = success;

        public string Content { get; } = content;

        public string? ErrorMessage { get; } = errorMessage;
    }

    public sealed class MatchHit(string searchKeyword, string matchedText, int index, int order)
    {
        public string SearchKeyword { get; } = searchKeyword;

        public string MatchedText { get; } = matchedText;

        public int Index { get; } = index;

        public int Order { get; } = order;
    }

    private sealed class SearchDocument(string searchContent, List<TimeRange?> characterTimeRanges)
    {
        public string SearchContent { get; } = searchContent;

        public List<TimeRange?> CharacterTimeRanges { get; } = characterTimeRanges;
    }

    private sealed class TranscriptSegment(string text, TimeSpan? startTime, TimeSpan? endTime)
    {
        public string Text { get; } = text;

        public TimeSpan? StartTime { get; } = startTime;

        public TimeSpan? EndTime { get; } = endTime;

        public bool HasTimeRange => StartTime.HasValue && EndTime.HasValue;
    }

    private sealed class TimeRange(TimeSpan start, TimeSpan end)
    {
        public TimeSpan Start { get; } = start;

        public TimeSpan End { get; } = end;
    }

    private sealed class SynonymRuleFileModel
    {
        [JsonPropertyName("group_name")]
        public string? GroupName { get; set; }

        [JsonPropertyName("enabled")]
        public bool? Enabled { get; set; }

        [JsonPropertyName("terms")]
        public List<string?>? Terms { get; set; }

        [JsonPropertyName("remark")]
        public string? Remark { get; set; }
    }
}
