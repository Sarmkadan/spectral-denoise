namespace SpectralDenoise;

/// <summary>
/// Stage names and message formats used by <see cref="AudioPipeline"/> when it wraps failures.
/// </summary>
internal static class AudioPipelineConstants
{
    public const string ReadStage = "read";
    public const string WriteStage = "write";

    /// <summary>Format for wrapped failures: stage name, then the original message.</summary>
    public const string StageFailedMessage = "Stage '{0}' failed: {1}";
    public const string EmptyInputMessage = "Input file contains no audio samples.";
}
