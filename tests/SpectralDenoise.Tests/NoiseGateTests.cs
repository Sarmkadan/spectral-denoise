using System;
using System.Linq;
using SpectralDenoise;
using Xunit;

namespace SpectralDenoise.Tests
{
    /// <summary>
    /// Tests for the time-domain NoiseGate: gain smoothing, threshold behaviour and sample-rate validation.
    /// </summary>
    public class NoiseGateTests
    {
        private const int SampleRate = 48000;
        private const float OpenAmplitude = 0.5f;
        private const float ClosedAmplitude = 0.001f; // about -60 dBFS, below the default -45 dB threshold

        [Fact]
        public void Process_ConstantSignalAboveThreshold_PassesThroughWithoutAmplification()
        {
            var gate = new NoiseGate(SampleRate);
            var input = Enumerable.Repeat(OpenAmplitude, SampleRate / 10).ToArray();

            var output = gate.Process(input, SampleRate);

            Assert.All(output, sample => Assert.True(Math.Abs(sample) <= OpenAmplitude,
                $"Output {sample} exceeds input amplitude {OpenAmplitude}."));
            Assert.All(output, sample => Assert.Equal(OpenAmplitude, sample, 6));
        }

        [Fact]
        public void Process_BelowThresholdAfterOpen_DecaysWithReleaseTimeConstant()
        {
            const float releaseMs = 100f;
            var gate = new NoiseGate(SampleRate, releaseMs: releaseMs);

            // Open the gate fully, then feed a signal below threshold.
            gate.Process(Enumerable.Repeat(OpenAmplitude, SampleRate / 100).ToArray(), SampleRate);

            int releaseSamples = (int)(releaseMs / 1000f * SampleRate);
            var closing = Enumerable.Repeat(ClosedAmplitude, releaseSamples).ToArray();
            var output = gate.Process(closing, SampleRate);

            // After one time constant the gain should have fallen to exp(-1) of its starting value (1.0).
            float gainAfterRelease = output[^1] / ClosedAmplitude;
            Assert.InRange(gainAfterRelease, 0.36f, 0.38f);

            // The gain must be monotonically non-increasing while closing.
            for (int i = 1; i < output.Length; i++)
            {
                Assert.True(output[i] <= output[i - 1] + 1e-9f, $"Gain rose at sample {i}.");
            }
        }

        [Fact]
        public void Process_SignalWithAnyLevel_GainStaysWithinZeroAndOne()
        {
            var gate = new NoiseGate(SampleRate, attackMs: 0.1f, releaseMs: 1f);
            var input = new float[SampleRate / 10];
            for (int i = 0; i < input.Length; i++)
            {
                // Alternate between loud and quiet blocks to exercise both attack and release.
                input[i] = (i / 480) % 2 == 0 ? OpenAmplitude : ClosedAmplitude;
            }

            var output = gate.Process(input, SampleRate);

            for (int i = 0; i < output.Length; i++)
            {
                float gain = output[i] / input[i];
                Assert.InRange(gain, 0f, 1f + 1e-6f);
            }
        }

        [Fact]
        public void Process_SampleRateDiffersFromConstructor_ThrowsArgumentException()
        {
            var gate = new NoiseGate(SampleRate);
            var input = Enumerable.Repeat(OpenAmplitude, 128).ToArray();

            var ex = Assert.Throws<ArgumentException>(() => gate.Process(input, 44100));

            Assert.Equal("sampleRate", ex.ParamName);
        }
    }
}
