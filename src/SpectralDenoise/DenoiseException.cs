using System;

namespace SpectralDenoise;

/// <summary>
/// Base exception for failures raised while reading, denoising, or writing audio.
/// Records the pipeline stage that failed and keeps the original exception as <see cref="Exception.InnerException"/>.
/// Not sealed so that the typed subclasses (<see cref="AudioFormatException"/>, <see cref="ProcessingException"/>) share one base.
/// </summary>
public class DenoiseException : Exception
{
    /// <summary>
    /// Initializes a new instance for a failed pipeline stage.
    /// </summary>
    /// <param name="stage">Name of the stage that failed (for example <c>read</c>, <c>write</c>, or a processor name).</param>
    /// <param name="message">Human-readable description of the failure.</param>
    /// <param name="innerException">The original exception, if any.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stage"/> or <paramref name="message"/> is null.</exception>
    public DenoiseException(string stage, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        ArgumentNullException.ThrowIfNull(stage);
        Stage = stage;
    }

    /// <summary>
    /// Gets the name of the pipeline stage that failed.
    /// </summary>
    public string Stage { get; }
}
