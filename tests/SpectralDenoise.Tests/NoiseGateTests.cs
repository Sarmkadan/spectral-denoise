using System;
using Xunit;

namespace SpectralDenoise.Tests;

/// <summary>
/// Tests for <see cref="NoiseGate"/> covering argument validation, gating behaviour, and state handling.
/// </summary>
public class NoiseGateTests
{
    private const int SampleRate = 16000;
    private const float AttackMs = 5f;
    private const float ReleaseMs = 100f;

    private static NoiseGate CreateGate(float attackMs = AttackMs, float releaseMs = ReleaseMs)
        => new NoiseGate(SampleRate, attackMs: attackMs, releaseMs: releaseMs);

    private static float[] Sine(int length, float amplitude, float frequency)
    {
        var samples = new float[length];
        for (int i = 0; i < length; i++)
        {
            samples[i] = amplitude * (float)Math.Sin(2 * Math.PI * frequency * i / SampleRate);
        }

        return samples;
    }

    private static float[] Noise(int length, float amplitude, int seed)
    {
        var random = new Random(seed);
        var samples = new float[length];
        for (int i = 0; i < length; i++)
        {
            samples[i] = amplitude * (float)(random.NextDouble() * 2.0 - 1.0);
        }

        return samples;
    }

    /// <summary>
    /// Tests that the constructor rejects a non-positive sample rate.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_NonPositiveSampleRate_ThrowsArgumentOutOfRangeException(int sampleRate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NoiseGate(sampleRate));
    }

    /// <summary>
    /// Tests that the constructor rejects an attack time outside [MinAttackMs, MaxAttackMs].
    /// </summary>
    [Theory]
    [InlineData(0.05f)]
    [InlineData(1000.5f)]
    public void Constructor_AttackOutOfRange_ThrowsArgumentOutOfRangeException(float attackMs)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NoiseGate(SampleRate, attackMs: attackMs));
    }

    /// <summary>
    /// Tests that the constructor rejects a release time outside [MinReleaseMs, 5000].
    /// </summary>
    [Theory]
    [InlineData(0.5f)]
    [InlineData(5000.5f)]
    public void Constructor_ReleaseOutOfRange_ThrowsArgumentOutOfRangeException(float releaseMs)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NoiseGate(SampleRate, releaseMs: releaseMs));
    }

    /// <summary>
    /// Tests that the constructor accepts attack and release times at the boundaries of their valid ranges.
    /// </summary>
    [Theory]
    [InlineData(0.1f, 1f)]
    [InlineData(1000f, 5000f)]
    public void Constructor_AttackAndReleaseAtBoundaries_DoesNotThrow(float attackMs, float releaseMs)
    {
        var gate = new NoiseGate(SampleRate, attackMs: attackMs, releaseMs: releaseMs);

        Assert.NotNull(gate);
    }

    /// <summary>
    /// Tests that Process rejects a null input buffer.
    /// </summary>
    [Fact]
    public void Process_NullSamples_ThrowsArgumentNullException()
    {
        var gate = CreateGate();

        Assert.Throws<ArgumentNullException>(() => gate.Process(null!, SampleRate));
    }

    /// <summary>
    /// Tests that Process rejects an empty input buffer.
    /// </summary>
    [Fact]
    public void Process_EmptySamples_ThrowsArgumentException()
    {
        var gate = CreateGate();

        Assert.ThrowsAny<ArgumentException>(() => gate.Process(Array.Empty<float>(), SampleRate));
    }

    /// <summary>
    /// Tests that Process rejects a non-positive sample rate.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Process_NonPositiveSampleRate_ThrowsArgumentException(int sampleRate)
    {
        var gate = CreateGate();

        Assert.ThrowsAny<ArgumentException>(() => gate.Process(new float[] { 0.5f }, sampleRate));
    }

    /// <summary>
    /// Tests that a loud tone well above the threshold passes through and its output never exceeds the input amplitude.
    /// </summary>
    [Fact]
    public void Process_LoudTone_PassesThroughWithoutExceedingInputAmplitude()
    {
        // 0.5 amplitude is about -6 dBFS, roughly 39 dB above the -45 dB default threshold.
        var gate = CreateGate();
        float[] input = Sine(SampleRate, amplitude: 0.5f, frequency: 1000f);

        float[] output = gate.Process(input, SampleRate);

        Assert.Equal(input.Length, output.Length);
        for (int i = 0; i < input.Length; i++)
        {
            Assert.True(Math.Abs(output[i]) <= Math.Abs(input[i]) + 1e-6f,
                $"Sample {i}: |output| {Math.Abs(output[i])} exceeds |input| {Math.Abs(input[i])}.");
        }

        // Gain stays near unity, so the RMS level is preserved.
        double inputRms = Math.Sqrt(input.Average(s => (double)s * s));
        double outputRms = Math.Sqrt(output.Average(s => (double)s * s));
        Assert.True(outputRms >= 0.99 * inputRms, $"Output RMS {outputRms} dropped below 99% of input RMS {inputRms}.");
    }

    /// <summary>
    /// Tests that low-level noise below the threshold is attenuated to near zero after several release time constants.
    /// </summary>
    [Fact]
    public void Process_NoiseBelowThreshold_AttenuatedNearZeroAfterReleaseTimeConstants()
    {
        // 0.001 amplitude is about -60 dBFS, below the -45 dB default threshold.
        // Ten release time constants (10 * 100 ms) leave the gain at exp(-10), about 4.5e-5.
        var gate = CreateGate(releaseMs: ReleaseMs);
        int tenTimeConstantsInSamples = (int)(10 * ReleaseMs / 1000.0 * SampleRate);
        int length = tenTimeConstantsInSamples + 1000;
        float[] input = Noise(length, amplitude: 0.001f, seed: 42);

        float[] output = gate.Process(input, SampleRate);

        for (int i = length - 1000; i < length; i++)
        {
            Assert.True(Math.Abs(output[i]) < 1e-6f, $"Sample {i}: output {output[i]} not attenuated near zero.");
        }
    }

    /// <summary>
    /// Tests that processing the same buffer after Reset produces identical output.
    /// </summary>
    [Fact]
    public void Reset_ProcessSameBufferTwice_ProducesIdenticalOutput()
    {
        // Mix loud and quiet sections so that the gain state actually changes during processing.
        float[] loud = Sine(4000, amplitude: 0.5f, frequency: 440f);
        float[] quiet = Noise(4000, amplitude: 0.001f, seed: 7);
        float[] input = new float[loud.Length + quiet.Length];
        loud.CopyTo(input, 0);
        quiet.CopyTo(input, loud.Length);

        var gate = CreateGate();
        float[] first = gate.Process(input, SampleRate);
        gate.Reset();
        float[] second = gate.Process(input, SampleRate);

        Assert.Equal(first, second);
    }

    /// <summary>
    /// Tests that gain state carries over between Process calls when Reset is not called.
    /// </summary>
    [Fact]
    public void Process_WithoutReset_GainStateCarriesOverBetweenCalls()
    {
        // Close the gate with a long quiet segment, then feed a loud buffer.
        var gate = CreateGate();
        gate.Process(Noise(SampleRate, amplitude: 0.001f, seed: 1), SampleRate);

        // Constant level so the first sample is non-zero (a sine starts at 0).
        float[] loud = new float[64];
        Array.Fill(loud, 0.5f);
        float[] carried = gate.Process(loud, SampleRate);

        float[] fresh = CreateGate().Process(loud, SampleRate);

        // A fresh gate starts at unity gain; the carried-over gate is still nearly closed.
        Assert.Equal(loud[0], fresh[0], precision: 6);
        Assert.True(Math.Abs(carried[0]) < 0.01f,
            $"Carried-over first sample {carried[0]} should be heavily attenuated by the closed gate.");
        Assert.NotEqual(fresh[0], carried[0]);
    }
}
