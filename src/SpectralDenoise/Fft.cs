using System;
using System.Numerics;
using System.Collections.Generic;

namespace SpectralDenoise;

/// <summary>
/// Plain in-place radix-2 Cooley-Tukey FFT with caching of bit-reversal and twiddle factors.
/// Length must be a power of two.
/// </summary>
public static class Fft
{
    private const int MaxLength = 1 << 20; // 2^20

    // Cache for bit-reversal arrays (key: length, value: bit-reversal indices)
    private static readonly Dictionary<int, int[]> _bitReversalCache = new();
    // Cache for twiddle factors (key: length, value: TwiddleFactors containing forward and inverse arrays)
    private static readonly Dictionary<int, TwiddleFactors> _twiddleCache = new();
    private static readonly object _cacheLock = new();

    /// <summary>
    /// Computes the forward FFT (frequency spectrum) in-place.
    /// </summary>
    /// <param name="buffer">Input signal to transform. Must have a power-of-two length.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="buffer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidFftSizeException">Thrown when <paramref name="buffer"/>.Length is not a positive power of two.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="buffer"/>.Length exceeds the maximum length, or the buffer is inconsistent with the internal tables.</exception>
    public static void Forward(Complex[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Transform(buffer.AsSpan(), nameof(buffer), inverse: false);
    }

    /// <summary>
    /// Computes the inverse FFT (time-domain signal) in-place and normalizes by 1/N.
    /// </summary>
    /// <param name="buffer">Frequency-domain signal to transform back to time domain. Must have a power-of-two length.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="buffer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidFftSizeException">Thrown when <paramref name="buffer"/>.Length is not a positive power of two.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="buffer"/>.Length exceeds the maximum length, or the buffer is inconsistent with the internal tables.</exception>
    public static void Inverse(Complex[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Transform(buffer.AsSpan(), nameof(buffer), inverse: true);

        // Normalise
        for (int i = 0; i < buffer.Length; i++)
            buffer[i] /= buffer.Length;
    }

    /// <summary>
    /// Computes the forward FFT (frequency spectrum) in-place using a span.
    /// </summary>
    /// <param name="buffer">Input signal to transform. Must have a power-of-two length.</param>
    /// <exception cref="InvalidFftSizeException">Thrown when <paramref name="buffer"/>.Length is not a positive power of two.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="buffer"/>.Length exceeds the maximum length, or the buffer is inconsistent with the internal tables.</exception>
    public static void Forward(Span<Complex> buffer)
    {
        Transform(buffer, nameof(buffer), inverse: false);
    }

    /// <summary>
    /// Computes the inverse FFT (time-domain signal) in-place using a span.
    /// </summary>
    /// <param name="buffer">Frequency-domain signal to transform back to time domain. Must have a power-of-two length.</param>
    /// <exception cref="InvalidFftSizeException">Thrown when <paramref name="buffer"/>.Length is not a positive power of two.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="buffer"/>.Length exceeds the maximum length, or the buffer is inconsistent with the internal tables.</exception>
    public static void Inverse(Span<Complex> buffer)
    {
        Transform(buffer, nameof(buffer), inverse: true);
    }

    /// <summary>
    /// Validates the length, then runs the radix-2 transform. Any <see cref="IndexOutOfRangeException"/> raised
    /// while indexing the buffer or its cached tables is rethrown as an <see cref="ArgumentException"/>.
    /// </summary>
    private static void Transform(Span<Complex> buffer, string paramName, bool inverse)
    {
        int n = buffer.Length;
        if (n < 1 || (n & (n - 1)) != 0)
            throw new InvalidFftSizeException(n, paramName);
        if (n > MaxLength)
            throw new ArgumentException($"FFT length exceeds the maximum length of {MaxLength}.", paramName);

        // Length 1 is a trivial case - no transformation needed
        if (n == 1)
            return;

        try
        {
            // Bit-reversal permutation using cached indices
            int[] bitReversal = GetBitReversal(n);
            for (int i = 0; i < n; i++)
            {
                int j = bitReversal[i];
                if (i < j)
                {
                    Complex temp = buffer[i];
                    buffer[i] = buffer[j];
                    buffer[j] = temp;
                }
            }

            // Get cached twiddle factors for this length
            TwiddleFactors twiddle = GetTwiddleFactors(n);
            Complex[] factors = inverse ? twiddle.Inverse : twiddle.Forward;

            // Iterative FFT loops
            for (int len = 2; len <= n; len <<= 1)
            {
                int stride = n / len; // stride into twiddle arrays
                for (int i = 0; i < n; i += len)
                {
                    for (int j = 0; j < len / 2; j++)
                    {
                        Complex u = buffer[i + j];
                        Complex v = buffer[i + j + len / 2] * factors[j * stride];
                        buffer[i + j] = u + v;
                        buffer[i + j + len / 2] = u - v;
                    }
                }
            }
        }
        catch (IndexOutOfRangeException ex)
        {
            throw new ArgumentException(
                $"FFT buffer of length {n} does not match the cached transform tables (index out of range).",
                paramName,
                ex);
        }
    }

    /// <summary>
    /// Computes the smallest power of two greater than or equal to <paramref name="x"/>.
    /// </summary>
    /// <param name="x">Input value.</param>
    /// <returns>The smallest power of two ≥ x.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="x"/> is negative.</exception>
    public static int NextPow2(int x)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);

        int p = 1;
        while (p < x)
            p <<= 1;

        return p;
    }

    /// <summary>
    /// Gets the bit-reversal indices for the given length (power of two), computing and caching if necessary.
    /// </summary>
    private static int[] GetBitReversal(int n)
    {
        if (_bitReversalCache.TryGetValue(n, out var bitReversal))
            return bitReversal;

        lock (_cacheLock)
        {
            if (_bitReversalCache.TryGetValue(n, out bitReversal))
                return bitReversal;

            bitReversal = new int[n];
            int log2n = (int)Math.Log(n, 2);
            for (int i = 0; i < n; i++)
            {
                int rev = 0;
                for (int j = 0; j < log2n; j++)
                    rev = (rev << 1) | ((i >> j) & 1);
                bitReversal[i] = rev;
            }
            _bitReversalCache[n] = bitReversal;
            return bitReversal;
        }
    }

    /// <summary>
    /// Gets the twiddle factors for the given length (power of two), computing and caching if necessary.
    /// </summary>
    private static TwiddleFactors GetTwiddleFactors(int n)
    {
        if (_twiddleCache.TryGetValue(n, out var twiddle))
            return twiddle;

        lock (_cacheLock)
        {
            if (_twiddleCache.TryGetValue(n, out twiddle))
                return twiddle;

            var forward = new Complex[n / 2];
            var inverse = new Complex[n / 2];
            for (int k = 0; k < n / 2; k++)
            {
                double angle = -2 * Math.PI * k / n; // forward angle
                forward[k] = new Complex(Math.Cos(angle), Math.Sin(angle));
                inverse[k] = Complex.Conjugate(forward[k]); // inverse is conjugate
            }
            twiddle = new TwiddleFactors { Forward = forward, Inverse = inverse };
            _twiddleCache[n] = twiddle;
            return twiddle;
        }
    }

    /// <summary>
    /// Helper structure to hold forward and inverse twiddle factor arrays.
    /// </summary>
    private struct TwiddleFactors
    {
        public Complex[] Forward;
        public Complex[] Inverse;
    }
}