using System;
using Xunit;

namespace SpectralDenoise.Tests;

/// <summary>
/// Tests for <see cref="NoiseSegmentDetector"/> covering the lowest-energy search, window alignment,
/// fallback paths, and argument validation.
/// </summary>
public class NoiseSegmentDetectorTests
{
    // 100 Hz keeps the arithmetic in samples: a 0.2 s window is 20 samples, and hop 10 gives 2 blocks per window.
    private const int SampleRate = 100;
    private const int Hop = 10;
    private const double WindowSeconds = 0.2;
    private const int WindowSamples = 20;
    private const float LoudLevel = 1f;
    private const float QuietLevel = 0.01f;

    private static float[] Loud(int length)
    {
        var samples = new float[length];
        Array.Fill(samples, LoudLevel);
        return samples;
    }

    private static float[] WithQuiet(int length, int quietStart, int quietLength)
    {
        float[] samples = Loud(length);
        Array.Fill(samples, QuietLevel, quietStart, quietLength);
        return samples;
    }

    /// <summary>
    /// Tests that the quiet stretch in the middle of a loud signal is found at its block-aligned start.
    /// </summary>
    [Fact]
    public void Detect_QuietStretchInMiddle_ReturnsItsStart()
    {
        float[] signal = WithQuiet(120, quietStart: 50, quietLength: 20);

        var detector = new NoiseSegmentDetector(Hop);
        NoiseSegment segment = detector.Detect(signal, SampleRate, WindowSeconds);

        Assert.Equal(new NoiseSegment(50, WindowSamples), segment);
    }

    /// <summary>
    /// Tests that a quiet stretch at the very end of a loud signal is found.
    /// </summary>
    [Fact]
    public void Detect_QuietStretchAtEnd_ReturnsItsStart()
    {
        float[] signal = WithQuiet(120, quietStart: 100, quietLength: 20);

        var detector = new NoiseSegmentDetector(Hop);
        NoiseSegment segment = detector.Detect(signal, SampleRate, WindowSeconds);

        Assert.Equal(new NoiseSegment(100, WindowSamples), segment);
    }

    /// <summary>
    /// Tests that a quiet stretch that does not start on a hop boundary still yields a hop-aligned start.
    /// </summary>
    [Fact]
    public void Detect_QuietStretchOffHopBoundary_ReturnsAlignedStart()
    {
        // Quiet run 63..82: the closest aligned windows are 60 (3 loud samples) and 70 (7 loud samples).
        float[] signal = WithQuiet(120, quietStart: 63, quietLength: 20);

        var detector = new NoiseSegmentDetector(Hop);
        NoiseSegment segment = detector.Detect(signal, SampleRate, WindowSeconds);

        Assert.Equal(new NoiseSegment(60, WindowSamples), segment);
        Assert.Equal(0, segment.Start % Hop);
    }

    /// <summary>
    /// Tests that a signal shorter than the window returns the whole signal as the segment.
    /// </summary>
    [Fact]
    public void Detect_SignalShorterThanWindow_ReturnsWholeSignal()
    {
        float[] signal = Loud(15);

        var detector = new NoiseSegmentDetector(Hop);
        NoiseSegment segment = detector.Detect(signal, SampleRate, WindowSeconds);

        Assert.Equal(new NoiseSegment(0, signal.Length), segment);
    }

    /// <summary>
    /// Tests that when the window needs more blocks than the signal provides, the leading segment is returned.
    /// </summary>
    [Fact]
    public void Detect_WindowNeedsMoreBlocksThanSignalHas_ReturnsLeadingSegment()
    {
        // 25 samples hold only two whole hop-10 blocks, but a 25-sample window needs three.
        float[] signal = WithQuiet(25, quietStart: 5, quietLength: 20);

        var detector = new NoiseSegmentDetector(Hop);
        NoiseSegment segment = detector.Detect(signal, SampleRate, 0.25);

        Assert.Equal(new NoiseSegment(0, 25), segment);
    }

    /// <summary>
    /// Tests that a trailing partial block is ignored and the detected segment stays inside the signal.
    /// </summary>
    [Fact]
    public void Detect_LengthNotMultipleOfHop_SegmentStaysInsideSignal()
    {
        float[] signal = WithQuiet(125, quietStart: 100, quietLength: 20);

        var detector = new NoiseSegmentDetector(Hop);
        NoiseSegment segment = detector.Detect(signal, SampleRate, WindowSeconds);

        Assert.Equal(new NoiseSegment(100, WindowSamples), segment);
        Assert.True(segment.Start + segment.Length <= signal.Length);
    }

