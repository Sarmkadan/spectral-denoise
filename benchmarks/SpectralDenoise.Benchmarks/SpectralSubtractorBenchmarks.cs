using BenchmarkDotNet.Attributes;

namespace SpectralDenoise.Benchmarks;

/// <summary>
/// Measures <see cref="SpectralSubtractor.Process(ReadOnlySpan{float}, double[], IProgress{double}?, CancellationToken)"/>
/// on synthetic 44.1 kHz noisy audio for 1 s and 10 s inputs and frame sizes 512 and 2048.
/// <para>
/// The signal is a 440 Hz tone plus seeded uniform white noise. The first 0.5 s is noise-only and is used to
/// estimate the noise profile via <see cref="SpectralSubtractor.EstimateNoiseProfile(ReadOnlySpan{float})"/>
/// during <see cref="Setup"/>, so the timed region covers only the denoising pass.
/// </para>
/// <para>
/// The hop is <c>FrameSize / 4</c>, which satisfies COLA for the periodic Hann window used by default.
/// <see cref="SpectralSubtractor.ResetSmoothing"/> runs before each invocation so every iteration starts from the same
/// smoothing state; its cost (a single array clear) is negligible next to the STFT work.
/// </para>
/// <para>
/// <see cref="MemoryDiagnoser"/> reports the allocations of one <c>Process</c> call, which is dominated by the
/// returned output buffer and the per-call working arrays.
/// </para>
/// </summary>
[MemoryDiagnoser]
public class SpectralSubtractorBenchmarks
{
    private const int SampleRate = 44_100;
    private const int Seed = 42;
    private const double NoiseHeadSeconds = 0.5;
    private const double ToneFrequencyHz = 440.0;
    private const double ToneAmplitude = 0.3;
    private const double NoiseAmplitude = 0.1;

    private SpectralSubtractor _subtractor = null!;
    private float[] _signal = Array.Empty<float>();
    private double[] _noiseProfile = Array.Empty<double>();

    /// <summary>STFT frame size in samples. Must be a power of two.</summary>
    [Params(512, 2048)]
    public int FrameSize { get; set; }

    /// <summary>Length of the synthetic input in seconds.</summary>
    [Params(1, 10)]
    public int DurationSeconds { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _subtractor = new SpectralSubtractor(FrameSize, FrameSize / 4);

        int total = SampleRate * DurationSeconds;
        int noiseHead = (int)(SampleRate * NoiseHeadSeconds);
        var random = new Random(Seed);

        _signal = new float[total];
        for (int i = 0; i < total; i++)
        {
            double noise = (random.NextDouble() * 2 - 1) * NoiseAmplitude;
            double tone = i < noiseHead
                ? 0.0
                : ToneAmplitude * Math.Sin(2 * Math.PI * ToneFrequencyHz * i / SampleRate);
            _signal[i] = (float)(tone + noise);
        }

        _noiseProfile = _subtractor.EstimateNoiseProfile(_signal.AsSpan(0, noiseHead));
    }

    [Benchmark(Description = "Spectral subtraction Process")]
    public float[] Process()
    {
        _subtractor.ResetSmoothing();
        return _subtractor.Process(_signal, _noiseProfile);
    }
}
