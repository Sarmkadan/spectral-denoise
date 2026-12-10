using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using SpectralDenoise;
using Xunit;

namespace SpectralDenoise.Tests
{
    /// <summary>
    /// Test class for the SpectralSubtractor noise reduction algorithm.
    /// Verifies constructor behavior, property defaults, noise profile estimation,
    /// and audio processing under various conditions.
    /// </summary>
    public class SpectralSubtractorTests : ISpectralSubtractorTests
    {
        private const int SampleRate = 44100;
        private const int FrameSize = 1024;
        private const int Hop = 256;

        // Use periodic window for COLA compatibility
        private static readonly double[] Window = WindowFunctions.HannPeriodic(FrameSize);

        private static float[] GenerateSine(int length, double frequency = 1000.0)
        {
            var signal = new float[length];
            for (int i = 0; i < length; i++)
                signal[i] = (float)Math.Sin(2 * Math.PI * frequency * i / SampleRate);
            return signal;
        }

        private static float[] GenerateWhiteNoise(int length, int seed = 0)
        {
            var rnd = new Random(seed);
            var signal = new float[length];
            for (int i = 0; i < length; i++)
                signal[i] = (float)(rnd.NextDouble() * 2 - 1);
            return signal;
        }

        private static double Rms(double[] values) =>
            Math.Sqrt(values.Select(v => v * v).Average());

        private static double Rms(float[] values) =>
            Math.Sqrt(values.Select(v => (double)v * v).Average());

