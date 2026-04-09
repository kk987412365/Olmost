using System.Globalization;

namespace Olmost.Core;

public sealed class ManagedSynonymFileStore
{
    private const string ManagedFileName = "synonyms.json";

    public ManagedSynonymFileStore(string managedDirectoryPath, string bundledDefaultFilePath)
    {
        if (string.IsNullOrWhiteSpace(managedDirectoryPath))
        {
            throw new ArgumentException("Managed synonym directory is required.", nameof(managedDirectoryPath));
        }

        if (string.IsNullOrWhiteSpace(bundledDefaultFilePath))
        {
            throw new ArgumentException("Bundled default synonym file is required.", nameof(bundledDefaultFilePath));
        }

        ManagedDirectoryPath = Path.GetFullPath(managedDirectoryPath.Trim());
        BundledDefaultFilePath = Path.GetFullPath(bundledDefaultFilePath.Trim());
    }

    public string ManagedDirectoryPath { get; }

    public string BundledDefaultFilePath { get; }

    public string ManagedFilePath => Path.Combine(ManagedDirectoryPath, ManagedFileName);

    public SynonymFileSummary EnsureReady()
    {
        Directory.CreateDirectory(ManagedDirectoryPath);

        if (!File.Exists(ManagedFilePath))
        {
            SeedFromBundledDefault();
        }

        return LoadSummary();
    }

    public SynonymImportResult ImportFrom(string sourcePath)
    {
        var validatedSourcePath = ValidateExistingJsonFile(sourcePath, "匯入的 synonyms.json");
        Directory.CreateDirectory(ManagedDirectoryPath);

        SearchEngine.LoadSynonymRules(validatedSourcePath);

        var backupPath = string.Empty;
        if (File.Exists(ManagedFilePath) &&
            !string.Equals(validatedSourcePath, ManagedFilePath, StringComparison.OrdinalIgnoreCase))
        {
            backupPath = Path.Combine(
                ManagedDirectoryPath,
                "synonyms_backup_" + DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + ".json");
            File.Copy(ManagedFilePath, backupPath, overwrite: false);
        }

        if (!string.Equals(validatedSourcePath, ManagedFilePath, StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(validatedSourcePath, ManagedFilePath, overwrite: true);
        }

        return new SynonymImportResult(LoadSummary(), backupPath);
    }

    public string ExportTo(string destinationPath)
    {
        EnsureReady();

        var validatedDestinationPath = ValidateDestinationJsonFile(destinationPath);
        Directory.CreateDirectory(Path.GetDirectoryName(validatedDestinationPath)!);

        if (!string.Equals(validatedDestinationPath, ManagedFilePath, StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(ManagedFilePath, validatedDestinationPath, overwrite: true);
        }

        return validatedDestinationPath;
    }

    private SynonymFileSummary LoadSummary()
    {
        var rules = SearchEngine.LoadSynonymRules(ManagedFilePath);
        return new SynonymFileSummary
        {
            ManagedFilePath = ManagedFilePath,
            TotalGroups = rules.Count,
            EnabledGroups = rules.Count(rule => rule.Enabled),
            LastUpdatedTime = File.GetLastWriteTime(ManagedFilePath),
        };
    }

    private void SeedFromBundledDefault()
    {
        if (!File.Exists(BundledDefaultFilePath))
        {
            throw new SearchValidationException("找不到程式內建的 synonyms.json 範本，請重新安裝 Olmost。");
        }

        SearchEngine.LoadSynonymRules(BundledDefaultFilePath);
        File.Copy(BundledDefaultFilePath, ManagedFilePath, overwrite: true);
    }

    private static string ValidateExistingJsonFile(string path, string displayName)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new SearchValidationException(displayName + " 路徑不能空白。");
        }

        string fullPath;

        try
        {
            fullPath = Path.GetFullPath(path.Trim());
        }
        catch (Exception ex)
        {
            throw new SearchValidationException(displayName + " 路徑格式不正確。", ex);
        }

        if (!File.Exists(fullPath))
        {
            throw new SearchValidationException("找不到" + displayName + "：" + fullPath);
        }

        if (!string.Equals(Path.GetExtension(fullPath), ".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new SearchValidationException(displayName + " 必須是 .json 檔案。");
        }

        return fullPath;
    }

    private static string ValidateDestinationJsonFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new SearchValidationException("請指定匯出的 synonyms.json 位置。");
        }

        string fullPath;

        try
        {
            fullPath = Path.GetFullPath(path.Trim());
        }
        catch (Exception ex)
        {
            throw new SearchValidationException("匯出檔案路徑格式不正確。", ex);
        }

        if (!string.Equals(Path.GetExtension(fullPath), ".json", StringComparison.OrdinalIgnoreCase))
        {
            fullPath += ".json";
        }

        return fullPath;
    }
}

public sealed class SynonymFileSummary
{
    public string ManagedFilePath { get; init; } = string.Empty;

    public int TotalGroups { get; init; }

    public int EnabledGroups { get; init; }

    public DateTime LastUpdatedTime { get; init; }
}

public sealed class SynonymImportResult
{
    public SynonymImportResult(SynonymFileSummary summary, string backupFilePath)
    {
        Summary = summary;
        BackupFilePath = backupFilePath;
    }

    public SynonymFileSummary Summary { get; }

    public string BackupFilePath { get; }
}
