using System;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace SpectralDenoise;

/// <summary>
/// Denoising mode for spectral processing. The algorithm consists of four phases:
/// 1. Framing: Divide audio into overlapping frames for analysis.
/// 2. Noise estimate: Calculate noise profile from quiet regions.
/// 3. Subtraction: Reduce noise by modifying spectral magnitudes.
/// 4. Overlap-add: Reconstruct audio from processed frames.
/// </summary>
public enum DenoiseMode
{
    /// <summary>
    /// Classic spectral subtraction (Boll, 1979)
    /// </summary>
    SpectralSubtraction,

    /// <summary>
    /// Wiener filtering: gain = SNR/(SNR+1) per frequency bin
    /// </summary>
    Wiener
}

/// <summary>
/// Classic magnitude spectral subtraction (Boll, 1979) on an STFT.
///
/// Idea: estimate the noise magnitude spectrum from a "quiet" region of the
/// recording, then for every analysis frame subtract that estimate from the
/// frame magnitude while keeping the original phase.
///
/// This is deliberately the textbook version. It works but it hisses and
/// leaves "musical noise" all over the place - see README.
/// </summary>
/// <remarks>
/// This class is not thread-safe. Do not share an instance across multiple threads
/// without external synchronization.
/// </remarks>
public sealed class SpectralSubtractor : ISpectralProcessor, ISpectralSubtractor
{
    private readonly int _frameSize;
    private readonly int _hop;
    private readonly double[] _window;
    private readonly double[] _prevGain;
    private readonly double _normalizationConstant; // Sum of squared window values (COLA normalization)
    private readonly Complex[] _analysisBuffer;
    private double[]? _noiseProfile;
    private double _spectralFloor = SpectralSubtractorConstants.DefaultSpectralFloor;

    /// <summary>
    /// Over-subtraction factor used by the classic Boll algorithm.
    /// Default = 2.0. Must be >= 1.0.
    /// </summary>
    [JsonPropertyOrder(0)]
    public double Alpha { get; set; } = 2.0;

    /// <summary>
    /// Spectral floor fraction (legacy name).
    /// Default = 0.02. Range: 0..1.
    /// </summary>
    [JsonPropertyOrder(1)]
    public double Beta { get; set; } = 0.02;

    /// <summary>
    /// Over‑subtraction factor. Multiplies the noise profile during subtraction.
    /// Default = 1.0.
    /// </summary>
    [JsonPropertyOrder(3)]
    public double OverSubtractionFactor { get; set; } = SpectralSubtractorConstants.DefaultOverSubtraction;

    /// <summary>
    /// Spectral floor. Minimum fraction of the original magnitude kept,
    /// preventing musical‑noise zeros. Default = 0.02.
    /// Range: [0, 1] inclusive (the minimum gain applied to each bin).
    /// Validated on assignment: NaN, infinities and values outside [0, 1] throw
    /// <see cref="ArgumentOutOfRangeException"/>, so <see cref="Process(ReadOnlySpan{float}, double[], IProgress{double}?, CancellationToken, int)"/> never re-checks it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is outside [0, 1] or not a number.</exception>
    [JsonPropertyOrder(4)]
    public double SpectralFloor
    {
        get => _spectralFloor;
        set
        {
            if (!SpectralSubtractorValidation.IsValidSpectralFloor(value))
                throw new ArgumentOutOfRangeException(nameof(SpectralFloor), value, SpectralSubtractorConstants.SpectralFloorRangeMessage);

            _spectralFloor = value;
        }
    }

    /// <summary>
    /// Denoising mode: SpectralSubtraction (classic) or Wiener (Wiener filter).
    /// Default = SpectralSubtraction (maintains backward compatibility).
    /// </summary>
    [JsonPropertyOrder(2)]
    public DenoiseMode Mode { get; set; } = DenoiseMode.SpectralSubtraction;

    /// <summary>
    /// Attack time in milliseconds for gain smoothing. Controls how quickly gain increases.
    /// Default = 0 (no smoothing).
    /// </summary>
    [JsonPropertyOrder(5)]
    public double AttackMs { get; set; } = 0;

    /// <summary>
    /// Release time in milliseconds for gain smoothing. Controls how quickly gain decreases.
    /// Default = 0 (no smoothing).
    /// </summary>
    [JsonPropertyOrder(6)]
    public double ReleaseMs { get; set; } = 0;

