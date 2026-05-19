using System.Text;
using System.Text.RegularExpressions;
using Olmost.Core;

internal static class Program
{
    private static readonly UTF8Encoding Utf8Bom = new(encoderShouldEmitUTF8Identifier: true);
    private static int passedCount;
    private static int failedCount;

    private static async Task<int> Main()
    {
        RunTest("ParseKeywords trims and deduplicates", ParseKeywords_TrimsAndDeduplicates);
        RunTest("ResolveKeywords uses enabled synonyms when keyword is blank", ResolveKeywords_UsesEnabledSynonyms_WhenKeywordBlank);
        RunTest("ResolveKeywords rejects blank keyword when no enabled synonyms exist", ResolveKeywords_RejectsBlankKeywordWithoutEnabledSynonyms);
        RunTest("Execute maps transcript to source audio path", Execute_MapsTranscriptToSourceAudioPath);
        RunTest("SearchEngine matches literal keyword across line breaks", SearchEngine_MatchesLiteralKeywordAcrossLineBreaks);
        RunTest("ExpandKeywords applies synonym expansion for wildcard keywords", ExpandKeywords_AppliesSynonymExpansionForWildcardKeywords);
        RunTest("SearchEngine matches wildcard keyword across line breaks", SearchEngine_MatchesWildcardAcrossLineBreaks);
        RunTest("SearchEngine uses synonym group for wildcard keyword", SearchEngine_UsesSynonymGroupForWildcardKeyword);
        RunTest("SearchEngine ignores timestamp tags and returns combined time range", SearchEngine_IgnoresTimestampTagsAndReturnsCombinedTimeRange);
        RunTest("SearchEngine stores match start seconds", SearchEngine_StoresMatchStartSeconds);
        RunTest("SearchEngine stores extended after-context for detail preview", SearchEngine_StoresExtendedAfterContextForDetailPreview);
        RunTest("WhisperModelLocator discovers extra model files", WhisperModelLocator_DiscoversExtraModelFiles);
        RunTest("HTML report lists time range and nearby context", HtmlReportBuilder_ListsTimeRangeAndNearbyContext);
        RunTest("HTML report embeds audio player and jump controls", HtmlReportBuilder_EmbedsAudioPlayerAndJumpControls);
        RunTest("ManagedSynonymFileStore seeds managed file from default", ManagedSynonymFileStore_SeedsManagedFileFromDefault);
        RunTest("ManagedSynonymFileStore imports valid file and creates backup", ManagedSynonymFileStore_ImportsValidFileAndCreatesBackup);
        RunTest("ManagedSynonymFileStore exports managed file", ManagedSynonymFileStore_ExportsManagedFile);
        await RunAsyncTest("AudioBatchProcessor writes transcript and report next to audio", AudioBatchProcessor_WritesTranscriptAndReportNextToAudio);
        await RunAsyncTest("AudioBatchProcessor reuses existing transcripts", AudioBatchProcessor_ReusesExistingTranscripts);
        await RunAsyncTest("AudioBatchProcessor links matching audio for transcript-only reports", AudioBatchProcessor_LinksMatchingAudioForTranscriptOnlyReports);
        await RunAsyncTest("AudioBatchProcessor rejects full mode without audio", AudioBatchProcessor_RejectsFullModeWithoutAudio);
        await RunAsyncTest("AudioBatchProcessor saves optional batch summary", AudioBatchProcessor_SavesOptionalBatchSummary);

        Console.WriteLine();
        Console.WriteLine("Passed: " + passedCount);
        Console.WriteLine("Failed: " + failedCount);
        return failedCount == 0 ? 0 : 1;
    }

    private static void RunTest(string name, Action testAction)
    {
        try
        {
            testAction();
            passedCount++;
            Console.WriteLine("[PASS] " + name);
        }
        catch (Exception ex)
        {
            failedCount++;
            Console.WriteLine("[FAIL] " + name);
            Console.WriteLine(ex);
        }
    }

