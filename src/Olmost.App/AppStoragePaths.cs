namespace Olmost.App;

internal static class AppStoragePaths
{
    public static string GetManagedSynonymDirectory() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Olmost",
            "Config");

    public static string GetBundledDefaultSynonymPath() =>
        Path.Combine(AppContext.BaseDirectory, "defaults", "synonyms.json");
}
