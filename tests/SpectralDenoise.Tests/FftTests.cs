using Xunit;
using SpectralDenoise;
using System.Numerics;
using System.Collections.Generic;
using System.Reflection;

namespace SpectralDenoise.Tests
{
    /// <summary>
    /// Unit tests for the Fast Fourier Transform (FFT) functionality in the SpectralDenoise library.
    /// Tests verify the correctness of forward and inverse FFT operations, including edge cases
    /// and specific frequency bin behaviors.
    /// </summary>
    public class FftTests : IFftTests
    {
        /// <summary>
        /// Tests that a real sine wave at an exact frequency bin produces a peak at that bin in the FFT output.
        /// Creates a sine wave with frequency matching a specific FFT bin, computes the FFT, and verifies
        /// that the magnitude at the expected bin is significantly larger than the theoretical minimum.
        /// </summary>
        [Fact]
        public void Fft_RealSineAtExactBin_GivesPeakAtThatBin()
        {
            // Create a sine wave at exactly one bin frequency
            // For a signal of length N, a sine at frequency k has period N/k samples
            int length = 1024;
            int bin = 5; // 5th bin
            double frequency = (double)bin / length;

            // Generate sine wave at exact bin frequency
            Complex[] signal = new Complex[length];
            for (int i = 0; i < length; i++)
            {
                signal[i] = new Complex(Math.Sin(2 * Math.PI * bin * i / length), 0);
            }

            // Compute FFT
            Fft.Forward(signal);

            // The peak should be at the bin frequency
            // Due to FFT symmetry, we check both positive and negative frequencies
            int peakBin = bin;
            double magnitude = signal[peakBin].Magnitude;
            Assert.True(magnitude > 0.9 * length / 2.0, $"Expected peak at bin {peakBin} with magnitude > {0.9 * length / 2.0}, got {magnitude}");
        }

        /// <summary>
        /// Tests that a zero signal produces a zero spectrum after FFT transformation.
        /// Verifies that the FFT of a signal containing only zeros results in all frequency components
        /// having magnitudes close to zero, confirming proper handling of edge cases.
        /// </summary>
        [Fact]
        public void Fft_ZeroSignal_ReturnsAllZeros()
        {
            // Zero signal should produce zero spectrum
            int length = 64;
            Complex[] signal = new Complex[length];

            Fft.Forward(signal);

            foreach (var value in signal)
            {
                Assert.Equal(0.0, value.Magnitude, 10);
            }
        }

        /// <summary>
        /// Tests that applying forward FFT followed by inverse FFT returns the original signal.
        /// Verifies the invertibility property of the FFT algorithm by generating a random signal,
        /// applying FFT, then inverse FFT, and checking that the reconstructed signal matches
        /// the original within a small tolerance.
        /// </summary>
        [Fact]
        public void Fft_ForwardInverse_ReturnsOriginalSignal()
        {
            // Forward then inverse FFT should return original signal
            int length = 128;
            Complex[] original = new Complex[length];
            var random = new Random(42);
            for (int i = 0; i < length; i++)
            {
                original[i] = new Complex(random.NextDouble() * 2 - 1, 0);
            }

            Complex[] workingCopy = new Complex[length];
            Array.Copy(original, workingCopy, length);

            Fft.Forward(workingCopy);
            Fft.Inverse(workingCopy);

            // Check that reconstructed signal matches original
            for (int i = 0; i < length; i++)
            {
                Assert.Equal(original[i].Real, workingCopy[i].Real, 5);
            }
        }

        /// <summary>
        /// Tests that providing a non-power-of-two length throws an ArgumentException.
        /// Verifies that the FFT algorithm properly rejects invalid input sizes that cannot be processed by the radix-2 algorithm.
        /// </summary>
        [Fact]
        public void Fft_NonPowerOfTwoLength_ThrowsArgumentException()
        {
            // Test various non-power-of-two lengths
            int[] nonPowerOfTwoLengths = { 1000, 3, 5, 6, 7, 9, 15, 17, 100, 101 };

            foreach (int length in nonPowerOfTwoLengths)
            {
                Complex[] buffer = new Complex[length];

                var exception = Assert.Throws<InvalidFftSizeException>(() => Fft.Forward(buffer));
                Assert.Contains("power of two", exception.Message, StringComparison.OrdinalIgnoreCase);
                Assert.Contains(length.ToString(), exception.Message);
            }
        }