    private static async Task RunAsyncTest(string name, Func<Task> testAction)
    {
        try
        {
            await testAction();
            passedCount++;
            Console.WriteLine("[PASS] " + name);
        }
        catch (Exception ex)
        {
            failedCount++;
            Console.WriteLine("[FAIL] " + name);
            Console.WriteLine(ex);
        }
    }

    private static void ParseKeywords_TrimsAndDeduplicates()
    {
        var keywords = SearchEngine.ParseKeywords("Alpha || beta || alpha ||   ");
        AssertSequenceEqual(["Alpha", "beta"], keywords, "Keywords should be trimmed and deduplicated.");
    }

    private static void ResolveKeywords_UsesEnabledSynonyms_WhenKeywordBlank()
    {
        var rules = new List<SynonymRule>
        {
            new()
            {
                GroupName = "family",
                Enabled = true,
            },
            new()
            {
                GroupName = "disabled",
                Enabled = false,
            },
        };

        rules[0].Terms.Add("inheritance");
        rules[0].Terms.Add("succession");
        rules[1].Terms.Add("policy");
        rules[1].Terms.Add("claim");

        var keywords = SearchEngine.ResolveKeywords(string.Empty, rules);
        AssertSequenceEqual(["inheritance", "succession"], keywords, "Blank keywords should use enabled synonym terms.");
    }

    private static void ResolveKeywords_RejectsBlankKeywordWithoutEnabledSynonyms()
    {
        AssertThrows<SearchValidationException>(
            () => SearchEngine.ResolveKeywords(string.Empty, []),
            "Blank keywords without enabled synonyms should throw a validation error.");
    }

