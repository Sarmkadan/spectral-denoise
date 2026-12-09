using Microsoft.Extensions.Logging;
using SpectralDenoise;
using Xunit;

namespace SpectralDenoise.Tests;

public class AudioPipelineLoggingTests
{
    private const int SampleRate = 16_000;

    [Fact]
    public void Process_WithLogger_EmitsStartAndFinishAtInformation()
    {
        var logger = new CapturingLogger<AudioPipeline>();
        var pipeline = new AudioPipeline(logger, "logged", new PassThroughProcessor(), new PassThroughProcessor());

        pipeline.Process(new float[500], SampleRate);

        var started = Assert.Single(logger.Entries, e => e.EventId.Id == 1001);
        Assert.Equal(LogLevel.Information, started.Level);
        Assert.Equal(500, started.Properties["SampleCount"]);
        Assert.Equal(SampleRate, started.Properties["SampleRate"]);
        Assert.Equal(2, started.Properties["StageCount"]);
        Assert.Equal("logged", started.Properties["PipelineName"]);

        var finished = Assert.Single(logger.Entries, e => e.EventId.Id == 1002);
        Assert.Equal(LogLevel.Information, finished.Level);
        Assert.Equal(500, finished.Properties["SampleCount"]);
        Assert.True(Assert.IsType<double>(finished.Properties["ElapsedMs"]) >= 0);
    }

    [Fact]
    public void Process_WithLogger_EmitsStartBeforeStagesAndFinishLast()
    {
        var logger = new CapturingLogger<AudioPipeline>();
        var pipeline = new AudioPipeline(logger, new PassThroughProcessor());

        pipeline.Process(new float[10], SampleRate);

        Assert.Equal(1001, logger.Entries[0].EventId.Id);
        Assert.Equal(1002, logger.Entries[^1].EventId.Id);
    }

    [Fact]
    public void Process_WithLogger_EmitsOneDebugStageEventPerProcessorWithIndexAndName()
    {
        var logger = new CapturingLogger<AudioPipeline>();
        var pipeline = new AudioPipeline(logger, new PassThroughProcessor(), new SecondPassThroughProcessor());

        pipeline.Process(new float[10], SampleRate);

        var stages = logger.Entries.Where(e => e.EventId.Id == 1003).ToList();
        Assert.Equal(2, stages.Count);
        Assert.All(stages, e => Assert.Equal(LogLevel.Debug, e.Level));

        Assert.Equal(0, stages[0].Properties["StageIndex"]);
        Assert.Equal(nameof(PassThroughProcessor), stages[0].Properties["StageName"]);
        Assert.Equal(1, stages[1].Properties["StageIndex"]);
        Assert.Equal(nameof(SecondPassThroughProcessor), stages[1].Properties["StageName"]);
        Assert.True(Assert.IsType<double>(stages[0].Properties["ElapsedMs"]) >= 0);
    }

    [Fact]
    public void Process_WithLogger_DoesNotChangeOutput()
    {
        var logged = new AudioPipeline(new CapturingLogger<AudioPipeline>(), new TagProcessor(5));
        var silent = new AudioPipeline(new TagProcessor(5));
        float[] samples = [1, 2, 3];

        Assert.Equal(silent.Process(samples, SampleRate), logged.Process(samples, SampleRate));
    }

    [Fact]
    public void Process_WhenProcessorFails_EmitsNoFinishEvent()
    {
        var logger = new CapturingLogger<AudioPipeline>();
        var pipeline = new AudioPipeline(logger, new FailingProcessor());

        Assert.Throws<ProcessingException>(() => pipeline.Process(new float[4], SampleRate));

        Assert.DoesNotContain(logger.Entries, e => e.EventId.Id == 1002);
        Assert.DoesNotContain(logger.Entries, e => e.EventId.Id == 1003);
    }

