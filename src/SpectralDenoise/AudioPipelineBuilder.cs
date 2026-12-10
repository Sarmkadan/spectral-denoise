using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SpectralDenoise;

/// <summary>
/// Fluent builder for an <see cref="AudioPipeline"/> with a single spectral denoising stage
/// (spectral subtraction or Wiener filtering) driven by a <see cref="NoiseProfile"/>.
/// Settings start from <see cref="PipelineOptions.Default"/>; <see cref="Build"/> validates the
/// whole configuration and reports every problem at once.
/// </summary>
/// <example>
/// <code>
/// AudioPipeline pipeline = new AudioPipelineBuilder()
///     .WithSampleRate(16_000)
///     .WithFrameSize(512)
///     .WithHopSize(128)
///     .WithSpectralSubtraction(overSubtractionFactor: 1.5, spectralFloor: 0.05)
///     .WithNoiseProfile(profile)
///     .Build();
/// </code>
/// </example>
public sealed class AudioPipelineBuilder
{
    private int _sampleRate = PipelineOptions.Default.SampleRate;
    private int _frameSize = PipelineOptions.Default.FrameSize;
    private int _hop = PipelineOptions.Default.Hop;
    private double _overSubtractionFactor = PipelineOptions.Default.OverSubtractionFactor;
    private double _spectralFloor = PipelineOptions.Default.SpectralFloor;
    private DenoiseMode _mode = DenoiseMode.SpectralSubtraction;
    private NoiseProfile? _noiseProfile;
    private ILogger<AudioPipeline> _logger = NullLogger<AudioPipeline>.Instance;

    /// <summary>
    /// Sets the audio sample rate in Hz. Must match the sample rate of the noise profile. Default = 44100.
    /// </summary>
    /// <param name="sampleRate">Sample rate in Hz. Checked by <see cref="Build"/>.</param>
    /// <returns>This builder, for chaining.</returns>
    public AudioPipelineBuilder WithSampleRate(int sampleRate)
    {
        _sampleRate = sampleRate;
        return this;
    }

    /// <summary>
    /// Sets the STFT frame size in samples. Must be a power of two and must match the noise profile. Default = 1024.
    /// </summary>
    /// <param name="frameSize">Frame size in samples. Checked by <see cref="Build"/>.</param>
    /// <returns>This builder, for chaining.</returns>
    public AudioPipelineBuilder WithFrameSize(int frameSize)
    {
        _frameSize = frameSize;
        return this;
    }

    /// <summary>
    /// Sets the STFT hop size in samples. Must be in (0, FrameSize] and must match the noise profile. Default = 256.
    /// </summary>
    /// <param name="hopSize">Hop size in samples. Checked by <see cref="Build"/>.</param>
    /// <returns>This builder, for chaining.</returns>
    public AudioPipelineBuilder WithHopSize(int hopSize)
    {
        _hop = hopSize;
        return this;
    }

    /// <summary>
    /// Selects classic spectral subtraction (Boll 1979) as the denoising mode.
    /// </summary>
    /// <param name="overSubtractionFactor">Over-subtraction factor (alpha). Must be finite and &gt;= 1. Default = 2.0.</param>
    /// <param name="spectralFloor">Minimum fraction of the original magnitude kept (beta). Must be in [0, 1). Default = 0.02.</param>
    /// <returns>This builder, for chaining.</returns>
    public AudioPipelineBuilder WithSpectralSubtraction(
        double overSubtractionFactor = PipelineOptionsConstants.DefaultOverSubtractionFactor,
        double spectralFloor = PipelineOptionsConstants.DefaultSpectralFloor)
    {
        _mode = DenoiseMode.SpectralSubtraction;
        _overSubtractionFactor = overSubtractionFactor;
        _spectralFloor = spectralFloor;
        return this;
    }

    /// <summary>
    /// Selects Wiener filtering (gain = SNR / (SNR + 1) per bin) as the denoising mode.
    /// The Wiener gain does not use the over-subtraction factor, so any value set earlier is kept unchanged.
    /// </summary>
    /// <param name="spectralFloor">Minimum gain per bin (beta). Must be in [0, 1). Default = 0.02.</param>
    /// <returns>This builder, for chaining.</returns>
    public AudioPipelineBuilder WithWienerFilter(double spectralFloor = PipelineOptionsConstants.DefaultSpectralFloor)
    {
        _mode = DenoiseMode.Wiener;
        _spectralFloor = spectralFloor;
        return this;
    }

    /// <summary>
    /// Sets the noise profile used to estimate the noise spectrum. The profile's sample rate, frame size and hop
    /// must match the builder settings. The magnitudes are copied when <see cref="Build"/> runs.
    /// </summary>
    /// <param name="noiseProfile">Noise profile captured from a noise-only segment.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="noiseProfile"/> is null.</exception>
    public AudioPipelineBuilder WithNoiseProfile(NoiseProfile noiseProfile)
    {
        ArgumentNullException.ThrowIfNull(noiseProfile, AudioPipelineBuilderConstants.NoiseProfileParamName);
        _noiseProfile = noiseProfile;
        return this;
    }

