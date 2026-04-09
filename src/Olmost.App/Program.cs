using Olmost.Core;

namespace Olmost.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        var modelLocator = new WhisperModelLocator();
        var synonymStore = new ManagedSynonymFileStore(
            AppStoragePaths.GetManagedSynonymDirectory(),
            AppStoragePaths.GetBundledDefaultSynonymPath());
        var batchProcessor = new AudioBatchProcessor(
            new NAudioAudioConverter(),
            new WhisperAudioTranscriber(modelLocator));

        Application.Run(new MainForm(batchProcessor, synonymStore));
    }
}
