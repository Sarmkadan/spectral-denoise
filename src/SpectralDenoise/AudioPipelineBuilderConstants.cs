namespace SpectralDenoise;

/// <summary>
/// Default name and validation messages used by <see cref="AudioPipelineBuilder"/>.
/// </summary>
internal static class AudioPipelineBuilderConstants
{
    public const string DefaultName = "Spectral Denoise Pipeline";
    public const string NoiseProfileParamName = "noiseProfile";

    public const string MissingNoiseProfileMessage = "A noise profile is required: call WithNoiseProfile before Build().";
    public const string NoiseProfileSampleRateMessage = "NoiseProfile sample rate must match SampleRate (profile {0}Hz, SampleRate {1}Hz).";
    public const string NoiseProfileFrameSizeMessage = "NoiseProfile frame size must match FrameSize (profile {0}, FrameSize {1}).";
    public const string NoiseProfileHopMessage = "NoiseProfile hop must match Hop (profile {0}, Hop {1}).";
    public const string NoiseProfileBinCountMessage = "NoiseProfile must have {0} magnitude bins for FrameSize {1} (got {2}).";
    public const string StageSampleRateMessage = "Sample rate {0}Hz does not match the noise profile sample rate {1}Hz.";
}
