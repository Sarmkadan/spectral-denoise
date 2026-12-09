using SpectralDenoise;
using Xunit;

namespace SpectralDenoise.Tests;

public class AudioPipelineBuilderTests
{
    private const int SampleRate = 44_100;

    [Fact]
    public void Build_DefaultConfiguration_UsesPipelineOptionsDefault()
    {
        NoiseProfile profile = CreateProfile(SampleRate, 1024, 256);
        float[] signal = CreateSignal(8192);

        AudioPipeline pipeline = new AudioPipelineBuilder()
            .WithNoiseProfile(profile)
            .Build();

        Assert.Equal(PipelineOptions.Default, pipeline.Options);
        Assert.Single(pipeline.Processors);

        float[] expected = new SpectralSubtractor(1024, 256)
        {
            OverSubtractionFactor = 2.0,
            SpectralFloor = 0.02,
        }.Process(signal, profile.Magnitudes);

        Assert.Equal(expected, pipeline.Process(signal, SampleRate));
    }

    [Fact]
    public void Build_ChainedConfiguration_AppliesAllSettings()
    {
        NoiseProfile profile = CreateProfile(16_000, 512, 128);
        float[] signal = CreateSignal(4096, 16_000);

        AudioPipeline pipeline = new AudioPipelineBuilder()
            .WithSampleRate(16_000)
            .WithFrameSize(512)
            .WithHopSize(128)
            .WithSpectralSubtraction(1.5, 0.1)
            .WithWienerFilter(0.05)
            .WithNoiseProfile(profile)
            .Build();

        Assert.Equal(new PipelineOptions(16_000, 512, 128, 1.5, 0.05), pipeline.Options);

        // Wiener was selected last, so the stage must match a Wiener subtractor with the chained settings.
        float[] expected = new SpectralSubtractor(512, 128)
        {
            Mode = DenoiseMode.Wiener,
            OverSubtractionFactor = 1.5,
            SpectralFloor = 0.05,
        }.Process(signal, profile.Magnitudes);

        Assert.Equal(expected, pipeline.Process(signal, 16_000));
    }

    [Fact]
    public void Build_WithSpectralSubtractionAfterWiener_SelectsSubtractionMode()
    {
        NoiseProfile profile = CreateProfile(SampleRate, 1024, 256);
        float[] signal = CreateSignal(8192);

        AudioPipeline pipeline = new AudioPipelineBuilder()
            .WithWienerFilter()
            .WithSpectralSubtraction(3.0, 0.02)
            .WithNoiseProfile(profile)
            .Build();

        float[] expected = new SpectralSubtractor(1024, 256)
        {
            Mode = DenoiseMode.SpectralSubtraction,
            OverSubtractionFactor = 3.0,
            SpectralFloor = 0.02,
        }.Process(signal, profile.Magnitudes);

        Assert.Equal(expected, pipeline.Process(signal, SampleRate));
    }

    [Fact]
    public void Build_WithoutNoiseProfile_ThrowsInvalidPipelineOptionsException()
    {
        var exception = Assert.Throws<InvalidPipelineOptionsException>(() => new AudioPipelineBuilder().Build());

        Assert.Single(exception.Errors);
        Assert.Contains("noise profile", exception.Errors[0]);
    }

