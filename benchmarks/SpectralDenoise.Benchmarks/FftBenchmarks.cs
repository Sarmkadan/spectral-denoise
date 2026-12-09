using System.Numerics;
using BenchmarkDotNet.Attributes;

namespace SpectralDenoise.Benchmarks;

/// <summary>
/// Measures <see cref="Fft.Forward(Complex[])"/> and <see cref="Fft.Inverse(Complex[])"/> for power-of-two sizes.
/// <para>
/// The transforms are in-place, so every invocation first restores the working buffer from a pre-populated
/// template with <see cref="Array.Copy(Array, Array, int)"/>. <see cref="CopyBaseline"/> measures that restore
/// alone; subtract it from the transform numbers to estimate pure transform cost.
/// </para>
/// <para>
/// <see cref="GlobalSetup"/> populates the template with a deterministic multi-tone signal and runs one forward and
/// one inverse transform so the static bit-reversal and twiddle caches are built before timing starts.
/// </para>
/// </summary>
[MemoryDiagnoser]
public class FftBenchmarks
{
    private const int Seed = 42;

    private Complex[] _template = Array.Empty<Complex>();
    private Complex[] _buffer = Array.Empty<Complex>();

    /// <summary>Transform length. Must be a power of two.</summary>
    [Params(256, 1024, 4096, 16384)]
    public int Size { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _template = new Complex[Size];
        _buffer = new Complex[Size];

        var random = new Random(Seed);
        for (int i = 0; i < Size; i++)
        {
            double t = (double)i / Size;
            double tones = Math.Sin(2 * Math.PI * 50 * t)
                         + 0.5 * Math.Sin(2 * Math.PI * 120 * t)
                         + 0.25 * Math.Sin(2 * Math.PI * 300 * t);
            double hiss = (random.NextDouble() * 2 - 1) * 0.1;
            _template[i] = new Complex(tones + hiss, 0);
        }

        // Warm up the FFT caches (bit-reversal and twiddle tables) outside the measured region.
        Array.Copy(_template, _buffer, Size);
        Fft.Forward(_buffer);
        Fft.Inverse(_buffer);
    }

    [Benchmark(Description = "Copy baseline (restore only)")]
    public void CopyBaseline()
    {
        Array.Copy(_template, _buffer, Size);
    }

    [Benchmark(Description = "Forward FFT")]
    public void Forward()
    {
        Array.Copy(_template, _buffer, Size);
        Fft.Forward(_buffer);
    }

    [Benchmark(Description = "Inverse FFT")]
    public void Inverse()
    {
        Array.Copy(_template, _buffer, Size);
        Fft.Inverse(_buffer);
    }
}
