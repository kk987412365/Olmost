using System.Text;
using Olmost.Core;
using Whisper.net;
using System.Globalization;

namespace Olmost.App;

public sealed class WhisperAudioTranscriber : IAudioTranscriber
{
    private readonly WhisperModelLocator modelLocator;
    private readonly Dictionary<string, string> resolvedModelPaths = new(StringComparer.OrdinalIgnoreCase);

    public WhisperAudioTranscriber(WhisperModelLocator modelLocator)
    {
        this.modelLocator = modelLocator;
    }

    public string ModelPath => ResolveModelPath();

    public string ResolveModelPath(string preferredModelName = "")
    {
        var cacheKey = string.IsNullOrWhiteSpace(preferredModelName)
            ? string.Empty
            : Path.GetFileName(preferredModelName.Trim());

        if (!resolvedModelPaths.TryGetValue(cacheKey, out var resolvedModelPath))
        {
            resolvedModelPath = modelLocator.ResolveModelPath(cacheKey);
            resolvedModelPaths[cacheKey] = resolvedModelPath;
        }

        return resolvedModelPath;
    }

    public async Task<string> TranscribeAsync(
        string wavePath,
        string preferredModelName = "",
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wavePath);

        var builder = new StringBuilder();

        using var factory = WhisperFactory.FromPath(ResolveModelPath(preferredModelName));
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
