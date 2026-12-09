using System;

namespace SpectralDenoise;

/// <summary>
/// Thrown when a pipeline stage fails while processing: an I/O failure during read or write,
/// or an exception thrown by a processor.
/// </summary>
public sealed class ProcessingException : DenoiseException
{
    /// <summary>
    /// Initializes a new instance for a failed processing or I/O stage.
    /// </summary>
    /// <param name="stage">Name of the stage that failed.</param>
    /// <param name="message">Human-readable description of the failure.</param>
    /// <param name="innerException">The original exception, if any.</param>
    public ProcessingException(string stage, string message, Exception? innerException = null)
        : base(stage, message, innerException)
    {
    }
}