    private static void Execute_MapsTranscriptToSourceAudioPath()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptPath = Path.Combine(tempDir, "A.txt");
            WriteUtf8File(transcriptPath, "alpha beta");

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "beta",
                FolderPath = tempDir,
                SourcePathMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [transcriptPath] = @"C:\audio\A.wav",
                },
            });

            AssertEqual(1, response.Results.Count, "Expected exactly one search hit.");
            AssertEqual(@"C:\audio\A.wav", response.Results[0].OriginalSourcePath, "Expected source audio path to be mapped.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static void SearchEngine_MatchesLiteralKeywordAcrossLineBreaks()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptPath = Path.Combine(tempDir, "split.txt");
            WriteUtf8File(transcriptPath, "alpha\r\nbet");

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "alphabet",
                FolderPath = tempDir,
            });

            AssertEqual(1, response.Results.Count, "A keyword split by line breaks should still match.");
            AssertEqual("alpha bet", response.Results[0].MatchedKeyword, "Matched keyword should be normalized for display.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static void ExpandKeywords_AppliesSynonymExpansionForWildcardKeywords()
    {
        var rules = new List<SynonymRule>
        {
            new()
            {
                GroupName = "advisor",
                Enabled = true,
            },
        };

        rules[0].Terms.Add("advisor");
        rules[0].Terms.Add("adviser");
        rules[0].Terms.Add("counselor");

        var expanded = SearchEngine.ExpandKeywords(["ad*visor"], rules, out var expansionMap);

        AssertSequenceEqual(["ad*visor", "ad*viser", "co*selor"], expanded, "Wildcard keyword should expand through the matching synonym group and deduplicate patterns.");
        AssertSequenceEqual(["ad*visor"], expansionMap["ad*visor"], "Original wildcard keyword should map to itself.");
        AssertSequenceEqual(["ad*visor"], expansionMap["ad*viser"], "Expanded wildcard keyword should map back to the original wildcard keyword.");
        AssertSequenceEqual(["ad*visor"], expansionMap["co*selor"], "All expanded wildcard keywords should map back to the original wildcard keyword.");
    }

    private static void SearchEngine_MatchesWildcardAcrossLineBreaks()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptPath = Path.Combine(tempDir, "split_wildcard.txt");
            WriteUtf8File(transcriptPath, "advi\r\nsor");

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "advi*or",
                FolderPath = tempDir,
            });

            AssertEqual(1, response.Results.Count, "Wildcard keyword should match across line breaks.");
            AssertEqual("advi sor", response.Results[0].MatchedKeyword, "Wildcard match should preserve normalized cross-line display.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static void SearchEngine_UsesSynonymGroupForWildcardKeyword()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptPath = Path.Combine(tempDir, "advisor.txt");
            WriteUtf8File(transcriptPath, "counselor");

            var synonymsPath = Path.Combine(tempDir, "synonyms.json");
            WriteUtf8File(
                synonymsPath,
                """
                [
                  {
                    "group_name": "advisor",
                    "enabled": true,
                    "terms": ["advisor", "adviser", "counselor"],
                    "remark": ""
                  }
                ]
                """);

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "ad*visor",
                FolderPath = tempDir,
                SynonymsPath = synonymsPath,
            });

            AssertEqual(1, response.Results.Count, "Wildcard keyword should use the matched synonym group.");
            AssertEqual("counselor", response.Results[0].MatchedKeyword, "Wildcard synonym hit should reflect the actual matched text.");
            AssertSequenceEqual(["ad*visor"], response.Results[0].SourceKeywords, "Expanded wildcard hit should map back to the original wildcard keyword.");
            AssertSequenceEqual(["ad*visor", "ad*viser", "co*selor"], response.Summary.ExpandedKeywords, "Expanded keywords should contain the deduplicated wildcard patterns.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }
    private static void SearchEngine_IgnoresTimestampTagsAndReturnsCombinedTimeRange()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptPath = Path.Combine(tempDir, "timed.txt");
            WriteUtf8File(
                transcriptPath,
                """
                [00:00:09 -> 00:00:12]: alpha be
                [00:00:12 -> 00:00:15]: ta gamma
                """);

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "beta",
                FolderPath = tempDir,
            });

            AssertEqual(1, response.Results.Count, "A keyword split across timestamped lines should still match.");
            AssertEqual("be ta", response.Results[0].MatchedKeyword, "Timestamp tags should not appear in the matched keyword.");
            AssertEqual("00:00:09 -> 00:00:15", response.Results[0].MatchTimeRange, "Expected combined time range across matched segments.");
            AssertTrue(response.Results[0].Snippet.Contains("alpha", StringComparison.Ordinal), "Snippet should keep nearby transcript text.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static void SearchEngine_StoresMatchStartSeconds()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptPath = Path.Combine(tempDir, "timed_ascii.txt");
            WriteUtf8File(
                transcriptPath,
                """
                [00:01:19 -> 00:01:23]: alpha beta
                [00:01:23 -> 00:01:26]: gamma
                """);

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "beta",
                FolderPath = tempDir,
            });

            AssertEqual(1, response.Results.Count, "Expected one match in the timed transcript.");
            AssertEqual(79, response.Results[0].MatchStartSeconds, "Expected the match start time to be stored as total seconds.");
            AssertEqual("00:01:19 -> 00:01:23", response.Results[0].MatchTimeRange, "Expected the time range to remain available.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static void SearchEngine_StoresExtendedAfterContextForDetailPreview()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptPath = Path.Combine(tempDir, "detail.txt");
            var afterText = new string('x', 120);
            WriteUtf8File(transcriptPath, "12345678901234567890beta" + afterText);

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "beta",
                FolderPath = tempDir,
            });

            AssertEqual(1, response.Results.Count, "Expected one match for detail preview validation.");
            AssertEqual(new string('x', 20), response.Results[0].ContextAfter, "Nearby context should remain at 20 characters.");
            AssertEqual(new string('x', 100), response.Results[0].DetailContextAfter, "Detail preview should store 100 characters after the match.");
            AssertTrue(response.Results[0].HasDetailTrailingEllipsis, "Detail preview should keep track of remaining hidden text.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static void WhisperModelLocator_DiscoversExtraModelFiles()
    {
        var tempDir = CreateTempDirectory();
        var originalCurrentDirectory = Directory.GetCurrentDirectory();

        try
        {
            var modelsDir = Path.Combine(tempDir, "models");
            Directory.CreateDirectory(modelsDir);
            File.WriteAllText(Path.Combine(modelsDir, "ggml-large-v3.bin"), "placeholder", Encoding.UTF8);

            Directory.SetCurrentDirectory(tempDir);

            var supportedModelNames = WhisperModelLocator.SupportedModelNames;

            AssertTrue(
                supportedModelNames.Contains("ggml-large-v3.bin", StringComparer.OrdinalIgnoreCase),
                "Expected extra ggml model files in the models folder to appear in the selectable model list.");
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            DeleteDirectory(tempDir);
        }
    }

    private static void HtmlReportBuilder_ListsTimeRangeAndNearbyContext()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptPath = Path.Combine(tempDir, "timed.txt");
            WriteUtf8File(
                transcriptPath,
                """
                [00:00:09 -> 00:00:12]: alpha be
                [00:00:12 -> 00:00:15]: ta delta
                """);

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "beta",
                FolderPath = tempDir,
            });

            var reportPath = Path.Combine(tempDir, "timed_Report.html");
            HtmlReportBuilder.SaveReportAs(response, reportPath);

            var html = File.ReadAllText(reportPath, Utf8Bom);
            AssertTrue(html.Contains("<title>Olmost", StringComparison.Ordinal), "HTML report title should use the Olmost report prefix.");
            AssertTrue(html.Contains("timed.txt</title>", StringComparison.Ordinal), "HTML report title should include the transcript file name for single-file reports.");
            AssertTrue(html.Contains("00:00:09 -&gt; 00:00:15", StringComparison.Ordinal), "HTML report should encode the matched time range.");
            AssertTrue(html.Contains("class=\"match-detail\" tabindex=\"0\"", StringComparison.Ordinal), "HTML report should wrap the matched text with a detail hover target.");
            AssertTrue(html.Contains("class=\"match-popover\"", StringComparison.Ordinal), "HTML report should include a floating detail preview.");
            AssertTrue(html.Contains("class=\"occurrence-grid\"", StringComparison.Ordinal), "HTML report should arrange match cards inside a responsive grid.");
            AssertTrue(!html.Contains("對應查詢詞", StringComparison.Ordinal), "HTML report should not render the source keyword row.");
            AssertTrue(!html.Contains("移入紅字可細看上文 20 字與下文 100 字", StringComparison.Ordinal), "HTML report should not render the inline detail hint.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static void HtmlReportBuilder_EmbedsAudioPlayerAndJumpControls()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var response = new SearchResponse();
            response.Results.Add(new SearchResultItem
            {
                SequenceNumber = 1,
                FileName = "call.txt",
                FilePath = Path.Combine(tempDir, "call.txt"),
                MatchedKeyword = "beta",
                ContextBefore = "alpha ",
                MatchedText = "beta",
                ContextAfter = " gamma",
                DetailContextAfter = " gamma delta epsilon",
                MatchTimeRange = "00:01:19 -> 00:01:23",
                MatchStartSeconds = 79,
                HasDetailTrailingEllipsis = true,
                OriginalSourcePath = Path.Combine(tempDir, "call.wav"),
            });
            response.Results[0].SourceKeywords.Add("beta");
            response.Summary.Keywords.Add("beta");
            response.Summary.ExpandedKeywords.Add("beta");
            response.Summary.TotalFilesScanned = 1;
            response.Summary.MatchedFiles = 1;
            response.Summary.TotalMatchOccurrences = 1;

            var reportPath = Path.Combine(tempDir, "call_Report.html");
            HtmlReportBuilder.SaveReportAs(response, reportPath);

            var html = File.ReadAllText(reportPath, Utf8Bom);
            AssertTrue(html.Contains("data-audio-player=\"true\"", StringComparison.Ordinal), "HTML report should embed an audio player.");
            AssertTrue(html.Contains("data-start-seconds=\"79\"", StringComparison.Ordinal), "HTML report should include jump metadata for the matched timestamp.");
            AssertTrue(html.Contains("data-audio-adjust=\"10\"", StringComparison.Ordinal), "HTML report should include a fast-forward control.");
            AssertTrue(html.Contains("data-audio-adjust=\"-10\"", StringComparison.Ordinal), "HTML report should include a rewind control.");
            AssertTrue(html.Contains("alpha <span class=\"matched-text\">beta</span> gamma delta epsilon...", StringComparison.Ordinal), "HTML report detail preview should include the extended after-context.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }
    private static void ManagedSynonymFileStore_SeedsManagedFileFromDefault()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var defaultsDir = Path.Combine(tempDir, "defaults");
            var managedDir = Path.Combine(tempDir, "managed");
            Directory.CreateDirectory(defaultsDir);

            var defaultPath = Path.Combine(defaultsDir, "synonyms.json");
            WriteUtf8File(
                defaultPath,
                """
                [
                  {
                    "group_name": "family",
                    "enabled": true,
                    "terms": ["inheritance", "succession"],
                    "remark": ""
                  }
                ]
                """);

            var store = new ManagedSynonymFileStore(managedDir, defaultPath);
            var summary = store.EnsureReady();

            AssertTrue(File.Exists(store.ManagedFilePath), "EnsureReady should seed the managed synonym file.");
            AssertEqual(store.ManagedFilePath, summary.ManagedFilePath, "Summary should reference the managed synonym file.");
            AssertEqual(1, summary.TotalGroups, "Managed synonym file should contain the seeded group.");
            AssertEqual(1, summary.EnabledGroups, "Seeded synonym group should remain enabled.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static void ManagedSynonymFileStore_ImportsValidFileAndCreatesBackup()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var defaultsDir = Path.Combine(tempDir, "defaults");
            var managedDir = Path.Combine(tempDir, "managed");
            Directory.CreateDirectory(defaultsDir);

            var defaultPath = Path.Combine(defaultsDir, "synonyms.json");
            WriteUtf8File(
                defaultPath,
                """
                [
                  {
                    "group_name": "family",
                    "enabled": true,
                    "terms": ["inheritance", "succession"],
                    "remark": ""
                  }
                ]
                """);

            var importPath = Path.Combine(tempDir, "import.json");
            WriteUtf8File(
                importPath,
                """
                [
                  {
                    "group_name": "advisor",
                    "enabled": true,
                    "terms": ["advisor", "adviser"],
                    "remark": ""
                  },
                  {
                    "group_name": "policy",
                    "enabled": false,
                    "terms": ["policy", "claim"],
                    "remark": ""
                  }
                ]
                """);

            var store = new ManagedSynonymFileStore(managedDir, defaultPath);
            store.EnsureReady();
            var result = store.ImportFrom(importPath);

            AssertEqual(2, result.Summary.TotalGroups, "Import should replace the managed synonym file with the imported groups.");
            AssertEqual(1, result.Summary.EnabledGroups, "Import should keep the enabled-group count from the imported file.");
            AssertTrue(!string.IsNullOrWhiteSpace(result.BackupFilePath), "Import should create a backup of the previous managed synonym file.");
            AssertTrue(File.Exists(result.BackupFilePath), "The backup file should exist after importing.");
            AssertEqual(File.ReadAllText(importPath, Utf8Bom), File.ReadAllText(store.ManagedFilePath, Utf8Bom), "Managed synonym file content should match the imported file.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static void ManagedSynonymFileStore_ExportsManagedFile()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var defaultsDir = Path.Combine(tempDir, "defaults");
            var managedDir = Path.Combine(tempDir, "managed");
            Directory.CreateDirectory(defaultsDir);

            var defaultPath = Path.Combine(defaultsDir, "synonyms.json");
            WriteUtf8File(
                defaultPath,
                """
                [
                  {
                    "group_name": "claim",
                    "enabled": true,
                    "terms": ["claim", "insurance claim"],
                    "remark": ""
                  }
                ]
                """);

            var store = new ManagedSynonymFileStore(managedDir, defaultPath);
            store.EnsureReady();

            var exportedPath = store.ExportTo(Path.Combine(tempDir, "exported", "custom_synonyms"));
            var managedContent = File.ReadAllText(store.ManagedFilePath, Utf8Bom);
            var exportedContent = File.ReadAllText(exportedPath, Utf8Bom);

            AssertTrue(File.Exists(exportedPath), "Export should copy the managed synonym file to the requested destination.");
            AssertTrue(exportedPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase), "Export should force a .json file extension.");
            AssertEqual(managedContent, exportedContent, "Exported synonym file content should match the managed synonym file.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }
    private static async Task AudioBatchProcessor_WritesTranscriptAndReportNextToAudio()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var audioDir = Path.Combine(tempDir, "audio");
            Directory.CreateDirectory(audioDir);

            var audioFile = Path.Combine(audioDir, "for_whisper.wav");
            File.WriteAllText(audioFile, "placeholder", Encoding.UTF8);

            var processor = new AudioBatchProcessor(
                new FakeAudioConverter(),
                new FakeAudioTranscriber(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [audioFile] =
                        """
                        [00:00:00 -> 00:00:09]: alpha beta
                        [00:00:09 -> 00:00:12]: gamma
                        """,
                }));

            var response = await processor.ProcessAsync(new BatchProcessRequest
            {
                RawKeywords = "beta",
                PreferredModelName = "ggml-small.bin",
                AudioFolderPath = audioDir,
                OutputFolderPath = string.Empty,
                ProcessingMode = BatchProcessingMode.TranscribeThenSearch,
            });

            var transcriptPath = response.Transcripts.Single().TranscriptFilePath;
            var reportPath = response.Transcripts.Single().HtmlReportPath;

            AssertTrue(File.Exists(transcriptPath), "Expected transcript next to original audio.");
            AssertTrue(File.Exists(reportPath), "Expected HTML report next to original audio.");
            AssertEqual("for_whisper_ggml-small.bin_逐字檔.txt", Path.GetFileName(transcriptPath), "Expected transcript filename to include the selected model name.");
            AssertTrue(
                Regex.IsMatch(Path.GetFileName(reportPath), @"^for_whisper_ggml-small\.bin_逐字檔_Report_\d{14}\.html$"),
                "Expected report filename to use the transcript file name and include a 14-digit timestamp.");
            AssertTrue(
                File.ReadAllText(transcriptPath, Utf8Bom).Contains("[00:00:00 -> 00:00:09]:", StringComparison.Ordinal),
                "Expected generated transcript to include timestamp ranges.");
            AssertEqual(@"C:\models\ggml-small.bin", response.Summary.ModelPath, "Expected the selected model path to be tracked in the batch summary.");
            AssertEqual(string.Empty, response.Summary.TextSummaryPath, "Expected no batch summary file when output folder is blank.");
            AssertEqual(audioDir, response.Summary.RunOutputDirectory, "Expected source folder to be the primary output location.");
            AssertEqual(reportPath, response.Summary.HtmlReportPath, "Expected first HTML report path to be tracked.");
            AssertEqual(1, response.Summary.HtmlReportPaths.Count, "Expected one generated HTML report.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static async Task AudioBatchProcessor_ReusesExistingTranscripts()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptDir = Path.Combine(tempDir, "transcripts");
            Directory.CreateDirectory(transcriptDir);

            var transcriptPath = Path.Combine(transcriptDir, "for_whisper_ggml-medium.bin_逐字檔.txt");
            WriteUtf8File(transcriptPath, "alpha beta");

            var processor = new AudioBatchProcessor(
                new FakeAudioConverter(),
                new FakeAudioTranscriber(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)));

            var response = await processor.ProcessAsync(new BatchProcessRequest
            {
                RawKeywords = "beta",
                AudioFolderPath = transcriptDir,
                OutputFolderPath = string.Empty,
                ProcessingMode = BatchProcessingMode.SearchExistingTranscriptsOnly,
            });

            var reportPath = response.Transcripts.Single().HtmlReportPath;

            AssertTrue(response.Summary.UsedExistingTranscriptsOnly, "Transcript-only mode should be enabled.");
            AssertEqual(0, response.Summary.AudioFilesDiscovered, "Transcript-only mode should not discover audio files.");
            AssertEqual(0, response.Summary.TranscriptFilesCreated, "Transcript-only mode should not create new transcripts.");
            AssertEqual("N/A", response.Summary.ModelPath, "Transcript-only mode should not require a model path.");
            AssertEqual(transcriptDir, response.Summary.TranscriptOutputDirectory, "Existing transcripts should be searched in place.");
            AssertTrue(File.Exists(reportPath), "Expected report next to transcript file.");
            AssertTrue(
                Regex.IsMatch(Path.GetFileName(reportPath), @"^for_whisper_ggml-medium\.bin_逐字檔_Report_\d{14}\.html$"),
                "Expected transcript-only report filename to use the transcript file name and add a 14-digit search timestamp.");
            AssertEqual(1, response.SearchResponse.Summary.TotalMatchOccurrences, "Expected one match from existing transcript.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static async Task AudioBatchProcessor_LinksMatchingAudioForTranscriptOnlyReports()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptDir = Path.Combine(tempDir, "transcripts");
            Directory.CreateDirectory(transcriptDir);

            var transcriptPath = Path.Combine(transcriptDir, "call_ggml-medium.bin_逐字檔.txt");
            var audioPath = Path.Combine(transcriptDir, "call.wav");
            WriteUtf8File(
                transcriptPath,
                """
                [00:01:19 -> 00:01:23]: alpha beta
                """);
            File.WriteAllText(audioPath, "placeholder", Encoding.UTF8);

            var processor = new AudioBatchProcessor(
                new FakeAudioConverter(),
                new FakeAudioTranscriber(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)));

            var response = await processor.ProcessAsync(new BatchProcessRequest
            {
                RawKeywords = "beta",
                AudioFolderPath = transcriptDir,
                OutputFolderPath = string.Empty,
                ProcessingMode = BatchProcessingMode.SearchExistingTranscriptsOnly,
            });

            AssertEqual(audioPath, response.SearchResponse.Results.Single().OriginalSourcePath, "Transcript-only reports should resolve a matching audio file in the same folder.");
            AssertEqual(audioPath, response.Transcripts.Single().AudioFilePath, "Transcript artifacts should keep the resolved audio path.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }
    private static async Task AudioBatchProcessor_RejectsFullModeWithoutAudio()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptDir = Path.Combine(tempDir, "transcripts");
            Directory.CreateDirectory(transcriptDir);

            WriteUtf8File(Path.Combine(transcriptDir, "existing.txt"), "beta");

            var processor = new AudioBatchProcessor(
                new FakeAudioConverter(),
                new FakeAudioTranscriber(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)));

            await AssertThrowsAsync<SearchValidationException>(
                () => processor.ProcessAsync(new BatchProcessRequest
                {
                    RawKeywords = "beta",
                    AudioFolderPath = transcriptDir,
                    OutputFolderPath = string.Empty,
                    ProcessingMode = BatchProcessingMode.TranscribeThenSearch,
                }),
                "Full mode without audio should throw a validation error.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static async Task AudioBatchProcessor_SavesOptionalBatchSummary()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var audioDir = Path.Combine(tempDir, "audio");
            var summaryDir = Path.Combine(tempDir, "summary");
            Directory.CreateDirectory(audioDir);

            var audioFile = Path.Combine(audioDir, "call.wav");
            File.WriteAllText(audioFile, "placeholder", Encoding.UTF8);

            var processor = new AudioBatchProcessor(
                new FakeAudioConverter(),
                new FakeAudioTranscriber(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [audioFile] = "alpha beta",
                }));

            var response = await processor.ProcessAsync(new BatchProcessRequest
            {
                RawKeywords = "beta",
                AudioFolderPath = audioDir,
                OutputFolderPath = summaryDir,
                ProcessingMode = BatchProcessingMode.TranscribeThenSearch,
            });

            AssertTrue(File.Exists(response.Summary.TextSummaryPath), "Expected batch summary file when output folder is provided.");
            AssertTrue(response.Summary.TextSummaryPath.StartsWith(summaryDir, StringComparison.OrdinalIgnoreCase), "Expected batch summary in chosen summary folder.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static void WriteUtf8File(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, Utf8Bom);
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "OlmostTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteDirectory(string path)
    {
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
        {
            Directory.Delete(path, true);
        }
    }

    private static void AssertEqual<T>(T expected, T actual, string message)
    {
        if (!Equals(expected, actual))
        {
            throw new InvalidOperationException(message + " Expected: " + expected + ", Actual: " + actual);
        }
    }

    private static void AssertTrue(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertSequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual, string message)
    {
        var expectedArray = expected.ToArray();
        var actualArray = actual.ToArray();

        if (expectedArray.Length != actualArray.Length)
        {
            throw new InvalidOperationException(message + " Expected length: " + expectedArray.Length + ", Actual length: " + actualArray.Length);
        }

        for (var index = 0; index < expectedArray.Length; index++)
        {
            if (!Equals(expectedArray[index], actualArray[index]))
            {
                throw new InvalidOperationException(message + " Difference at index " + index + ". Expected: " + expectedArray[index] + ", Actual: " + actualArray[index]);
            }
        }
    }

    private static void AssertThrows<TException>(Action action, string failureMessage)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException ex)
        {
            if (string.IsNullOrWhiteSpace(ex.Message))
            {
                throw new InvalidOperationException(failureMessage + " Exception message should not be empty.");
            }

            return;
        }

        throw new InvalidOperationException(failureMessage + " No exception was thrown.");
    }

    private static async Task AssertThrowsAsync<TException>(Func<Task> action, string failureMessage)
        where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException ex)
        {
            if (string.IsNullOrWhiteSpace(ex.Message))
            {
                throw new InvalidOperationException(failureMessage + " Exception message should not be empty.");
            }

            return;
        }

        throw new InvalidOperationException(failureMessage + " No exception was thrown.");
    }

    private sealed class FakeAudioConverter : IAudioConverter
    {
        public void ConvertToWhisperWave(string inputPath, string outputPath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            File.WriteAllText(outputPath, inputPath, Encoding.UTF8);
        }
    }

    private sealed class FakeAudioTranscriber : IAudioTranscriber
    {
        private readonly IReadOnlyDictionary<string, string> transcriptsByAudioPath;

        public FakeAudioTranscriber(IReadOnlyDictionary<string, string> transcriptsByAudioPath)
        {
            this.transcriptsByAudioPath = transcriptsByAudioPath;
        }

        public string ModelPath => ResolveModelPath();

        public string ResolveModelPath(string preferredModelName = "")
        {
            var modelName = string.IsNullOrWhiteSpace(preferredModelName)
                ? WhisperModelLocator.DefaultModelName
                : Path.GetFileName(preferredModelName.Trim());
            return @"C:\models\" + modelName;
        }

        public async Task<string> TranscribeAsync(
            string wavePath,
            string preferredModelName = "",
            CancellationToken cancellationToken = default)
        {
            var originalAudioPath = await File.ReadAllTextAsync(wavePath, cancellationToken);
            return transcriptsByAudioPath.TryGetValue(originalAudioPath, out var transcript)
                ? transcript
                : string.Empty;
        }
    }
}
