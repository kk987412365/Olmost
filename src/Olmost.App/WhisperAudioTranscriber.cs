using System.Text;
using Olmost.Core;
using Whisper.net;
using System.Globalization;

namespace Olmost.App;

public sealed class WhisperAudioTranscriber : IAudioTranscriber
{
    private readonly WhisperModelLocator modelLocator;
    private string? resolvedModelPath;

    public WhisperAudioTranscriber(WhisperModelLocator modelLocator)
    {
        this.modelLocator = modelLocator;
    }

    public string ModelPath => resolvedModelPath ??= modelLocator.ResolveModelPath();

    public async Task<string> TranscribeAsync(string wavePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wavePath);

        var builder = new StringBuilder();

        using var factory = WhisperFactory.FromPath(ModelPath);
        using var processor = factory.CreateBuilder()
            .WithLanguage("zh")
            .Build();
        await using var fileStream = File.OpenRead(wavePath);

        await foreach (var segment in processor.ProcessAsync(fileStream))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(segment.Text))
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.AppendLine();
            }

            builder.Append('[');
            builder.Append(FormatTime(segment.Start));
            builder.Append(" -> ");
            builder.Append(FormatTime(segment.End));
            builder.Append("]: ");
            builder.Append(segment.Text.Trim());
        }

        return builder.ToString();
    }

    private static string FormatTime(TimeSpan value) =>
        value.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
}