    /// <summary>
    /// Tests that no returned segment overruns the signal for a range of lengths that are not multiples of hop.
    /// </summary>
    [Theory]
    [InlineData(21)]
    [InlineData(25)]
    [InlineData(31)]
    [InlineData(55)]
    [InlineData(119)]
    [InlineData(125)]
    [InlineData(137)]
    public void Detect_VariousLengths_NeverOverrunsSignal(int length)
    {
        float[] signal = WithQuiet(length, quietStart: length - WindowSamples, quietLength: WindowSamples);

        var detector = new NoiseSegmentDetector(Hop);
        NoiseSegment segment = detector.Detect(signal, SampleRate, WindowSeconds);

        Assert.Equal(WindowSamples, segment.Length);
        Assert.Equal(0, segment.Start % Hop);
        Assert.True(segment.Start >= 0);
        Assert.True(segment.Start + segment.Length <= signal.Length);
    }

    /// <summary>
    /// Tests that equal-energy windows resolve to the earliest one.
    /// </summary>
    [Fact]
    public void Detect_UniformSignal_ReturnsEarliestWindow()
    {
        // 0.5 is exactly representable and its squares sum exactly, so every window has identical energy.
        var signal = new float[120];
        Array.Fill(signal, 0.5f);

        var detector = new NoiseSegmentDetector(Hop);
        NoiseSegment segment = detector.Detect(signal, SampleRate, WindowSeconds);

        Assert.Equal(new NoiseSegment(0, WindowSamples), segment);
    }

    /// <summary>
    /// Tests that the constructor rejects a non-positive hop.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_NonPositiveHop_ThrowsArgumentOutOfRangeException(int hop)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NoiseSegmentDetector(hop));
    }

    /// <summary>
    /// Tests that Leading returns the requested duration in samples, rounded to the nearest sample.
    /// </summary>
    [Fact]
    public void Leading_RequestedDuration_ReturnsRoundedLeadingSegment()
    {
        // 100 Hz * 0.126 s = 12.6 samples, which rounds to 13.
        float[] signal = Loud(120);

        NoiseSegment segment = NoiseSegmentDetector.Leading(signal, SampleRate, 0.126);

        Assert.Equal(new NoiseSegment(0, 13), segment);
    }

    /// <summary>
    /// Tests that Leading clamps the segment to the signal length when the duration is longer than the signal.
    /// </summary>
    [Fact]
    public void Leading_DurationLongerThanSignal_ClampsToSignalLength()
    {
        float[] signal = Loud(3000);

        NoiseSegment segment = NoiseSegmentDetector.Leading(signal, 16000, 1.0);

        Assert.Equal(new NoiseSegment(0, 3000), segment);
    }

    /// <summary>
    /// Tests that Leading returns a segment of the expected length within a longer signal.
    /// </summary>
    [Fact]
    public void Leading_ShorterDurationThanSignal_ReturnsExpectedLength()
    {
        float[] signal = Loud(20000);

        NoiseSegment segment = NoiseSegmentDetector.Leading(signal, 16000, 0.5);

        Assert.Equal(new NoiseSegment(0, 8000), segment);
    }

    /// <summary>
    /// Tests that Leading and Detect reject invalid sample rates and durations.
    /// </summary>
    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(-16000, 1.0)]
    [InlineData(16000, 0.0)]
    [InlineData(16000, -1.0)]
    [InlineData(16000, double.NaN)]
    [InlineData(16000, double.PositiveInfinity)]
    public void Leading_InvalidArguments_ThrowsArgumentOutOfRangeException(int sampleRate, double seconds)
    {
        float[] signal = Loud(100);

        Assert.Throws<ArgumentOutOfRangeException>(() => NoiseSegmentDetector.Leading(signal, sampleRate, seconds));
    }

    /// <summary>
    /// Tests that Detect rejects invalid sample rates and durations.
    /// </summary>
    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(-16000, 1.0)]
    [InlineData(16000, 0.0)]
    [InlineData(16000, -1.0)]
    [InlineData(16000, double.NaN)]
    [InlineData(16000, double.PositiveInfinity)]
    public void Detect_InvalidArguments_ThrowsArgumentOutOfRangeException(int sampleRate, double seconds)
    {
        float[] signal = Loud(100);
        var detector = new NoiseSegmentDetector(Hop);

        Assert.Throws<ArgumentOutOfRangeException>(() => detector.Detect(signal, sampleRate, seconds));
    }

    /// <summary>
    /// Tests that Leading rejects an empty signal.
    /// </summary>
    [Fact]
    public void Leading_EmptySignal_ThrowsArgumentException()
    {
        float[] signal = Array.Empty<float>();

        Assert.Throws<ArgumentException>(() => NoiseSegmentDetector.Leading(signal, SampleRate, WindowSeconds));
    }

    /// <summary>
    /// Tests that Detect rejects an empty signal.
    /// </summary>
    [Fact]
    public void Detect_EmptySignal_ThrowsArgumentException()
    {
        float[] signal = Array.Empty<float>();
        var detector = new NoiseSegmentDetector(Hop);

        Assert.Throws<ArgumentException>(() => detector.Detect(signal, SampleRate, WindowSeconds));
    }
}
