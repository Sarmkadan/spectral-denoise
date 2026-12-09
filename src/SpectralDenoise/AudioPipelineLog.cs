using Microsoft.Extensions.Logging;

namespace SpectralDenoise;

/// <summary>
/// Source-generated structured log messages emitted by <see cref="AudioPipeline"/>.
/// </summary>
internal static partial class AudioPipelineLog
{
    /// <summary>Logged once when <see cref="AudioPipeline.Process"/> starts.</summary>
    [LoggerMessage(EventId = 1001, Level = LogLevel.Information,
        Message = "Pipeline {PipelineName} started: {SampleCount} samples at {SampleRate} Hz through {StageCount} stage(s)")]
    public static partial void PipelineStarted(ILogger logger, string pipelineName, int sampleCount, int sampleRate, int stageCount);

    /// <summary>Logged once when <see cref="AudioPipeline.Process"/> completes all stages.</summary>
    [LoggerMessage(EventId = 1002, Level = LogLevel.Information,
        Message = "Pipeline {PipelineName} finished: {SampleCount} output samples in {ElapsedMs:F3} ms")]
    public static partial void PipelineFinished(ILogger logger, string pipelineName, int sampleCount, double elapsedMs);

    /// <summary>Logged after each stage completes.</summary>
    [LoggerMessage(EventId = 1003, Level = LogLevel.Debug,
        Message = "Stage {StageIndex} ({StageName}) completed in {ElapsedMs:F3} ms")]
    public static partial void StageCompleted(ILogger logger, int stageIndex, string stageName, double elapsedMs);

    /// <summary>Logged when a noise profile is bound to the pipeline.</summary>
    [LoggerMessage(EventId = 1004, Level = LogLevel.Debug,
        Message = "Noise profile: {BinCount} bins, frame {FrameSize}, hop {Hop}, {SampleRate} Hz, mean magnitude {MeanMagnitude:F6}, max magnitude {MaxMagnitude:F6}")]
    public static partial void NoiseProfileStats(ILogger logger, int binCount, int frameSize, int hop, int sampleRate, double meanMagnitude, double maxMagnitude);
}
