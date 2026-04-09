using System.Text;
using System.Text.RegularExpressions;
using Olmost.Core;

internal static class Program
{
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
        RunTest("HTML report lists time range and nearby context", HtmlReportBuilder_ListsTimeRangeAndNearbyContext);
        RunTest("ManagedSynonymFileStore seeds managed file from default", ManagedSynonymFileStore_SeedsManagedFileFromDefault);
        RunTest("ManagedSynonymFileStore imports valid file and creates backup", ManagedSynonymFileStore_ImportsValidFileAndCreatesBackup);
        RunTest("ManagedSynonymFileStore exports managed file", ManagedSynonymFileStore_ExportsManagedFile);
        await RunAsyncTest("AudioBatchProcessor writes transcript and report next to audio", AudioBatchProcessor_WritesTranscriptAndReportNextToAudio);
        await RunAsyncTest("AudioBatchProcessor reuses existing transcripts", AudioBatchProcessor_ReusesExistingTranscripts);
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
        var keywords = SearchEngine.ParseKeywords("遺產 || 繼承 || 遺產 ||   ");
        AssertSequenceEqual(["遺產", "繼承"], keywords, "Keywords should be trimmed and deduplicated.");
    }

    private static void ResolveKeywords_UsesEnabledSynonyms_WhenKeywordBlank()
    {
        var rules = new List<SynonymRule>
        {
            new()
            {
                GroupName = "inheritance",
                Enabled = true,
            },
            new()
            {
                GroupName = "disabled",
                Enabled = false,
            },
        };

        rules[0].Terms.Add("遺產");
        rules[0].Terms.Add("遺留財產");
        rules[1].Terms.Add("保單");
        rules[1].Terms.Add("保險保單");

        var keywords = SearchEngine.ResolveKeywords(string.Empty, rules);
        AssertSequenceEqual(["遺產", "遺留財產"], keywords, "Blank keywords should use enabled synonym terms.");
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
            File.WriteAllText(transcriptPath, "這是一段遺產紀錄", new UTF8Encoding(true));

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "遺產",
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
            File.WriteAllText(transcriptPath, "這是遺\r\n產案件", new UTF8Encoding(true));

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "遺產",
                FolderPath = tempDir,
            });

            AssertEqual(1, response.Results.Count, "A keyword split by line breaks should still match.");
            AssertEqual("遺 產", response.Results[0].MatchedKeyword, "Matched keyword should be normalized for display.");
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
                GroupName = "理專群",
                Enabled = true,
            },
        };

        rules[0].Terms.Add("理專");
        rules[0].Terms.Add("理財專員");
        rules[0].Terms.Add("理財人員");

        var expanded = SearchEngine.ExpandKeywords(["理*專"], rules, out var expansionMap);

        AssertSequenceEqual(["理*專", "理*員"], expanded, "Wildcard keyword should expand through the matching synonym group and deduplicate patterns.");
        AssertSequenceEqual(["理*專"], expansionMap["理*專"], "Original wildcard keyword should map to itself.");
        AssertSequenceEqual(["理*專"], expansionMap["理*員"], "Expanded wildcard keyword should map back to the original wildcard keyword.");
    }

    private static void SearchEngine_MatchesWildcardAcrossLineBreaks()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptPath = Path.Combine(tempDir, "split_wildcard.txt");
            File.WriteAllText(transcriptPath, "這是理\n財專案件", new UTF8Encoding(true));

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "理*專",
                FolderPath = tempDir,
            });

            AssertEqual(1, response.Results.Count, "Wildcard keyword should match across line breaks.");
            AssertEqual("理 財專", response.Results[0].MatchedKeyword, "Wildcard match should preserve normalized cross-line display.");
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
            File.WriteAllText(transcriptPath, "後續由理\n財人員協助處理", new UTF8Encoding(true));

            var synonymsPath = Path.Combine(tempDir, "synonyms.json");
            File.WriteAllText(
                synonymsPath,
                """
                [
                  {
                    "group_name": "理專群",
                    "enabled": true,
                    "terms": ["理專", "理財專員", "理財人員"],
                    "remark": ""
                  }
                ]
                """,
                new UTF8Encoding(true));

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "理*專",
                FolderPath = tempDir,
                SynonymsPath = synonymsPath,
            });

            AssertEqual(1, response.Results.Count, "Wildcard keyword should use the matched synonym group.");
            AssertEqual("理 財人員", response.Results[0].MatchedKeyword, "Wildcard synonym hit should reflect the actual matched text.");
            AssertSequenceEqual(["理*專"], response.Results[0].SourceKeywords, "Expanded wildcard hit should map back to the original wildcard keyword.");
            AssertSequenceEqual(["理*專", "理*員"], response.Summary.ExpandedKeywords, "Expanded keywords should contain the deduplicated wildcard patterns.");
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
            File.WriteAllText(
                transcriptPath,
                """
                [00:00:09 -> 00:00:12]: 這是遺
                [00:00:12 -> 00:00:15]: 產分配流程
                """,
                new UTF8Encoding(true));

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "遺產",
                FolderPath = tempDir,
            });

            AssertEqual(1, response.Results.Count, "A keyword split across timestamped lines should still match.");
            AssertEqual("遺 產", response.Results[0].MatchedKeyword, "Timestamp tags should not appear in the matched keyword.");
            AssertEqual("00:00:09 -> 00:00:15", response.Results[0].MatchTimeRange, "Expected combined time range across matched segments.");
            AssertTrue(response.Results[0].Snippet.Contains("這是", StringComparison.Ordinal), "Snippet should keep nearby transcript text.");
        }
        finally
        {
            DeleteDirectory(tempDir);
        }
    }

    private static void HtmlReportBuilder_ListsTimeRangeAndNearbyContext()
    {
        var tempDir = CreateTempDirectory();

        try
        {
            var transcriptPath = Path.Combine(tempDir, "timed.txt");
            File.WriteAllText(
                transcriptPath,
                """
                [00:00:09 -> 00:00:12]: 甲乙丙丁戊己庚辛壬癸這是遺
                [00:00:12 -> 00:00:15]: 產分配流程與後續說明甲乙丙丁戊己庚辛壬癸
                """,
                new UTF8Encoding(true));

            var response = SearchEngine.Execute(new SearchRequest
            {
                RawKeywords = "遺產",
                FolderPath = tempDir,
            });

            var reportPath = Path.Combine(tempDir, "timed_Report.html");
            HtmlReportBuilder.SaveReportAs(response, reportPath);

            var html = File.ReadAllText(reportPath, new UTF8Encoding(true));
            AssertTrue(html.Contains("<title>Olmost 搜尋報表 - timed.txt</title>", StringComparison.Ordinal), "HTML report title should include the transcript file name for single-file reports.");
            AssertTrue(html.Contains("時間區間", StringComparison.Ordinal), "HTML report should display the time range label.");
            AssertTrue(html.Contains("00:00:09 -&gt; 00:00:15", StringComparison.Ordinal), "HTML report should encode the matched time range.");
            AssertTrue(html.Contains("前後 20 字", StringComparison.Ordinal), "HTML report should label the nearby context snippet.");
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
            File.WriteAllText(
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
                """,
                new UTF8Encoding(true));

            var store = new ManagedSynonymFileStore(managedDir, defaultPath);
            var summary = store.EnsureReady();

            AssertTrue(File.Exists(store.ManagedFilePath), "Managed synonym file should be created from the bundled default.");
            AssertEqual(1, summary.TotalGroups, "Expected one synonym group after seeding the managed file.");
            AssertEqual(1, summary.EnabledGroups, "Expected one enabled synonym group after seeding the managed file.");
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
            File.WriteAllText(
                defaultPath,
                """
                [
                  {
                    "group_name": "seed",
                    "enabled": true,
                    "terms": ["alpha", "beta"],
                    "remark": ""
                  }
                ]
                """,
                new UTF8Encoding(true));

            var importPath = Path.Combine(tempDir, "import.json");
            File.WriteAllText(
                importPath,
                """
                [
                  {
                    "group_name": "advisor",
                    "enabled": true,
                    "terms": ["financial advisor", "advisor"],
                    "remark": ""
                  },
                  {
                    "group_name": "policy",
                    "enabled": false,
                    "terms": ["insurance", "policy"],
                    "remark": ""
                  }
                ]
                """,
                new UTF8Encoding(true));

            var store = new ManagedSynonymFileStore(managedDir, defaultPath);
            store.EnsureReady();
            var result = store.ImportFrom(importPath);

            AssertEqual(2, result.Summary.TotalGroups, "Import should replace the managed synonym file with the imported groups.");
            AssertEqual(1, result.Summary.EnabledGroups, "Import should keep the enabled-group count from the imported file.");
            AssertTrue(!string.IsNullOrWhiteSpace(result.BackupFilePath), "Import should create a backup of the previous managed synonym file.");
            AssertTrue(File.Exists(result.BackupFilePath), "The backup file should exist after importing.");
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
            File.WriteAllText(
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
                """,
                new UTF8Encoding(true));

            var store = new ManagedSynonymFileStore(managedDir, defaultPath);
            store.EnsureReady();

            var exportedPath = store.ExportTo(Path.Combine(tempDir, "exported", "custom_synonyms"));
            var managedContent = File.ReadAllText(store.ManagedFilePath, new UTF8Encoding(true));
            var exportedContent = File.ReadAllText(exportedPath, new UTF8Encoding(true));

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

            var synonymsPath = Path.Combine(tempDir, "synonyms.json");
            File.WriteAllText(
                synonymsPath,
                """
                [
                  {
                    "group_name": "inheritance",
                    "enabled": true,
                    "terms": ["遺產", "遺留財產"],
                    "remark": ""
                  }
                ]
                """,
                new UTF8Encoding(true));

            var processor = new AudioBatchProcessor(
                new FakeAudioConverter(),
                new FakeAudioTranscriber(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [audioFile] =
                        """
                        [00:00:00 -> 00:00:09]: 這裡提到遺
                        [00:00:09 -> 00:00:12]: 產分配
                        """,
                }));

            var response = await processor.ProcessAsync(new BatchProcessRequest
            {
                RawKeywords = "遺產",
                AudioFolderPath = audioDir,
                SynonymsPath = synonymsPath,
                OutputFolderPath = string.Empty,
                ProcessingMode = BatchProcessingMode.TranscribeThenSearch,
            });

            var transcriptPath = response.Transcripts.Single().TranscriptFilePath;
            var reportPath = response.Transcripts.Single().HtmlReportPath;

            AssertTrue(File.Exists(transcriptPath), "Expected transcript next to original audio.");
            AssertTrue(File.Exists(reportPath), "Expected HTML report next to original audio.");
            AssertTrue(
                Regex.IsMatch(Path.GetFileName(transcriptPath), @"^for_whisper_逐字檔_\d{14}\.txt$"),
                "Expected transcript filename to include a 14-digit timestamp.");
            AssertTrue(
                Regex.IsMatch(Path.GetFileName(reportPath), @"^for_whisper_Report_\d{14}\.html$"),
                "Expected report filename to include a 14-digit timestamp.");
            AssertTrue(
                File.ReadAllText(transcriptPath, new UTF8Encoding(true)).Contains("[00:00:00 -> 00:00:09]:", StringComparison.Ordinal),
                "Expected generated transcript to include timestamp ranges.");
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

            var transcriptPath = Path.Combine(transcriptDir, "for_whisper_逐字檔_20260409112233.txt");
            File.WriteAllText(transcriptPath, "這份逐字稿提到遺\n產與分配", new UTF8Encoding(true));

            var synonymsPath = Path.Combine(tempDir, "synonyms.json");
            File.WriteAllText(
                synonymsPath,
                """
                [
                  {
                    "group_name": "inheritance",
                    "enabled": true,
                    "terms": ["遺產", "遺留財產"],
                    "remark": ""
                  }
                ]
                """,
                new UTF8Encoding(true));

            var processor = new AudioBatchProcessor(
                new FakeAudioConverter(),
                new FakeAudioTranscriber(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)));

            var response = await processor.ProcessAsync(new BatchProcessRequest
            {
                RawKeywords = "遺產",
                AudioFolderPath = transcriptDir,
                SynonymsPath = synonymsPath,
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
                Regex.IsMatch(Path.GetFileName(reportPath), @"^for_whisper_Report_20260409112233_\d{14}\.html$"),
                "Expected transcript-only report filename to preserve the transcript timestamp and add a new 14-digit search timestamp.");
            AssertEqual(1, response.SearchResponse.Summary.TotalMatchOccurrences, "Expected one match from existing transcript.");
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

            File.WriteAllText(Path.Combine(transcriptDir, "existing.txt"), "只有逐字稿沒有音檔", new UTF8Encoding(true));

            var processor = new AudioBatchProcessor(
                new FakeAudioConverter(),
                new FakeAudioTranscriber(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)));

            await AssertThrowsAsync<SearchValidationException>(
                () => processor.ProcessAsync(new BatchProcessRequest
                {
                    RawKeywords = "遺產",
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
                    [audioFile] = "這裡提到遺產",
                }));

            var response = await processor.ProcessAsync(new BatchProcessRequest
            {
                RawKeywords = "遺產",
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

        public string ModelPath => "fake-model.bin";

        public async Task<string> TranscribeAsync(string wavePath, CancellationToken cancellationToken = default)
        {
            var originalAudioPath = await File.ReadAllTextAsync(wavePath, cancellationToken);
            return transcriptsByAudioPath.TryGetValue(originalAudioPath, out var transcript)
                ? transcript
                : string.Empty;
        }
    }
}
