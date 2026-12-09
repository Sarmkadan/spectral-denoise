using System;
using System.Globalization;

namespace SpectralDenoise;

/// <summary>
/// Thrown when an FFT is requested for a buffer whose length is not a positive power of two.
/// </summary>
public sealed class InvalidFftSizeException : ArgumentException
{
    /// <summary>
    /// Initializes a new instance for an invalid FFT length.
    /// </summary>
    /// <param name="size">The rejected buffer length.</param>
    /// <param name="paramName">Name of the parameter that carried the buffer.</param>
    public InvalidFftSizeException(int size, string paramName)
        : base(string.Format(CultureInfo.InvariantCulture, "FFT length must be a power of two, got {0}.", size), paramName)
    {
        Size = size;
    }

    /// <summary>
    /// Gets the buffer length that was rejected.
    /// </summary>
    public int Size { get; }
}