    [Fact]
    public void Constructor_WithNullLogger_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new AudioPipeline((ILogger<AudioPipeline>)null!, new PassThroughProcessor()));
    }

    [Fact]
    public void Builder_WithLogger_EmitsNoiseProfileStatisticsAtDebug()
    {
        var logger = new CapturingLogger<AudioPipeline>();
        var profile = new NoiseProfile([1.0, 2.0, 3.0, 4.0, 5.0], SampleRate, 8, 4);

        new AudioPipelineBuilder()
            .WithSampleRate(SampleRate)
            .WithFrameSize(8)
            .WithHopSize(4)
            .WithNoiseProfile(profile)
            .WithLogger(logger)
            .Build();

        var entry = Assert.Single(logger.Entries, e => e.EventId.Id == 1004);
        Assert.Equal(LogLevel.Debug, entry.Level);
        Assert.Equal(5, entry.Properties["BinCount"]);
        Assert.Equal(8, entry.Properties["FrameSize"]);
        Assert.Equal(4, entry.Properties["Hop"]);
        Assert.Equal(SampleRate, entry.Properties["SampleRate"]);
        Assert.Equal(3.0, entry.Properties["MeanMagnitude"]);
        Assert.Equal(5.0, entry.Properties["MaxMagnitude"]);
    }

    [Fact]
    public void Builder_WithLogger_EmitsNoiseProfileStatsAndProcessingEvents()
    {
        var logger = new CapturingLogger<AudioPipeline>();
        var profile = new NoiseProfile(new double[1024 / 2 + 1].Select((_, i) => i * 0.001).ToArray(), SampleRate, 1024, 256);

        AudioPipeline pipeline = new AudioPipelineBuilder()
            .WithSampleRate(SampleRate)
            .WithFrameSize(1024)
            .WithHopSize(256)
            .WithNoiseProfile(profile)
            .WithLogger(logger)
            .Build();

        Assert.Single(logger.Entries, e => e.EventId.Id == 1004);

        pipeline.Process(new float[2048], SampleRate);

        Assert.Single(logger.Entries, e => e.EventId.Id == 1001);
        Assert.Single(logger.Entries, e => e.EventId.Id == 1002);
        Assert.Single(logger.Entries, e => e.EventId.Id == 1003);
    }

    [Fact]
    public void Builder_WithoutLogger_BuildsAndProcessesWithoutLogging()
    {
        var profile = new NoiseProfile(new double[1024 / 2 + 1], SampleRate, 1024, 256);

        AudioPipeline pipeline = new AudioPipelineBuilder()
            .WithSampleRate(SampleRate)
            .WithFrameSize(1024)
            .WithHopSize(256)
            .WithNoiseProfile(profile)
            .Build();

        float[] output = pipeline.Process(new float[2048], SampleRate);

        Assert.Equal(2048, output.Length);
    }

    [Fact]
    public void Then_PreservesLogger()
    {
        var logger = new CapturingLogger<AudioPipeline>();
        var pipeline = new AudioPipeline(logger, new PassThroughProcessor());

        var extended = pipeline.Then(new PassThroughProcessor());
        extended.Process(new float[4], SampleRate);

        Assert.Single(logger.Entries, e => e.EventId.Id == 1001);
        Assert.Equal(2, logger.Entries.Count(e => e.EventId.Id == 1003));
    }

    private sealed class PassThroughProcessor : IAudioProcessor
    {
        public float[] Process(float[] samples, int sampleRate) => samples;

        public void Reset()
        {
        }
    }

    private sealed class SecondPassThroughProcessor : IAudioProcessor
    {
        public float[] Process(float[] samples, int sampleRate) => samples;

        public void Reset()
        {
        }
    }

    private sealed class TagProcessor(float tag) : IAudioProcessor
    {
        public float[] Process(float[] samples, int sampleRate)
        {
            var tagged = new float[samples.Length + 1];
            samples.CopyTo(tagged, 0);
            tagged[^1] = tag;
            return tagged;
        }

        public void Reset()
        {
        }
    }

    private sealed class FailingProcessor : IAudioProcessor
    {
        public float[] Process(float[] samples, int sampleRate) => throw new InvalidOperationException("boom");

        public void Reset()
        {
        }
    }
}