    /// <summary>
    /// Sets the logger the built pipeline reports to. Defaults to a logger that discards all events.
    /// </summary>
    /// <param name="logger">Logger receiving pipeline, stage and noise-profile events.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="logger"/> is null.</exception>
    public AudioPipelineBuilder WithLogger(ILogger<AudioPipeline> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        return this;
    }

    /// <summary>
    /// Validates the configuration and creates the pipeline.
    /// </summary>
    /// <returns>A new <see cref="AudioPipeline"/> whose single stage is a spectral subtractor or Wiener filter bound to the noise profile.</returns>
    /// <exception cref="InvalidPipelineOptionsException">
    /// Thrown when the options are invalid, no noise profile was set, the profile does not match the options,
    /// or the subtractor cannot be constructed. <see cref="InvalidPipelineOptionsException.Errors"/> lists every violation.
    /// </exception>
    public AudioPipeline Build()
    {
        var options = new PipelineOptions(_sampleRate, _frameSize, _hop, _overSubtractionFactor, _spectralFloor);
        var problems = new List<string>(options.Validate());

        NoiseProfile? profile = _noiseProfile;
        if (profile is null)
        {
            problems.Add(AudioPipelineBuilderConstants.MissingNoiseProfileMessage);
        }
        else
        {
            AddNoiseProfileProblems(problems, profile, options);
        }

        if (problems.Count > 0 || profile is null)
        {
            throw new InvalidPipelineOptionsException(problems);
        }

        SpectralSubtractor subtractor;
        try
        {
            subtractor = new SpectralSubtractor(new SpectralSubtractorOptions { FftSize = _frameSize, HopSize = _hop })
            {
                Mode = _mode,
                OverSubtractionFactor = _overSubtractionFactor,
                SpectralFloor = _spectralFloor,
            };
        }
        catch (ArgumentException ex)
        {
            throw new InvalidPipelineOptionsException([ex.Message]);
        }

        var stage = new ProfiledSubtractionStage(subtractor, (double[])profile.Magnitudes.Clone(), _sampleRate);
        var pipeline = new AudioPipeline(_logger, options, AudioPipelineBuilderConstants.DefaultName, stage);
        pipeline.LogNoiseProfile(profile);
        return pipeline;
    }

    private static void AddNoiseProfileProblems(List<string> problems, NoiseProfile profile, PipelineOptions options)
    {
        if (profile.SampleRate != options.SampleRate)
        {
            problems.Add(Format(AudioPipelineBuilderConstants.NoiseProfileSampleRateMessage, profile.SampleRate, options.SampleRate));
        }

        if (profile.FrameSize != options.FrameSize)
        {
            problems.Add(Format(AudioPipelineBuilderConstants.NoiseProfileFrameSizeMessage, profile.FrameSize, options.FrameSize));
        }

        if (profile.Hop != options.Hop)
        {
            problems.Add(Format(AudioPipelineBuilderConstants.NoiseProfileHopMessage, profile.Hop, options.Hop));
        }

        int expectedBins = options.FrameSize / 2 + 1;
        if (profile.Magnitudes.Length != expectedBins)
        {
            problems.Add(Format(AudioPipelineBuilderConstants.NoiseProfileBinCountMessage, expectedBins, options.FrameSize, profile.Magnitudes.Length));
        }
    }

    private static string Format(string template, params object[] args)
        => string.Format(CultureInfo.InvariantCulture, template, args);

    /// <summary>
    /// Pipeline stage that runs a <see cref="SpectralSubtractor"/> against a fixed noise spectrum.
    /// Calling <see cref="SpectralSubtractor.Process(ReadOnlySpan{float}, double[], IProgress{double}?, CancellationToken, int)"/>
    /// directly keeps the profile explicit, instead of relying on the subtractor's hidden stored profile.
    /// </summary>
    private sealed class ProfiledSubtractionStage : IAudioProcessor
    {
        private readonly SpectralSubtractor _subtractor;
        private readonly double[] _noiseMagnitudes;
        private readonly int _noiseSampleRate;

        public ProfiledSubtractionStage(SpectralSubtractor subtractor, double[] noiseMagnitudes, int noiseSampleRate)
        {
            _subtractor = subtractor;
            _noiseMagnitudes = noiseMagnitudes;
            _noiseSampleRate = noiseSampleRate;
        }

        public float[] Process(float[] samples, int sampleRate)
        {
            ArgumentNullException.ThrowIfNull(samples);

            if (sampleRate != _noiseSampleRate)
            {
                throw new ArgumentException(Format(AudioPipelineBuilderConstants.StageSampleRateMessage, sampleRate, _noiseSampleRate), nameof(sampleRate));
            }

            return _subtractor.Process(samples, _noiseMagnitudes, null, default);
        }

        public void Reset() => _subtractor.ResetSmoothing();
    }
}
