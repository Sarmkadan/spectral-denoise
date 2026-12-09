using System;

namespace SpectralDenoise;

/// <summary>
/// Thrown when input audio is in a format the pipeline cannot handle (malformed header, unsupported
/// format code, bit depth, sample rate, or channel count, or a file with no samples).
/// </summary>
public sealed class AudioFormatException : DenoiseException
{
    /// <summary>
    /// Initializes a new instance for an unsupported or malformed audio format.
    /// </summary>
    /// <param name="stage">Name of the stage that detected the problem.</param>
    /// <param name="message">Human-readable description of the problem.</param>
    /// <param name="innerException">The original exception, if any.</param>
    public AudioFormatException(string stage, string message, Exception? innerException = null)
        : base(stage, message, innerException)
    {
    }
}