    [Fact]
    public void Build_WithNonPowerOfTwoFrameSize_ThrowsInvalidPipelineOptionsException()
    {
        var exception = Assert.Throws<InvalidPipelineOptionsException>(() => new AudioPipelineBuilder()
            .WithFrameSize(1000)
            .WithNoiseProfile(CreateProfile(SampleRate, 1024, 256))
            .Build());

        Assert.Contains(exception.Errors, error => error.Contains("power of two"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-256)]
    [InlineData(2048)]
    public void Build_WithHopOutsideFrame_ThrowsInvalidPipelineOptionsException(int hop)
    {
        var exception = Assert.Throws<InvalidPipelineOptionsException>(() => new AudioPipelineBuilder()
            .WithHopSize(hop)
            .WithNoiseProfile(CreateProfile(SampleRate, 1024, 256))
            .Build());

        Assert.Contains(exception.Errors, error => error.StartsWith("Hop must be greater than zero", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_WithSampleRateNotPositive_ThrowsInvalidPipelineOptionsException()
    {
        var exception = Assert.Throws<InvalidPipelineOptionsException>(() => new AudioPipelineBuilder()
            .WithSampleRate(0)
            .WithNoiseProfile(CreateProfile(SampleRate, 1024, 256))
            .Build());

        Assert.Contains(exception.Errors, error => error.StartsWith("SampleRate must be greater than zero", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_WithOverSubtractionBelowOne_ThrowsInvalidPipelineOptionsException()
    {
        var exception = Assert.Throws<InvalidPipelineOptionsException>(() => new AudioPipelineBuilder()
            .WithSpectralSubtraction(0.5)
            .WithNoiseProfile(CreateProfile(SampleRate, 1024, 256))
            .Build());

        Assert.Contains(exception.Errors, error => error.StartsWith("OverSubtractionFactor must be", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_WithNaNOverSubtraction_ThrowsInvalidPipelineOptionsException()
    {
        var exception = Assert.Throws<InvalidPipelineOptionsException>(() => new AudioPipelineBuilder()
            .WithSpectralSubtraction(double.NaN)
            .WithNoiseProfile(CreateProfile(SampleRate, 1024, 256))
            .Build());

        Assert.Contains(exception.Errors, error => error.StartsWith("OverSubtractionFactor must be", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_WithSpectralFloorOfOne_ThrowsInvalidPipelineOptionsException()
    {
        var exception = Assert.Throws<InvalidPipelineOptionsException>(() => new AudioPipelineBuilder()
            .WithWienerFilter(1.0)
            .WithNoiseProfile(CreateProfile(SampleRate, 1024, 256))
            .Build());

        Assert.Contains(exception.Errors, error => error.StartsWith("SpectralFloor must be in the range", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_WithNoiseProfileSampleRateMismatch_ThrowsInvalidPipelineOptionsException()
    {
        var exception = Assert.Throws<InvalidPipelineOptionsException>(() => new AudioPipelineBuilder()
            .WithNoiseProfile(CreateProfile(22_050, 1024, 256))
            .Build());

        Assert.Contains(exception.Errors, error => error.StartsWith("NoiseProfile sample rate must match", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_WithNoiseProfileFrameSizeMismatch_ThrowsInvalidPipelineOptionsException()
    {
        var exception = Assert.Throws<InvalidPipelineOptionsException>(() => new AudioPipelineBuilder()
            .WithNoiseProfile(CreateProfile(SampleRate, 512, 256))
            .Build());

        Assert.Contains(exception.Errors, error => error.StartsWith("NoiseProfile frame size must match", StringComparison.Ordinal));
        Assert.Contains(exception.Errors, error => error.StartsWith("NoiseProfile must have 513 magnitude bins", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_WithNoiseProfileHopMismatch_ThrowsInvalidPipelineOptionsException()
    {
        var exception = Assert.Throws<InvalidPipelineOptionsException>(() => new AudioPipelineBuilder()
            .WithNoiseProfile(CreateProfile(SampleRate, 1024, 512))
            .Build());

        Assert.Contains(exception.Errors, error => error.StartsWith("NoiseProfile hop must match", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_WithMultipleViolations_ReportsEveryProblem()
    {
        var exception = Assert.Throws<InvalidPipelineOptionsException>(() => new AudioPipelineBuilder()
            .WithFrameSize(1000)
            .WithHopSize(0)
            .Build());

        Assert.Equal(3, exception.Errors.Count);
        Assert.Contains(exception.Errors, error => error.Contains("power of two"));
        Assert.Contains(exception.Errors, error => error.StartsWith("Hop must be greater than zero", StringComparison.Ordinal));
        Assert.Contains(exception.Errors, error => error.Contains("noise profile"));
    }

    [Fact]
    public void WithNoiseProfile_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new AudioPipelineBuilder().WithNoiseProfile(null!));
    }

    [Fact]
    public void Process_WithDifferentSampleRate_ThrowsProcessingException()
    {
        AudioPipeline pipeline = new AudioPipelineBuilder()
            .WithNoiseProfile(CreateProfile(SampleRate, 1024, 256))
            .Build();

        Assert.Throws<ProcessingException>(() => pipeline.Process(CreateSignal(4096), 16_000));
    }

    private static NoiseProfile CreateProfile(int sampleRate, int frameSize, int hop)
    {
        var magnitudes = new double[frameSize / 2 + 1];
        Array.Fill(magnitudes, 0.05);
        return new NoiseProfile(magnitudes, sampleRate, frameSize, hop);
    }

    private static float[] CreateSignal(int length, int sampleRate = SampleRate)
    {
        var signal = new float[length];
        for (int i = 0; i < length; i++)
        {
            signal[i] = (float)(0.3 * Math.Sin(2 * Math.PI * 440 * i / sampleRate));
        }

        return signal;
    }
}