        /// <summary>
        /// Tests that Inverse rejects a non-power-of-two array with InvalidFftSizeException carrying the rejected size.
        /// </summary>
        [Fact]
        public void Inverse_NonPowerOfTwoArray_ThrowsInvalidFftSizeException()
        {
            var buffer = new Complex[12];

            var exception = Assert.Throws<InvalidFftSizeException>(() => Fft.Inverse(buffer));

            Assert.Equal(12, exception.Size);
            Assert.Equal("buffer", exception.ParamName);
            Assert.IsAssignableFrom<ArgumentException>(exception);
        }

        /// <summary>
        /// Tests that a zero-length span is rejected as an invalid FFT size, since 0 is not a positive power of two.
        /// </summary>
        [Fact]
        public void Forward_EmptySpan_ThrowsInvalidFftSizeException()
        {
            var exception = Assert.Throws<InvalidFftSizeException>(() => Fft.Forward(Span<Complex>.Empty));

            Assert.Equal(0, exception.Size);
        }

        /// <summary>
        /// Tests that a cached bit-reversal table too short for its buffer makes Forward throw an ArgumentException
        /// with a descriptive message, keeping the original IndexOutOfRangeException as the inner exception.
        /// The poisoned cache entry uses a length no other test uses and is removed in finally.
        /// </summary>
        [Fact]
        public void Forward_BufferMismatchWithCachedTables_ThrowsArgumentExceptionWithInnerIndexException()
        {
            const int length = 1 << 18;
            var cacheField = typeof(Fft).GetField("_bitReversalCache", BindingFlags.NonPublic | BindingFlags.Static);
            var lockField = typeof(Fft).GetField("_cacheLock", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(cacheField);
            Assert.NotNull(lockField);

            var cache = (Dictionary<int, int[]>)cacheField!.GetValue(null)!;
            var cacheLock = lockField!.GetValue(null)!;

            lock (cacheLock)
            {
                cache[length] = new int[1]; // too short for a buffer of `length` elements
            }

            try
            {
                var buffer = new Complex[length];

                var exception = Assert.Throws<ArgumentException>(() => Fft.Forward(buffer));

                Assert.IsNotType<InvalidFftSizeException>(exception);
                Assert.Contains("does not match", exception.Message);
                Assert.Contains(length.ToString(), exception.Message);
                Assert.Equal("buffer", exception.ParamName);
                Assert.IsType<IndexOutOfRangeException>(exception.InnerException);
            }
            finally
            {
                lock (cacheLock)
                {
                    cache.Remove(length);
                }
            }
        }

        /// <summary>
        /// Tests that providing a power-of-two length of 1 works correctly.
        /// Verifies edge case handling for the smallest valid FFT size.
        /// </summary>
        [Fact]
        public void Fft_LengthOne_PowerOfTwoWorks()
        {
            // Length 1 is technically a power of two (2^0)
            Complex[] signal = { new Complex(42.0, 0.0) };

            // Should not throw
            Fft.Forward(signal);
            Fft.Inverse(signal);

            // Result should be the same (within floating point tolerance)
            Assert.Equal(42.0, signal[0].Real, 10);
        }

        /// <summary>
        /// Tests that providing a power-of-two length of 2 works correctly.
        /// Verifies the smallest non-trivial power-of-two case.
        /// </summary>
        [Fact]
        public void Fft_LengthTwo_PowerOfTwoWorks()
        {
            Complex[] signal = { new Complex(1.0, 0.0), new Complex(2.0, 0.0) };

            // Should not throw
            Fft.Forward(signal);

            // For length 2, the FFT should swap the values
            Assert.Equal(3.0, signal[0].Real, 10);
            Assert.Equal(-1.0, signal[1].Real, 10);
        }
    }
}
