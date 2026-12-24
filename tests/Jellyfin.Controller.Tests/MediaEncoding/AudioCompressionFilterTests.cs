using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.MediaEncoding;
using Xunit;

namespace Jellyfin.Controller.Tests.MediaEncoding;

/// <summary>
/// Signal-level regression tests. Set FFMPEG_PATH to run with the playback ffmpeg binary.
/// </summary>
public class AudioCompressionFilterTests
{
    private const int SampleRate = 48000;

    public static bool HasFfmpeg => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FFMPEG_PATH"));

    [Theory(SkipUnless = nameof(HasFfmpeg), Skip = "Set FFMPEG_PATH to run audio signal tests.")]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(6)]
    public async Task Night_ControlsBurstsAndSustainedEffects_AndRecoversDialogue(int channels)
    {
        var input = new float[10 * SampleRate * channels];
        var random = new Random(751);
        for (var frame = 0; frame < input.Length / channels; frame++)
        {
            var time = (double)frame / SampleRate;
            var sample = Dialogue(time);
            if (time >= 3 && time < 5)
            {
                // Ten millisecond bursts at 15 rounds/second, including the first transient.
                sample = ((time - 3) * 15) % 1 < 0.15 ? 0.9 * ((2 * random.NextDouble()) - 1) : 0;
            }
            else if (time >= 5 && time < 7)
            {
                sample = 0.9 * ((2 * random.NextDouble()) - 1);
            }
            else if (time >= 9)
            {
                sample = 0;
            }

            for (var channel = 0; channel < channels; channel++)
            {
                input[(frame * channels) + channel] = (float)sample;
            }
        }

        var output = await FilterAsync(input, channels);
        Assert.Equal(input.Length, output.Length);
        var dialogueDb = RmsDb(output, channels, 1, 2);
        var loudestBurstDb = double.NegativeInfinity;
        for (var start = 3d; start < 4.99; start += 0.01)
        {
            loudestBurstDb = Math.Max(loudestBurstDb, RmsDb(output, channels, start, start + 0.01));
        }

        Assert.InRange(loudestBurstDb - dialogueDb, -3, 3);
        Assert.InRange(RmsDb(output, channels, 5.5, 6.5) - dialogueDb, -3, 3);
        Assert.InRange(RmsDb(output, channels, 7.5, 8.5) - dialogueDb, -1, 1);
        Assert.InRange(dialogueDb - RmsDb(input, channels, 1, 2), 8, 10);
        Assert.All(output, sample => Assert.True(float.IsFinite(sample) && Math.Abs(sample) <= 0.14001f));
        Assert.True(RmsDb(output, channels, 9.5, 10) < -120, "Silence must stay silent.");

        // Compare a settled voiced harmonic signal with its best constant-gain fit.
        // A low residual detects waveform distortion and uncompensated filter delay.
        var second = SampleRate * channels;
        var waveformError = RelativeWaveformError(input.AsSpan(second, second), output.AsSpan(second, second));
        Assert.True(waveformError < 0.03, "Settled dialogue waveform changed beyond the gain envelope.");
    }

    [Fact(SkipUnless = nameof(HasFfmpeg), Skip = "Set FFMPEG_PATH to run audio signal tests.")]
    public async Task Night_LevelsQuietAndLoudSpeech_AndRecoversAfterLoudSpeech()
    {
        var input = new float[6 * SampleRate];
        for (var frame = 0; frame < input.Length; frame++)
        {
            var time = (double)frame / SampleRate;
            var scale = time >= 2 && time < 4 ? 25 : 0.15;
            input[frame] = (float)(scale * Dialogue(time));
        }

        var output = await FilterAsync(input, 1);
        var quiet = RmsDb(output, 1, 1, 2);
        Assert.InRange(quiet, -30, -25);
        Assert.InRange(RmsDb(output, 1, 3, 4) - quiet, 1, 7);
        var loudError = RelativeWaveformError(input.AsSpan(3 * SampleRate, SampleRate), output.AsSpan(3 * SampleRate, SampleRate));
        Assert.True(loudError < 0.01, "Sustained loud speech should retain its waveform.");
        Assert.InRange(RmsDb(output, 1, 4.5, 5) - quiet, -4, 1);
        Assert.InRange(RmsDb(output, 1, 5, 6) - quiet, -1, 1);
    }

    [Fact(SkipUnless = nameof(HasFfmpeg), Skip = "Set FFMPEG_PATH to run audio signal tests.")]
    public async Task Night_LevelsPassages_ButPreservesSyllableContrast()
    {
        var input = new float[3 * SampleRate];
        for (var frame = 0; frame < input.Length; frame++)
        {
            var time = (double)frame / SampleRate;
            var music = 0.01 * (Math.Sin(2 * Math.PI * 101 * time) + (0.5 * Math.Sin(2 * Math.PI * 202 * time)));
            var dialogue = time < 1 ? 0 : (1 + (0.6 * Math.Sin(2 * Math.PI * 3 * time))) * Dialogue(time);
            input[frame] = (float)(music + dialogue);
        }

        var output = await FilterAsync(input, 1);
        // Level the two passages, but retain the rise and fall within a syllable.
        var bed = RmsDb(output, 1, 0.5, 1);
        Assert.InRange(RmsDb(output, 1, 1.5, 2.5) - bed, 0, 3);
        var contrast = RmsDb(output, 1, 2.05, 2.12) - RmsDb(output, 1, 2.22, 2.28);
        Assert.InRange(contrast, 5, 9);
    }

    [Fact(SkipUnless = nameof(HasFfmpeg), Skip = "Set FFMPEG_PATH to run audio signal tests.")]
    public async Task Night_IsolatedSurroundEffect_UsesSameGainAsMono_AndPreservesChannelBalance()
    {
        var mono = new float[SampleRate];
        var surround = new float[SampleRate * 6];
        for (var frame = 0; frame < mono.Length; frame++)
        {
            var sample = (float)(0.8 * Math.Sin(2 * Math.PI * 180 * frame / SampleRate));
            mono[frame] = sample;
            surround[(frame * 6) + 4] = sample;
            surround[(frame * 6) + 2] = sample * 0.1f;
        }

        var monoOutput = await FilterAsync(mono, 1);
        var surroundOutput = await FilterAsync(surround, 6);
        Assert.Equal(surround.Length, surroundOutput.Length);
        for (var frame = SampleRate / 2; frame < SampleRate; frame++)
        {
            Assert.InRange(Math.Abs(surroundOutput[(frame * 6) + 4] - monoOutput[frame]), 0, 0.000001);
            Assert.InRange(Math.Abs(surroundOutput[(frame * 6) + 2] - (monoOutput[frame] * 0.1f)), 0, 0.000001);
            Assert.Equal(0f, surroundOutput[frame * 6]);
        }
    }

    private static double RelativeWaveformError(ReadOnlySpan<float> input, ReadOnlySpan<float> output)
    {
        double cross = 0;
        double inputPower = 0;
        double outputPower = 0;
        for (var i = 0; i < input.Length; i++)
        {
            cross += input[i] * (double)output[i];
            inputPower += input[i] * (double)input[i];
            outputPower += output[i] * (double)output[i];
        }

        var gain = cross / inputPower;
        double errorPower = 0;
        for (var i = 0; i < input.Length; i++)
        {
            var error = output[i] - (gain * input[i]);
            errorPower += error * error;
        }

        return Math.Sqrt(errorPower / outputPower);
    }

    private static double Dialogue(double time)
    {
        return 0.025 * (Math.Sin(2 * Math.PI * 180 * time)
            + (0.4 * Math.Sin(2 * Math.PI * 360 * time))
            + (0.2 * Math.Sin(2 * Math.PI * 720 * time)));
    }

    private static double RmsDb(float[] samples, int channels, double start, double end)
    {
        var first = (int)(start * SampleRate) * channels;
        var last = Math.Min((int)(end * SampleRate) * channels, samples.Length);
        double power = 0;
        for (var i = first; i < last; i++)
        {
            power += samples[i] * (double)samples[i];
        }

        return 10 * Math.Log10(Math.Max(1e-24, power / (last - first)));
    }

    private static async Task<float[]> FilterAsync(float[] samples, int channels)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(Environment.GetEnvironmentVariable("FFMPEG_PATH")!)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            }
        };
        foreach (var argument in new[]
        {
            "-hide_banner", "-nostdin", "-v", "error", "-f", "f32le", "-ar", "48000", "-ac", channels.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-i", "pipe:0", "-af", AudioCompressionFilter.NightFilter, "-c:a", "pcm_f32le", "-f", "f32le", "pipe:1"
        })
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        process.Start();
        using var killOnTimeout = timeout.Token.Register(() =>
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        });
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        using var output = new MemoryStream();
        var read = process.StandardOutput.BaseStream.CopyToAsync(output, timeout.Token);
        await process.StandardInput.BaseStream.WriteAsync(MemoryMarshal.AsBytes(samples.AsSpan()).ToArray(), timeout.Token);
        process.StandardInput.Close();
        await read;
        await process.WaitForExitAsync(timeout.Token);
        Assert.True(process.ExitCode == 0, await stderr);
        return MemoryMarshal.Cast<byte, float>(output.ToArray()).ToArray();
    }
}
