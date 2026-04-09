using NAudio.Wave;
using Olmost.Core;

namespace Olmost.App;

public sealed class NAudioAudioConverter : IAudioConverter
{
    public void ConvertToWhisperWave(string inputPath, string outputPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        using var reader = new AudioFileReader(inputPath);
        var outputFormat = new WaveFormat(16000, 16, 1);
        using var resampler = new MediaFoundationResampler(reader, outputFormat)
        {
            ResamplerQuality = 60,
        };

        WaveFileWriter.CreateWaveFile(outputPath, resampler);
    }
}
