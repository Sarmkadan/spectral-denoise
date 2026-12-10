namespace SpectralDenoise;

/// <summary>
/// A time-domain noise gate that complements spectral subtraction with configurable attack and release smoothing.
///
/// The gate applies exponential envelope smoothing to prevent audible clicks at gate transitions.
/// When the input signal level is below the threshold (in dB), the gain is smoothly reduced to 0.
/// When above threshold, the gain is smoothly increased to 1.
/// </summary>
public sealed class NoiseGate : IAudioProcessor
{
    private readonly int _sampleRate;
    private readonly float _thresholdLinear;
    private readonly float _attackCoeff;
    private readonly float _releaseCoeff;
    private float _currentGain = 1.0f;

    /// <summary>
    /// Creates a new noise gate.
    /// </summary>
    /// <param name="sampleRate">Audio sample rate in Hz (must be positive)</param>
    /// <param name="thresholdDb">Threshold in dB below which the gate closes (default: -45 dB)</param>
    /// <param name="attackMs">Attack time in milliseconds (time to open the gate, default: 5 ms).
    /// Must be in range [0.1, 1000] ms.</param>
    /// <param name="releaseMs">Release time in milliseconds (time to close the gate, default: 100 ms).
    /// Must be in range [1, 5000] ms.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when sampleRate is not positive or attackMs/releaseMs are out of range.</exception>
    public NoiseGate(int sampleRate, float thresholdDb = NoiseGateConstants.DefaultThresholdDb, float attackMs = NoiseGateConstants.MinAttackMs, float releaseMs = NoiseGateConstants.MinReleaseMs)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);

        ArgumentOutOfRangeException.ThrowIfLessThan(attackMs, NoiseGateConstants.MinAttackMs);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(attackMs, NoiseGateConstants.MaxAttackMs);

        ArgumentOutOfRangeException.ThrowIfLessThan(releaseMs, NoiseGateConstants.MinReleaseMs);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(releaseMs, 5000f);

        _sampleRate = sampleRate;
        _thresholdLinear = DecibelsToLinear(thresholdDb);

        // Convert times to coefficients
        // attack/release are exponential smoothing coefficients
        _attackCoeff = CalculateCoefficient(attackMs, sampleRate);
        _releaseCoeff = CalculateCoefficient(releaseMs, sampleRate);
    }

    /// <summary>
    /// Process a signal through the noise gate.
    /// </summary>
    /// <param name="samples">Input audio signal</param>
    /// <param name="sampleRate">Audio sample rate in Hz. Must equal the sample rate passed to the constructor,
    /// because the attack and release coefficients are computed from it.</param>
    /// <returns>Gated output signal</returns>
    /// <exception cref="ArgumentNullException">Thrown when samples is null.</exception>
    /// <exception cref="ArgumentException">Thrown when samples is empty, sampleRate is not positive, or sampleRate differs from the constructor's sample rate.</exception>
    public float[] Process(float[] samples, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        ArgumentOutOfRangeException.ThrowIfEqual(samples.Length, 0);
        if (sampleRate != _sampleRate)
        {
            throw new ArgumentException(
                $"Sample rate {sampleRate} Hz does not match the gate's configured sample rate of {_sampleRate} Hz.",
                nameof(sampleRate));
        }

        var output = new float[samples.Length];

        for (int i = 0; i < samples.Length; i++)
        {
            // Get current sample
            float sample = samples[i];
            float absSample = Math.Abs(sample);

            // Calculate desired gain based on current level
            float desiredGain = absSample > _thresholdLinear ? 1.0f : 0.0f;

            // Apply attack/release smoothing (one-pole: g = coeff * g + (1 - coeff) * desired).
            // Use the attack coefficient when opening and the release coefficient when closing.
            float coeff = desiredGain > _currentGain ? _attackCoeff : _releaseCoeff;
            _currentGain = coeff * _currentGain + (1.0f - coeff) * desiredGain;

            // Apply gain to output
            output[i] = sample * _currentGain;
        }

        return output;
    }

    /// <summary>
    /// Reset the gate state (useful between files/chunks).
    /// </summary>
    public void Reset()
    {
        _currentGain = 1.0f;
    }

    /// <summary>
    /// Calculate smoothing coefficient from time in milliseconds.
    /// </summary>
    /// <param name="timeMs">Time constant in milliseconds</param>
    /// <param name="sampleRate">Audio sample rate in Hz</param>
    /// <returns>Exponential smoothing coefficient</returns>
    private static float CalculateCoefficient(float timeMs, int sampleRate)
    {
        // Exponential smoothing: coeff = exp(-1.0 / (time * sampleRate / 1000))
        // For small times, use a reasonable minimum to avoid instability
        float timeSeconds = Math.Max(0.001f, timeMs / 1000.0f);
        return (float)Math.Exp(-1.0f / (timeSeconds * sampleRate));
    }

    /// <summary>
    /// Convert decibels to linear amplitude.
    /// </summary>
    /// <param name="db">Decibel value</param>
    /// <returns>Linear amplitude</returns>
    private static float DecibelsToLinear(float db)
    {
        return (float)Math.Pow(10.0, db / 20.0);
    }
}