    /// <summary>
    /// Gets the frame size (number of samples per analysis frame).
    /// </summary>
    [JsonIgnore]
    public int FrameSize => _frameSize;

    /// <summary>
    /// Gets the hop size (number of samples between analysis frames).
    /// </summary>
    [JsonIgnore]
    public int Hop
    {
        get => _hop;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, 0);
            _hop = value;
        }
    }

    /// <summary>
    /// Gets the analysis window function.
    /// </summary>
    [JsonIgnore]
    public double[] Window => _window;


    /// <summary>
    /// Validates that the window/overlap combination satisfies the Constant Overlap-Add (COLA) condition.
    /// If not, throws an exception with a detailed message about the issue and how to fix it.
    /// </summary>
    /// <param name="window">The window function</param>
    /// <param name="hop">Hop size</param>
    /// <exception cref="ArgumentException">Thrown when COLA condition is not satisfied</exception>
    private static void ValidateCola(ReadOnlySpan<double> window, int hop)
    {
        if (!WindowFunctions.SatisfiesCola(window, hop))
        {
            double sum = 0.0;
            for (int i = 0; i < window.Length; i++)
            {
                sum += window[i] * window[i];
            }

            throw new ArgumentException(
                string.Format(SpectralSubtractorConstants.ValidateColaErrorMessage, sum, hop));
        }
    }

    /// <summary>
    /// Calculates the one-pole smoothing coefficient applied once per update of the gain, from a time constant in milliseconds.
    /// </summary>
    /// <param name="timeMs">Time constant in milliseconds. Values at or below 0 return 1 (no smoothing).</param>
    /// <param name="sampleRate">Audio sample rate in Hz. Must be positive.</param>
    /// <param name="isAttack">True for attack (rise time), false for release (fall time).</param>
    /// <param name="hop">Number of samples between gain updates. Defaults to 1, which gives a per-sample coefficient.</param>
    /// <returns>Smoothing coefficient in (0, 1] for a positive time constant.</returns>
    private static double CalculateSmoothingCoefficient(double timeMs, double sampleRate, bool isAttack, int hop = 1)
    {
        if (timeMs <= 0)
            return 1.0; // No smoothing - immediate response

        // Convert milliseconds to seconds
        double timeSeconds = timeMs / 1000.0;
        // Calculate coefficient: coeff = 1 - exp(-hop/(tau * fs))
        // where tau = timeSeconds, fs = sampleRate, hop = samples per gain update
        double tau = timeSeconds;
        double coeff = 1.0 - Math.Exp(-hop / (tau * sampleRate));

        return coeff;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SpectralSubtractor"/> class from the given options.
    /// </summary>
    /// <param name="options">Framing, over-subtraction and window configuration.</param>
    /// <exception cref="ArgumentNullException">Thrown when options is null.</exception>
    /// <exception cref="ArgumentException">Thrown when FftSize is not a power of two, when a supplied window has the wrong length, or when the window/overlap combination violates COLA.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when HopSize is not positive.</exception>
    public SpectralSubtractor(SpectralSubtractorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        int frameSize = options.FftSize;
        int hop = options.HopSize;

        if ((frameSize & (frameSize - 1)) != 0)
            throw new ArgumentException(SpectralSubtractorConstants.FrameSizePowerOfTwoMessage, nameof(options.FftSize));

        if (hop <= 0)
            throw new ArgumentOutOfRangeException(nameof(options.HopSize), SpectralSubtractorConstants.HopPositiveMessage);

        if (options.Window is null)
        {
            _window = WindowFunctions.HannPeriodic(frameSize);
        }
        else
        {
            if (options.Window.Length != frameSize)
                throw new ArgumentException($"Window length {options.Window.Length} does not match FftSize {frameSize}.", nameof(options.Window));

            ValidateCola(options.Window, hop);
            _window = (double[])options.Window.Clone();
        }

        _frameSize = frameSize;
        _prevGain = new double[frameSize / 2 + 1];
        _analysisBuffer = new Complex[frameSize];
        OverSubtractionFactor = options.OverSubtraction;

        _hop = hop;

        // Pre-compute normalization constant for perfect reconstruction.
        // This is the per-sample overlap sum of squared window values.
        // For a COLA-compatible window, this is constant across all interior positions.
        // Compute it by summing w[n + k*hop]^2 for a representative interior position.
        double overlapSum = 0.0;
        int testPos = _frameSize; // An interior position that is covered by full overlaps
        for (int start = 0; start + _frameSize <= testPos + _frameSize; start += _hop)
        {
            int idx = testPos - start;
            if (idx >= 0 && idx < _frameSize)
                overlapSum += _window[idx] * _window[idx];
        }
        _normalizationConstant = overlapSum;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SpectralSubtractor"/> class with the default periodic Hann window.
    /// Convenience overload equivalent to passing <see cref="SpectralSubtractorOptions"/> with FftSize = <paramref name="frameSize"/> and HopSize = <paramref name="hop"/>.
    /// </summary>
    /// <param name="frameSize">Frame size (must be a power of two).</param>
    /// <param name="hop">Hop size (number of samples between frames).</param>
    /// <exception cref="ArgumentException">Thrown when frameSize is not a power of two or when window/overlap combination violates COLA.</exception>
    public SpectralSubtractor(int frameSize = SpectralSubtractorConstants.DefaultFftSize, int hop = SpectralSubtractorConstants.DefaultHopSize)
        : this(new SpectralSubtractorOptions { FftSize = frameSize, HopSize = hop })
    {
    }

    /// <summary>
    /// Called after JSON deserialization to validate the untrusted input.
    /// </summary>
    [JsonConstructor]
    private SpectralSubtractor() : this(new SpectralSubtractorOptions())
    {
    }

    /// <summary>
    /// Reset the processor state (useful between files/chunks).
    /// </summary>
    public void Reset()
    {
        Array.Clear(_prevGain, 0, _prevGain.Length);
        _noiseProfile = null;
    }

    /// <summary>
    /// State for streaming processing that maintains overlap buffers between frames.
    /// </summary>
    public sealed class StreamingState
    {
        internal int _frameSize;
        internal int _hop;
        internal double[] _window;
        // Pending input samples that do not yet fill a hop (length Hop).
        internal double[] _overlapBuffer;
        // Most recent FrameSize input samples, oldest first; zero-initialised so the first frame is zero-padded.
        internal double[] _inputHistory;
        // Overlap-add accumulator (length FrameSize); its first Hop entries are final once a frame has been added.
        internal double[] _outputAccumulator;
        internal Complex[] _fftBuffer;
        internal int _overlapSamples;

        /// <summary>
        /// Initializes a new streaming state.
        /// </summary>
        /// <param name="frameSize">Frame size</param>
        /// <param name="hop">Hop size</param>
        /// <param name="window">Analysis window</param>
        internal StreamingState(int frameSize, int hop, double[] window)
        {
            _frameSize = frameSize;
            _hop = hop;
            _window = window;
            _overlapBuffer = new double[hop];
            _inputHistory = new double[frameSize];
            _outputAccumulator = new double[frameSize];
            _fftBuffer = new Complex[frameSize];
            _overlapSamples = 0;
        }

        /// <summary>
        /// Gets the number of samples currently in the overlap buffer.
        /// </summary>
        public int OverlapSamples => _overlapSamples;

        /// <summary>
        /// Gets the overlap buffer (read‑only).
        /// </summary>
        public ReadOnlySpan<double> OverlapBuffer => _overlapBuffer.AsSpan(0, _overlapSamples);

        /// <summary>
        /// Resets the streaming state (clears overlap buffers).
        /// </summary>
        public void Reset()
        {
            Array.Clear(_overlapBuffer, 0, _overlapBuffer.Length);
            Array.Clear(_inputHistory, 0, _inputHistory.Length);
            Array.Clear(_outputAccumulator, 0, _outputAccumulator.Length);
            _overlapSamples = 0;
        }

        /// <summary>
        /// Gets the FFT buffer for processing.
        /// </summary>
        internal Complex[] FftBuffer => _fftBuffer;

        /// <summary>
        /// Gets the window function.
        /// </summary>
        internal double[] Window => _window;

        /// <summary>
        /// Gets the frame size.
        /// </summary>
        internal int FrameSize => _frameSize;

        /// <summary>
        /// Gets the hop size.
        /// </summary>
        internal int Hop => _hop;
    }

    /// <summary>
    /// Creates a new streaming state for processing audio incrementally.
    /// </summary>
    /// <returns>A new streaming state instance</returns>
    public StreamingState CreateStreamingState()
    {
        return new StreamingState(_frameSize, _hop, _window);
    }

    /// <summary>
    /// Process an audio signal with the given sample rate.
    /// </summary>
    /// <param name="samples">Input audio signal</param>
    /// <param name="sampleRate">Audio sample rate in Hz</param>
    /// <returns>Processed audio signal</returns>
    /// <exception cref="ArgumentNullException">Thrown when samples is null.</exception>
    /// <exception cref="ArgumentException">Thrown when samples is empty, sampleRate is not positive, or noise profile is not set.</exception>
    public float[] Process(float[] samples, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        ArgumentOutOfRangeException.ThrowIfEqual(samples.Length, 0);
        ArgumentNullException.ThrowIfNull(_noiseProfile, nameof(_noiseProfile));

        return Process(samples.AsSpan(), _noiseProfile, null, default, sampleRate);
    }

    /// <summary>
    /// Resets the smoothing state (previous gain values). Useful when processing
    /// a new audio segment or when the signal characteristics change significantly.
    /// </summary>
    public void ResetSmoothing()
    {
        Array.Clear(_prevGain, 0, _prevGain.Length);
    }

    /// <summary>
    /// Estimate a noise magnitude profile from a mono sample span, assumed to
    /// be noise‑only (e.g. leading silence).
    /// </summary>
    public double[] EstimateNoiseProfile(ReadOnlySpan<float> noiseOnly)
    {
        int bins = _frameSize / 2 + 1;
        var profile = new double[bins];
        int frames = 0;

        for (int start = 0; start + _frameSize <= noiseOnly.Length; start += _hop)
        {
            AnalyzeInto(noiseOnly.Slice(start, _frameSize));
            var spec = _analysisBuffer;
            for (int b = 0; b < bins; b++)
                profile[b] += spec[b].Magnitude;
            frames++;
        }

        if (frames == 0)
            throw new InvalidOperationException(SpectralSubtractorConstants.NoiseRegionTooShortMessage);

        for (int b = 0; b < bins; b++)
            profile[b] /= frames;

        return profile;
    }

    /// <summary>
    /// Denoise a whole mono signal via overlap‑add. Returns a new buffer the
    /// same length as the input.
    /// </summary>
    /// <remarks>
    /// Cancellation is checked once at the start of every frame. If the token is canceled,
    /// <see cref="OperationCanceledException"/> is thrown and no partial result is returned:
    /// the output is built in a private buffer and only handed back on success, so the caller's
    /// <paramref name="signal"/> and <paramref name="noiseProfile"/> are never written to.
    /// The instance's state is also rolled back on cancellation: the smoothing state
    /// (previous gains) is restored to its value before the call, and the stored noise profile
    /// is only updated when processing completes. A canceled call therefore has no effect on
    /// subsequent <c>Process</c> calls.
    /// </remarks>
    /// <param name="signal">Input signal</param>
    /// <param name="noiseProfile">Noise magnitude profile</param>
    /// <param name="progress">Optional progress reporter (fraction of frames processed)</param>
    /// <param name="cancellationToken">Token observed once per frame. Defaults to <see cref="CancellationToken.None"/>.</param>
    /// <param name="sampleRate">Audio sample rate in Hz, used to convert <see cref="AttackMs"/> and <see cref="ReleaseMs"/> into per-frame smoothing. Defaults to 44100.</param>
    /// <returns>A new buffer containing the denoised signal, the same length as <paramref name="signal"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="noiseProfile"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when noise profile length doesn't match frame size.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="sampleRate"/> is not positive.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public float[] Process(
        ReadOnlySpan<float> signal,
        double[] noiseProfile,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default,
        int sampleRate = SpectralSubtractorConstants.DefaultSampleRate)
    {
        ArgumentNullException.ThrowIfNull(noiseProfile);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        int bins = _frameSize / 2 + 1;
        if (noiseProfile.Length != bins)
            throw new ArgumentException("Noise profile bin count does not match frame size.");

        // Snapshot the smoothing state so a canceled run can be rolled back.
        var gainSnapshot = (double[])_prevGain.Clone();
        try
        {
            var output = ProcessCore(signal, noiseProfile, progress, cancellationToken, sampleRate);

            // Store noise profile for the IAudioProcessor.Process method (only on success).
            _noiseProfile = noiseProfile;
            return output;
        }
        catch (OperationCanceledException)
        {
            Array.Copy(gainSnapshot, _prevGain, _prevGain.Length);
            throw;
        }
    }

    /// <summary>
    /// Target gain in [0, 1] for one frequency bin. Never returns NaN or infinity.
    /// Bins with magnitude at or below <see cref="SpectralSubtractorConstants.MagnitudeEpsilon"/> get gain 0.
    /// In Wiener mode, bins whose noise power is at or below <see cref="SpectralSubtractorConstants.PowerEpsilon"/> get gain 1.
    /// </summary>
    private static double ComputeBinGain(DenoiseMode mode, double mag, double noise, double overSubtraction)
    {
        if (mag <= SpectralSubtractorConstants.MagnitudeEpsilon)
            return 0.0;

        if (mode == DenoiseMode.Wiener)
        {
            // Wiener filter: gain = SNR / (SNR + 1), where SNR = signal_power / noise_power
            double noisePower = noise * noise;
            if (noisePower <= SpectralSubtractorConstants.PowerEpsilon)
                return 1.0;

            double snr = (mag * mag) / noisePower;
            return snr / (snr + 1.0);
        }

        // Classic spectral subtraction: keep what remains after removing the scaled noise estimate
        return Math.Max(0.0, mag - overSubtraction * noise) / mag;
    }

    /// <summary>
    /// Magnitude a bin keeps after gain, spectral floor and (when enabled) one-pole gain smoothing.
    /// Updates <c>_prevGain[bin]</c> only when smoothing is enabled. Result is never negative.
    /// </summary>
    private double ComputeBinMagnitude(int bin, double mag, double noise, double attackCoeff, double releaseCoeff)
    {
        double currentGain = ComputeBinGain(Mode, mag, noise, OverSubtractionFactor);
        double cleaned = Mode == DenoiseMode.Wiener
            ? mag * currentGain
            : mag - OverSubtractionFactor * noise;

        // Apply spectral floor
        double floor = SpectralFloor * mag;
        if (cleaned < floor) cleaned = floor;

        // Apply one-pole smoothing to gain, choosing the coefficient by direction of change
        if (AttackMs > 0 || ReleaseMs > 0)
        {
            double prev = _prevGain[bin];
            double coeff = (currentGain > prev) ? attackCoeff : releaseCoeff;
            double smoothedGain = prev + coeff * (currentGain - prev);
            _prevGain[bin] = smoothedGain;
            cleaned *= smoothedGain;
        }

        return cleaned;
    }

    private float[] ProcessCore(
        ReadOnlySpan<float> signal,
        double[] noiseProfile,
        IProgress<double>? progress,
        CancellationToken cancellationToken,
        int sampleRate)
    {
        int bins = _frameSize / 2 + 1;

        // Pad signal to ensure full overlap at boundaries for perfect reconstruction
        int pad = _frameSize - _hop;
        var padded = new float[pad + signal.Length + pad];
        signal.CopyTo(padded.AsSpan(pad));

        var paddedOutput = new float[padded.Length];

        double attackCoeff = CalculateSmoothingCoefficient(AttackMs, sampleRate, isAttack: true, hop: _hop);
        double releaseCoeff = CalculateSmoothingCoefficient(ReleaseMs, sampleRate, isAttack: false, hop: _hop);

        // Determine total number of frames for progress reporting
        int totalFrames = 0;
        if (padded.Length >= _frameSize)
            totalFrames = ((padded.Length - _frameSize) / _hop) + 1;

        int processedFrames = 0;

        for (int start = 0; start + _frameSize <= padded.Length; start += _hop)
        {
            cancellationToken.ThrowIfCancellationRequested();

            AnalyzeInto(padded.AsSpan(start, _frameSize));
            var spec = _analysisBuffer;

            // Apply denoising based on mode
            for (int b = 0; b < bins; b++)
            {
                double mag = spec[b].Magnitude;

                double cleaned = ComputeBinMagnitude(b, mag, noiseProfile[b], attackCoeff, releaseCoeff);

                // Apply gain directly to preserve complex value precision
                double gain = (mag > 0) ? (cleaned / mag) : 0.0;
                spec[b] = spec[b] * gain;

                if (b > 0 && b < bins - 1)
                    spec[_frameSize - b] = Complex.Conjugate(spec[b]);
            }

            Fft.Inverse(spec);

            for (int i = 0; i < _frameSize; i++)
            {
                paddedOutput[start + i] += (float)(spec[i].Real * _window[i]);
            }

            // Report progress
            processedFrames++;
            if (progress != null && totalFrames > 0)
            {
                progress.Report((double)processedFrames / totalFrames);
            }
        }

        // Undo the analysis+synthesis window weighting using per-sample normalization.
        var windowNorm = new double[padded.Length];
        for (int start = 0; start + _frameSize <= padded.Length; start += _hop)
        {
            for (int i = 0; i < _frameSize; i++)
                windowNorm[start + i] += _window[i] * _window[i];
        }
        for (int i = 0; i < padded.Length; i++)
        {
            if (windowNorm[i] > SpectralSubtractorConstants.NormalizationEpsilon)
                paddedOutput[i] /= (float)windowNorm[i];
        }

        // Extract the original signal region (remove padding)
        var output = new float[signal.Length];
        Array.Copy(paddedOutput, pad, output, 0, signal.Length);
        return output;
    }

    /// <summary>
    /// Processes audio incrementally using a streaming state that maintains overlap buffers.
    /// This allows processing of arbitrarily long audio streams without loading everything into memory.
    /// </summary>
    /// <param name="input">Input audio samples (can be shorter than frameSize)</param>
    /// <param name="state">Streaming state from previous calls</param>
    /// <param name="output">Output buffer to write processed samples to</param>
    /// <param name="outputOffset">Starting offset in output buffer</param>
    /// <param name="noiseProfile">Noise profile to use for denoising</param>
    /// <param name="progress">Optional progress reporter</param>
    /// <returns>The number of samples written to the output buffer</returns>
    /// <exception cref="ArgumentNullException">Thrown when state or noiseProfile is null</exception>
    /// <exception cref="ArgumentException">Thrown when noise profile length doesn't match frame size</exception>
    public int ProcessBlock(
        ReadOnlySpan<float> input,
        StreamingState state,
        Span<float> output,
        int outputOffset,
        double[] noiseProfile,
        IProgress<double>? progress = null)
        => ProcessBlock(input, state, output, outputOffset, noiseProfile, progress, CancellationToken.None);

    /// <summary>
    /// Processes audio incrementally using a streaming state, observing a cancellation token.
    /// Cancellation is checked before every frame is transformed; if requested, an
    /// <see cref="OperationCanceledException"/> is thrown. Frames completed before the
    /// cancellation remain written to <paramref name="output"/> and to <paramref name="state"/>.
    /// </summary>
    /// <remarks>
    /// The stream is delayed by FrameSize - Hop samples: output sample k (counted from the state's creation or last
    /// <see cref="StreamingState.Reset"/>) reconstructs input sample k - (FrameSize - Hop). The first FrameSize - Hop
    /// outputs therefore correspond to the zero-padded leading edge. Each call writes
    /// (state.OverlapSamples + input.Length) / Hop * Hop samples; the tail is held back until later input completes the
    /// hop, and no flush is performed.
    /// </remarks>
    /// <param name="input">Input audio samples (can be shorter than frameSize)</param>
    /// <param name="state">Streaming state from previous calls</param>
    /// <param name="output">Output buffer to write processed samples to</param>
    /// <param name="outputOffset">Starting offset in output buffer</param>
    /// <param name="noiseProfile">Noise profile to use for denoising</param>
    /// <param name="progress">Optional progress reporter</param>
    /// <param name="cancellationToken">Token used to cancel processing between frames</param>
    /// <returns>The number of samples written to the output buffer</returns>
    /// <exception cref="ArgumentNullException">Thrown when state or noiseProfile is null</exception>
    /// <exception cref="ArgumentException">Thrown when noise profile length doesn't match frame size</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="state"/> was created for a different frame size or hop, or when <paramref name="output"/> cannot hold the samples produced. The state is not modified in either case.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public int ProcessBlock(
        ReadOnlySpan<float> input,
        StreamingState state,
        Span<float> output,
        int outputOffset,
        double[] noiseProfile,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        if (state == null)
            throw new ArgumentNullException(nameof(state));
        if (noiseProfile == null)
            throw new ArgumentNullException(nameof(noiseProfile));

        int bins = _frameSize / 2 + 1;
        if (noiseProfile.Length != bins)
            throw new ArgumentException("Noise profile bin count does not match frame size.");
        if (state.FrameSize != _frameSize || state.Hop != _hop)
            throw new ArgumentException("Streaming state was created for a different frame size or hop size.", nameof(state));

        // Every complete hop produces exactly Hop output samples. Check capacity before touching the state.
        int hopsReady = (state._overlapSamples + input.Length) / _hop;
        if (output.Length - outputOffset < hopsReady * _hop)
            throw new ArgumentException("Output buffer is too small for the samples produced by this block.", nameof(output));

        // Pre-compute smoothing coefficients once per block processing; smoothing is applied once per frame
        double attackCoeff = CalculateSmoothingCoefficient(AttackMs, SpectralSubtractorConstants.DefaultSampleRate, isAttack: true, hop: _hop);
        double releaseCoeff = CalculateSmoothingCoefficient(ReleaseMs, SpectralSubtractorConstants.DefaultSampleRate, isAttack: false, hop: _hop);

        int outputSamplesWritten = 0;
        int inputIndex = 0;
        while (true)
        {
            // Fill the pending hop buffer with as much input as fits
            int samplesToCopy = Math.Min(_hop - state._overlapSamples, input.Length - inputIndex);
            for (int i = 0; i < samplesToCopy; i++)
                state._overlapBuffer[state._overlapSamples + i] = input[inputIndex + i];
            state._overlapSamples += samplesToCopy;
            inputIndex += samplesToCopy;

            if (state._overlapSamples < _hop)
                break; // Not enough samples for a hop yet; wait for more input

            cancellationToken.ThrowIfCancellationRequested();
            ProcessHop(state, output.Slice(outputOffset + outputSamplesWritten, _hop), noiseProfile, attackCoeff, releaseCoeff);
            state._overlapSamples = 0;
            outputSamplesWritten += _hop;
        }

        if (progress != null && input.Length > 0)
        {
            progress.Report((double)inputIndex / input.Length);
        }

        return outputSamplesWritten;
    }

    /// <summary>
    /// Runs one STFT frame over the newest FrameSize input samples, overlap-adds it into the state's
    /// accumulator and writes the Hop samples that are now complete to <paramref name="hopOutput"/>.
    /// </summary>
    private void ProcessHop(
        StreamingState state,
        Span<float> hopOutput,
        double[] noiseProfile,
        double attackCoeff,
        double releaseCoeff)
    {
        int bins = _frameSize / 2 + 1;
        int keep = _frameSize - _hop;

        // Slide the input history forward by one hop and append the pending samples
        Array.Copy(state._inputHistory, _hop, state._inputHistory, 0, keep);
        Array.Copy(state._overlapBuffer, 0, state._inputHistory, keep, _hop);

        var spec = state._fftBuffer;
        for (int i = 0; i < _frameSize; i++)
            spec[i] = new Complex(state._inputHistory[i] * _window[i], 0.0);
        Fft.Forward(spec);

        for (int b = 0; b < bins; b++)
        {
            double mag = spec[b].Magnitude;
            double phase = spec[b].Phase;

            double cleaned = ComputeBinMagnitude(b, mag, noiseProfile[b], attackCoeff, releaseCoeff);
            spec[b] = Complex.FromPolarCoordinates(cleaned, phase);
            if (b > 0 && b < bins - 1)
                spec[_frameSize - b] = Complex.Conjugate(spec[b]);
        }

        Fft.Inverse(spec);

        // Overlap-add the synthesis frame
        var acc = state._outputAccumulator;
        for (int i = 0; i < _frameSize; i++)
            acc[i] += spec[i].Real * _window[i];

        // The first Hop accumulator entries have now received every frame that covers them
        for (int i = 0; i < _hop; i++)
            hopOutput[i] = (float)(acc[i] / _normalizationConstant);

        // Shift the accumulator left by one hop and clear the freed tail
        Array.Copy(acc, _hop, acc, 0, keep);
        Array.Clear(acc, keep, _hop);
    }

    private void AnalyzeInto(ReadOnlySpan<float> frame)
    {
        for (int i = 0; i < _frameSize; i++)
            _analysisBuffer[i] = new Complex(frame[i] * _window[i], 0.0);
        Fft.Forward(_analysisBuffer);
    }

    /// <summary>
    /// Returns a short description of the current over-subtraction and floor settings.
    /// </summary>
    public override string ToString() => $"SpectralSubtractor {{ OverSubtractionFactor = {OverSubtractionFactor}, SpectralFloor = {SpectralFloor} }}";
}