        /// <summary>
        /// Verifies that constructing a SpectralSubtractor with a non-power-of-two frame size throws an ArgumentException.
        /// </summary>
        [Fact]
        public void Constructor_NonPowerOfTwo_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => new SpectralSubtractor(frameSize: 1000, hop: Hop));
        }

        /// <summary>
        /// Verifies that the default property values of a newly constructed SpectralSubtractor match the expected constants.
        /// </summary>
        [Fact]
        public void DefaultPropertyValues_AreAsExpected()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            Assert.Equal(2.0, sub.Alpha);
            Assert.Equal(0.02, sub.Beta);
            Assert.Equal(1.0, sub.OverSubtractionFactor);
            Assert.Equal(0.02, sub.SpectralFloor);
            Assert.Equal(DenoiseMode.SpectralSubtraction, sub.Mode);
            Assert.Equal(0.0, sub.AttackMs);
            Assert.Equal(0.0, sub.ReleaseMs);
        }

        /// <summary>
        /// Verifies that calling ResetSmoothing on a SpectralSubtractor instance does not throw any exceptions.
        /// </summary>
        [Fact]
        public void ResetSmoothing_DoesNotThrow()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            sub.ResetSmoothing(); // should simply clear internal state without exception
        }

        /// <summary>
        /// Verifies that EstimateNoiseProfile throws an InvalidOperationException when the input signal is shorter than one frame.
        /// </summary>
        [Fact]
        public void EstimateNoiseProfile_InsufficientLength_ThrowsInvalidOperationException()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            var shortSignal = new float[FrameSize / 2]; // shorter than one frame
            Assert.Throws<InvalidOperationException>(() => sub.EstimateNoiseProfile(shortSignal));
        }

        /// <summary>
        /// Verifies that EstimateNoiseProfile returns positive values for all frequency bins when given white noise input.
        /// </summary>
        [Fact]
        public void EstimateNoiseProfile_WhiteNoise_ReturnsPositiveValues()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            var noise = GenerateWhiteNoise(FrameSize * 5, seed: 42);
            var profile = sub.EstimateNoiseProfile(noise);
            Assert.All(profile, v => Assert.True(v > 0));
        }

        /// <summary>
        /// Verifies that EstimateNoiseProfile returns zeros for all frequency bins when given a silent input signal.
        /// </summary>
        [Fact]
        public void EstimateNoiseProfile_Silence_ReturnsAllZeros()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            var silence = new float[FrameSize * 5];
            var profile = sub.EstimateNoiseProfile(silence);
            Assert.All(profile, v => Assert.Equal(0.0, v, 12));
        }

        /// <summary>
        /// Verifies that Process throws an ArgumentException when the noise profile length does not match the expected FFT size.
        /// </summary>
        [Fact]
        public void Process_MismatchedNoiseProfile_ThrowsArgumentException()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            var signal = GenerateSine(FrameSize * 3);
            var wrongProfile = new double[10]; // wrong length
            Assert.Throws<ArgumentException>(() => sub.Process(signal, wrongProfile));
        }

        /// <summary>
        /// Verifies that Process returns an empty array when the input signal is empty.
        /// </summary>
        [Fact]
        public void Process_EmptySignal_ReturnsEmptyArray()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            var empty = Array.Empty<float>();
            var profile = new double[FrameSize / 2 + 1]; // zero noise profile
            var output = sub.Process(empty, profile);
            Assert.Empty(output);
        }

        /// <summary>
        /// Verifies that Process with OverSubtractionFactor set to zero and a zero noise profile leaves the signal unchanged (within numerical tolerance).
        /// </summary>
        [Fact]
        public void Process_OverSubtractionFactorZero_NoAttenuation()
        {
            // With OverSubtractionFactor = 0 and a zero noise profile,
            // the algorithm should leave the signal unchanged (within numerical tolerance).
            var sub = new SpectralSubtractor(FrameSize, Hop)
            {
                OverSubtractionFactor = 0.0
            };
            var signal = GenerateSine(FrameSize * 4);
            var zeroNoise = new double[FrameSize / 2 + 1]; // all zeros

            var output = sub.Process(signal, zeroNoise);

            // RMS of input and output should be almost identical
            double inputRms = Rms(signal);
            double outputRms = Rms(output);
            Assert.InRange(Math.Abs(outputRms - inputRms), 0, 1e-3);
        }

        /// <summary>
        /// Verifies that Process in Wiener mode reduces the overall RMS of a signal containing sine wave and additive white noise.
        /// </summary>
        [Fact]
        public void Process_WienerMode_ReducesNoise()
        {
            // Create a signal that is a sine plus white noise.
            var sub = new SpectralSubtractor(FrameSize, Hop)
            {
                Mode = DenoiseMode.Wiener,
                OverSubtractionFactor = 1.0,
                SpectralFloor = 0.0
            };
            var clean = GenerateSine(FrameSize * 4);
            var noise = GenerateWhiteNoise(FrameSize * 4, seed: 123);
            var mixed = clean.Zip(noise, (c, n) => c + n).ToArray();

            // Estimate noise profile from pure noise segment
            var noiseProfile = sub.EstimateNoiseProfile(noise);

            var output = sub.Process(mixed, noiseProfile);

            double inputRms = Rms(mixed);
            double outputRms = Rms(output);
            // Wiener filter should reduce RMS compared to the noisy input
            Assert.True(outputRms < inputRms);
        }

        /// <summary>
        /// Verifies that the default spectral floor (0.02) is inside [0, 1] and passes validation.
        /// </summary>
        [Fact]
        public void SpectralFloor_Default_IsValidAndPassesValidation()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);

            Assert.Equal(0.02, sub.SpectralFloor);
            Assert.True(sub.IsValid());
        }

        /// <summary>
        /// Verifies that SpectralFloor accepts the inclusive boundaries 0 and 1 and values just inside them.
        /// </summary>
        [Theory]
        [InlineData(0.0)]
        [InlineData(double.Epsilon)]
        [InlineData(0.5)]
        [InlineData(0.9999999999999999)] // Largest double below 1
        [InlineData(1.0)]
        public void SpectralFloor_ValueInsideRange_IsAccepted(double floor)
        {
            var sub = new SpectralSubtractor(FrameSize, Hop) { SpectralFloor = floor };

            Assert.Equal(floor, sub.SpectralFloor);
        }

        /// <summary>
        /// Verifies that SpectralFloor accepts the boundaries 0 and 1 in Wiener mode, where the floor still applies.
        /// </summary>
        [Theory]
        [InlineData(0.0)]
        [InlineData(1.0)]
        public void SpectralFloor_WienerModeBoundary_IsAccepted(double floor)
        {
            var sub = new SpectralSubtractor(FrameSize, Hop) { Mode = DenoiseMode.Wiener, SpectralFloor = floor };

            Assert.Equal(floor, sub.SpectralFloor);
        }

        /// <summary>
        /// Verifies that SpectralFloor rejects values just outside [0, 1], values further outside, and non-finite values,
        /// and that the exception names the property and the valid range.
        /// </summary>
        [Theory]
        [InlineData(-double.Epsilon)]
        [InlineData(-1e-12)]
        [InlineData(-0.1)]
        [InlineData(1.0000000000000002)] // Smallest double above 1
        [InlineData(1.1)]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(double.NegativeInfinity)]
        public void SpectralFloor_ValueOutsideRange_ThrowsNamingPropertyAndRange(double floor)
        {
            var ex = Assert.Throws<ArgumentOutOfRangeException>(
                () => new SpectralSubtractor(FrameSize, Hop) { SpectralFloor = floor });

            Assert.Equal("SpectralFloor", ex.ParamName);
            Assert.Contains("SpectralFloor", ex.Message);
            Assert.Contains("[0, 1]", ex.Message);
        }

        /// <summary>
        /// Verifies that SpectralFloor values outside [0, 1] are rejected in Wiener mode too.
        /// </summary>
        [Theory]
        [InlineData(-0.01)]
        [InlineData(1.01)]
        public void SpectralFloor_WienerModeOutOfRange_Throws(double floor)
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new SpectralSubtractor(FrameSize, Hop) { Mode = DenoiseMode.Wiener, SpectralFloor = floor });
        }

        /// <summary>
        /// Verifies that a rejected assignment after construction leaves the previously valid spectral floor unchanged.
        /// </summary>
        [Fact]
        public void SpectralFloor_InvalidAssignmentAfterConstruction_KeepsPreviousValue()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop) { SpectralFloor = 0.5 };

            Assert.Throws<ArgumentOutOfRangeException>(() => sub.SpectralFloor = 2.0);

            Assert.Equal(0.5, sub.SpectralFloor);
        }

        /// <summary>
        /// Verifies that Process does not re-validate SpectralFloor per frame. An out-of-range value written straight to the
        /// backing field (bypassing the setter) must be consumed across many frames without throwing; validation only runs on assignment.
        /// </summary>
        [Fact]
        public void Process_DoesNotRevalidateSpectralFloorPerFrame()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            var field = typeof(SpectralSubtractor).GetField("_spectralFloor", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(field);
            field!.SetValue(sub, 1.5);

            var noiseProfile = new double[FrameSize / 2 + 1];
            Array.Fill(noiseProfile, 0.01);
            var signal = GenerateSine(FrameSize * 16);

            var output = sub.Process(signal, noiseProfile);

            Assert.Equal(signal.Length, output.Length);
        }

        /// <summary>
        /// Synchronous progress sink that cancels the supplied source after the first report.
        /// (<see cref="Progress{T}"/> posts callbacks asynchronously, which would make the cancel point nondeterministic.)
        /// </summary>
        private sealed class CancelAfterFirstReport : IProgress<double>
        {
            private readonly CancellationTokenSource _cts;

            public int Reports { get; private set; }

            public CancelAfterFirstReport(CancellationTokenSource cts) => _cts = cts;

            public void Report(double value)
            {
                Reports++;
                _cts.Cancel();
            }
        }

        /// <summary>
        /// Verifies that Process observes cancellation between frames: the token is canceled from the progress callback
        /// after the first frame, so the next frame boundary must throw OperationCanceledException.
        /// </summary>
        [Fact]
        public void Process_CanceledMidProcessing_ThrowsOperationCanceledException()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            var noiseProfile = new double[FrameSize / 2 + 1];
            Array.Fill(noiseProfile, 0.01);
            var signal = GenerateSine(FrameSize * 16);

            using var cts = new CancellationTokenSource();
            var progress = new CancelAfterFirstReport(cts);

            Assert.Throws<OperationCanceledException>(() =>
                sub.Process(signal.AsSpan(), noiseProfile, progress, cts.Token));

            // Exactly one frame completed before the cancellation was observed at the next frame boundary.
            Assert.Equal(1, progress.Reports);
        }

        /// <summary>
        /// Verifies that an already-canceled token is observed before any frame is processed, so no output is produced.
        /// </summary>
        [Fact]
        public void Process_PreCanceledToken_ThrowsBeforeProcessingAnyFrame()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            var noiseProfile = new double[FrameSize / 2 + 1];
            Array.Fill(noiseProfile, 0.01);
            var signal = GenerateSine(FrameSize * 4);
            var progress = new CancelAfterFirstReport(new CancellationTokenSource());

            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.Throws<OperationCanceledException>(() =>
                sub.Process(signal.AsSpan(), noiseProfile, progress, cts.Token));
            Assert.Equal(0, progress.Reports);
        }

        /// <summary>
        /// Verifies that a canceled Process call leaves no trace on the instance: with gain smoothing enabled, a
        /// subsequent run on the same instance matches a run on a fresh instance, and the stored noise profile is
        /// not updated by the canceled call.
        /// </summary>
        [Fact]
        public void Process_CanceledRun_RollsBackSmoothingStateAndNoiseProfile()
        {
            var noiseProfile = new double[FrameSize / 2 + 1];
            Array.Fill(noiseProfile, 0.01);
            var signal = GenerateSine(FrameSize * 16);

            var canceled = new SpectralSubtractor(FrameSize, Hop) { AttackMs = 20, ReleaseMs = 80 };
            using (var cts = new CancellationTokenSource())
            {
                Assert.Throws<OperationCanceledException>(() =>
                    canceled.Process(signal.AsSpan(), noiseProfile, new CancelAfterFirstReport(cts), cts.Token));
            }

            var fresh = new SpectralSubtractor(FrameSize, Hop) { AttackMs = 20, ReleaseMs = 80 };

            float[] afterCancel = canceled.Process(signal, noiseProfile);
            float[] expected = fresh.Process(signal, noiseProfile);

            Assert.Equal(expected, afterCancel);
        }

        /// <summary>
        /// Verifies that the cancellation token parameter is optional: calling Process without it completes normally.
        /// </summary>
        [Fact]
        public void Process_NoTokenArgument_CompletesNormally()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            var noiseProfile = new double[FrameSize / 2 + 1];
            Array.Fill(noiseProfile, 0.01);
            var signal = GenerateSine(FrameSize * 4);

            float[] output = sub.Process(signal.AsSpan(), noiseProfile, progress: null);

            Assert.Equal(signal.Length, output.Length);
        }

        /// <summary>
        /// Verifies that ProcessBlock checks the token before transforming a frame, so a token that is already
        /// canceled causes OperationCanceledException once enough input has arrived to form a frame.
        /// </summary>
        [Fact]
        public void ProcessBlock_CanceledToken_ThrowsOperationCanceledException()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop);
            var noiseProfile = new double[FrameSize / 2 + 1];
            Array.Fill(noiseProfile, 0.01);
            var state = sub.CreateStreamingState();
            var input = GenerateSine(FrameSize * 4);
            var output = new float[input.Length];

            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.Throws<OperationCanceledException>(() =>
                sub.ProcessBlock(input.AsSpan(), state, output.AsSpan(), 0, noiseProfile, null, cts.Token));
        }

        /// <summary>
        /// Feeds the input through ProcessBlock in pseudo-random block sizes (1, 100 or 777 samples) and returns
        /// every sample emitted. Output length is floor(input.Length / Hop) * Hop.
        /// </summary>
        private static float[] StreamInRandomBlocks(SpectralSubtractor sub, float[] input, double[] noiseProfile, int seed)
        {
            var state = sub.CreateStreamingState();
            var output = new float[input.Length];
            var rnd = new Random(seed);
            int[] blockSizes = { 1, 100, 777 };
            int pos = 0;
            int written = 0;
            while (pos < input.Length)
            {
                int len = Math.Min(blockSizes[rnd.Next(blockSizes.Length)], input.Length - pos);
                written += sub.ProcessBlock(input.AsSpan(pos, len), state, output.AsSpan(), written, noiseProfile);
                pos += len;
            }

            Array.Resize(ref output, written);
            return output;
        }

        /// <summary>
        /// Verifies that streaming a signal in random block sizes with an all-zero noise profile and SpectralFloor = 1
        /// reconstructs the input delayed by FrameSize - Hop samples, and that the leading zero-padded outputs are silent.
        /// </summary>
        [Fact]
        public void ProcessBlock_RandomBlockSizes_ReconstructsInputDelayedByFrameMinusHop()
        {
            int latency = FrameSize - Hop;
            var sub = new SpectralSubtractor(FrameSize, Hop) { SpectralFloor = 1.0 };
            var noiseProfile = new double[FrameSize / 2 + 1];
            var input = GenerateWhiteNoise(FrameSize * 8 + 123, seed: 7);

            float[] streamed = StreamInRandomBlocks(sub, input, noiseProfile, seed: 11);

            Assert.Equal(input.Length / Hop * Hop, streamed.Length);
            for (int m = 0; m < latency; m++)
                Assert.InRange(streamed[m], -1e-4f, 1e-4f);
            for (int m = latency; m < streamed.Length; m++)
            {
                double diff = streamed[m] - input[m - latency];
                Assert.True(Math.Abs(diff) <= 1e-4, $"Sample {m}: streamed {streamed[m]} vs input {input[m - latency]}");
            }
        }

        /// <summary>
        /// Verifies that streaming output matches Process() on the interior region (where every sample has full
        /// overlap in both paths), after accounting for the FrameSize - Hop streaming delay.
        /// </summary>
        [Fact]
        public void ProcessBlock_RandomBlockSizes_MatchesProcessOnInterior()
        {
            int latency = FrameSize - Hop;
            var noiseProfile = new double[FrameSize / 2 + 1];
            var input = GenerateWhiteNoise(FrameSize * 8 + 123, seed: 7);

            var batch = new SpectralSubtractor(FrameSize, Hop) { SpectralFloor = 1.0 };
            float[] expected = batch.Process(input.AsSpan(), noiseProfile, sampleRate: SampleRate);

            var streamingSub = new SpectralSubtractor(FrameSize, Hop) { SpectralFloor = 1.0 };
            float[] streamed = StreamInRandomBlocks(streamingSub, input, noiseProfile, seed: 11);

            for (int n = FrameSize; n < input.Length - FrameSize; n++)
            {
                double diff = streamed[n + latency] - expected[n];
                Assert.True(Math.Abs(diff) <= 1e-4, $"Sample {n}: streamed {streamed[n + latency]} vs process {expected[n]}");
            }
        }

        /// <summary>
        /// Verifies that leading digital silence with gain smoothing enabled yields finite output everywhere and a
        /// non-silent tone region, i.e. zero-magnitude bins do not poison the per-bin smoothing state.
        /// </summary>
        [Fact]
        public void Process_LeadingSilenceWithSmoothing_OutputIsFiniteAndToneIsKept()
        {
            int silenceLength = SampleRate / 2;
            int toneLength = SampleRate * 2;
            var signal = new float[silenceLength + toneLength];
            Array.Copy(GenerateSine(toneLength), 0, signal, silenceLength, toneLength);

            var sub = new SpectralSubtractor(FrameSize, Hop) { AttackMs = 10, ReleaseMs = 10 };
            var noiseProfile = sub.EstimateNoiseProfile(signal.AsSpan(0, silenceLength));

            float[] output = sub.Process(signal, noiseProfile);

            Assert.All(output, v => Assert.True(float.IsFinite(v)));
            double toneRms = Rms(output[(silenceLength + SampleRate)..]);
            Assert.True(toneRms > 0.1, $"Tone region RMS was {toneRms}.");
        }

        /// <summary>
        /// Verifies that Wiener mode with an all-zero noise profile returns finite samples equal to the input,
        /// since every bin has nothing to remove and gets gain 1.
        /// </summary>
        [Fact]
        public void Process_WienerZeroNoiseProfile_ReturnsInputUnchanged()
        {
            var sub = new SpectralSubtractor(FrameSize, Hop) { Mode = DenoiseMode.Wiener };
            var signal = GenerateSine(FrameSize * 8);
            var noise = GenerateWhiteNoise(signal.Length, seed: 7);
            for (int i = 0; i < signal.Length; i++)
                signal[i] += 0.1f * noise[i];
            var noiseProfile = new double[FrameSize / 2 + 1];

            float[] output = sub.Process(signal, noiseProfile);

            Assert.Equal(signal.Length, output.Length);
            double maxError = 0.0;
            for (int i = 0; i < output.Length; i++)
            {
                Assert.True(float.IsFinite(output[i]), $"Sample {i} is not finite.");
                maxError = Math.Max(maxError, Math.Abs(output[i] - signal[i]));
            }
            Assert.True(maxError < 1e-4, $"Max deviation from input was {maxError}.");
        }

        /// <summary>
        /// Verifies that ReleaseMs is honoured in real time at any sample rate: after a noise-to-silence step,
        /// a bin's gain has covered about 63% of the distance to its target (1 - 1/e) after 100 ms of frames.
        /// </summary>
        [Theory]
        [InlineData(16_000)]
        [InlineData(48_000)]
        public void Process_ReleaseAfterNoiseToSilence_Reaches63PercentAt100Ms(int sampleRate)
        {
            const int bin = 64;
            const double releaseMs = 100.0;
            var sub = new SpectralSubtractor(FrameSize, Hop) { AttackMs = 0, ReleaseMs = releaseMs };
            var noiseProfile = new double[FrameSize / 2 + 1];
            var gainsField = typeof(SpectralSubtractor).GetField("_prevGain", BindingFlags.NonPublic | BindingFlags.Instance);

            // Tone centred on bin 64 keeps that bin's target gain at 1 while the "noise" is present.
            var tone = new float[sampleRate / 4];
            double toneHz = bin * (double)sampleRate / FrameSize;
            for (int i = 0; i < tone.Length; i++)
                tone[i] = (float)Math.Sin(2 * Math.PI * toneHz * i / sampleRate);
            sub.Process(tone, noiseProfile, null, default, sampleRate);
            double gainBefore = ((double[])gainsField!.GetValue(sub)!)[bin];
            Assert.True(gainBefore > 0.99, $"Gain before the step was {gainBefore}; expected ~1.");

            // Silence: every frame is all zeros, so the target gain is 0 and only release smoothing acts.
            // Process pads (FrameSize - Hop) on each side, so n frames need L = Hop * (n - 3) samples.
            int frames = (int)Math.Round(releaseMs / 1000.0 * sampleRate / Hop);
            var silence = new float[Hop * (frames - 3)];
            sub.Process(silence, noiseProfile, null, default, sampleRate);

            double gainAfter = ((double[])gainsField.GetValue(sub)!)[bin];
            double reached = 1.0 - gainAfter / gainBefore;
            Assert.InRange(reached, 0.60, 0.66);
        }
    }
}
