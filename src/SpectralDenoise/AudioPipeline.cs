using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SpectralDenoise;

/// <summary>
/// Represents a chain of audio processors that can be applied sequentially to audio data.
/// </summary>
public sealed class AudioPipeline : IAudioProcessor
{
    private readonly IAudioProcessor[] _processors;
    private readonly string? _name;
    private readonly ILogger<AudioPipeline> _logger;

    /// <summary>
    /// Initializes a new audio processing pipeline.
    /// </summary>
    /// <param name="processors">Array of audio processors to chain together. Processors are applied in order.</param>
    /// <exception cref="ArgumentNullException">Thrown when processors array is null.</exception>
    /// <exception cref="ArgumentException">Thrown when processors array is empty or contains null processors.</exception>
    public AudioPipeline(params IAudioProcessor[] processors)
        : this(NullLogger<AudioPipeline>.Instance, (PipelineOptions?)null, (string?)null, processors)
    {
    }

    /// <summary>
    /// Initializes a new audio processing pipeline with a descriptive name.
    /// </summary>
    /// <param name="name">Optional descriptive name for the pipeline (useful for debugging).</param>
    /// <param name="processors">Array of audio processors to chain together. Processors are applied in order.</param>
    /// <exception cref="ArgumentNullException">Thrown when processors array is null.</exception>
    /// <exception cref="ArgumentException">Thrown when processors array is empty or contains null processors.</exception>
    public AudioPipeline(string? name, params IAudioProcessor[] processors)
        : this(NullLogger<AudioPipeline>.Instance, (PipelineOptions?)null, name, processors)
    {
    }

    /// <summary>
    /// Initializes a new audio processing pipeline with validated options.
    /// </summary>
    /// <param name="options">Pipeline options, checked against every rule before the pipeline is created.</param>
    /// <param name="processors">Array of audio processors to chain together. Processors are applied in order.</param>
    /// <exception cref="InvalidPipelineOptionsException">Thrown when one or more option rules are violated; lists all of them.</exception>
    /// <exception cref="ArgumentNullException">Thrown when processors array is null.</exception>
    /// <exception cref="ArgumentException">Thrown when processors array is empty or contains null processors.</exception>
    public AudioPipeline(PipelineOptions options, params IAudioProcessor[] processors)
        : this(NullLogger<AudioPipeline>.Instance, options, (string?)null, processors)
    {
    }

    /// <summary>
    /// Initializes a new named audio processing pipeline with validated options.
    /// </summary>
    /// <param name="options">Pipeline options, checked against every rule before the pipeline is created.</param>
    /// <param name="name">Optional descriptive name for the pipeline (useful for debugging).</param>
    /// <param name="processors">Array of audio processors to chain together. Processors are applied in order.</param>
    /// <exception cref="InvalidPipelineOptionsException">Thrown when one or more option rules are violated; lists all of them.</exception>
    /// <exception cref="ArgumentNullException">Thrown when processors array is null.</exception>
    /// <exception cref="ArgumentException">Thrown when processors array is empty or contains null processors.</exception>
    public AudioPipeline(PipelineOptions options, string? name, params IAudioProcessor[] processors)
        : this(NullLogger<AudioPipeline>.Instance, options, name, processors)
    {
    }

    /// <summary>
    /// Initializes a new audio processing pipeline that reports its progress to <paramref name="logger"/>.
    /// </summary>
    /// <param name="logger">Logger for pipeline start/finish (Information), per-stage timing and noise-profile stats (Debug).</param>
    /// <param name="processors">Array of audio processors to chain together. Processors are applied in order.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="logger"/> or processors array is null.</exception>
    /// <exception cref="ArgumentException">Thrown when processors array is empty or contains null processors.</exception>
    public AudioPipeline(ILogger<AudioPipeline> logger, params IAudioProcessor[] processors)
        : this(logger, (PipelineOptions?)null, (string?)null, processors)
    {
    }

    /// <summary>
    /// Initializes a new named audio processing pipeline that reports its progress to <paramref name="logger"/>.
    /// </summary>
    /// <param name="logger">Logger for pipeline start/finish (Information), per-stage timing and noise-profile stats (Debug).</param>
    /// <param name="name">Optional descriptive name for the pipeline (useful for debugging and log output).</param>
    /// <param name="processors">Array of audio processors to chain together. Processors are applied in order.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="logger"/> or processors array is null.</exception>
    /// <exception cref="ArgumentException">Thrown when processors array is empty or contains null processors.</exception>
    public AudioPipeline(ILogger<AudioPipeline> logger, string? name, params IAudioProcessor[] processors)
        : this(logger, (PipelineOptions?)null, name, processors)
    {
    }

    /// <summary>
    /// Initializes a new named audio processing pipeline with validated options that reports its progress to <paramref name="logger"/>.
    /// </summary>
    /// <param name="logger">Logger for pipeline start/finish (Information), per-stage timing and noise-profile stats (Debug).</param>
    /// <param name="options">Pipeline options, checked against every rule before the pipeline is created.</param>
    /// <param name="name">Optional descriptive name for the pipeline (useful for debugging and log output).</param>
    /// <param name="processors">Array of audio processors to chain together. Processors are applied in order.</param>
    /// <exception cref="InvalidPipelineOptionsException">Thrown when one or more option rules are violated; lists all of them.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="logger"/> or processors array is null.</exception>
    /// <exception cref="ArgumentException">Thrown when processors array is empty or contains null processors.</exception>
    public AudioPipeline(ILogger<AudioPipeline> logger, PipelineOptions options, string? name, params IAudioProcessor[] processors)
        : this(logger, (PipelineOptions?)options, name, processors)
    {
    }

    private AudioPipeline(ILogger<AudioPipeline> logger, PipelineOptions? options, string? name, IAudioProcessor[] processors)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(processors);

        if (processors.Length == 0)
            throw new ArgumentException("Pipeline must contain at least one processor.", nameof(processors));

        foreach (var processor in processors)
        {
            ArgumentNullException.ThrowIfNull(processor);
        }

        options?.EnsureValid();

        _logger = logger;
        _processors = processors;
        _name = name;
        Options = options;
    }

    /// <summary>
    /// Gets the validated options this pipeline was created with, or <c>null</c> when it was created without options.
    /// </summary>
    public PipelineOptions? Options { get; }

    /// <summary>
    /// Gets the array of processors in this pipeline.
    /// </summary>
    public IReadOnlyList<IAudioProcessor> Processors => _processors;

    /// <summary>
    /// Gets the optional name of this pipeline.
    /// </summary>
    public string? Name => _name;

    /// <summary>
    /// Gets or sets a callback invoked after each processor completes, with the pipeline name or
    /// processor type name, the zero-based processor index, and the elapsed processing time.
    /// </summary>
    public Action<string, int, TimeSpan>? OnProcessorCompleted { get; set; }

    /// <summary>
    /// Process audio samples through the entire pipeline sequentially.
    /// </summary>
    /// <param name="samples">Input audio signal samples.</param>
    /// <param name="sampleRate">Audio sample rate in Hz.</param>
    /// <returns>Processed audio signal after passing through all pipeline stages.</returns>
    /// <exception cref="ArgumentNullException">Thrown when samples is null.</exception>
    /// <exception cref="ArgumentException">Thrown when samples is empty or sampleRate is not positive.</exception>
    /// <exception cref="ProcessingException">Thrown when a processor fails. <see cref="DenoiseException.Stage"/> is the processor type name; the original exception is the inner exception.</exception>
    public float[] Process(float[] samples, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        ArgumentOutOfRangeException.ThrowIfEqual(samples.Length, 0);

        string pipelineName = _name ?? nameof(AudioPipeline);
        Stopwatch total = Stopwatch.StartNew();
        AudioPipelineLog.PipelineStarted(_logger, pipelineName, samples.Length, sampleRate, _processors.Length);

        float[] current = samples;

        for (int index = 0; index < _processors.Length; index++)
        {
            IAudioProcessor processor = _processors[index];
            string stage = processor.GetType().Name;
            Stopwatch stopwatch = Stopwatch.StartNew();
            try
            {
                current = processor.Process(current, sampleRate);
            }
            catch (Exception ex) when (ex is not DenoiseException)
            {
                throw new ProcessingException(stage, FormatStageMessage(stage, ex), ex);
            }
            stopwatch.Stop();
            AudioPipelineLog.StageCompleted(_logger, index, stage, stopwatch.Elapsed.TotalMilliseconds);
            OnProcessorCompleted?.Invoke(_name ?? stage, index, stopwatch.Elapsed);
        }

        total.Stop();
        AudioPipelineLog.PipelineFinished(_logger, pipelineName, current.Length, total.Elapsed.TotalMilliseconds);

        return current;
    }

    /// <summary>
    /// Logs summary statistics of the noise profile this pipeline's denoising stage is bound to (Debug level).
    /// Statistics are computed only when Debug logging is enabled.
    /// </summary>
    /// <param name="profile">Noise profile whose magnitudes are summarized.</param>
    internal void LogNoiseProfile(NoiseProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (!_logger.IsEnabled(LogLevel.Debug) || profile.Magnitudes.Length == 0)
        {
            return;
        }

        AudioPipelineLog.NoiseProfileStats(
            _logger,
            profile.Magnitudes.Length,
            profile.FrameSize,
            profile.Hop,
            profile.SampleRate,
            profile.Magnitudes.Average(),
            profile.Magnitudes.Max());
    }

    /// <summary>
    /// Gets the logger this pipeline reports to. Used when a derived pipeline keeps the same logging destination.
    /// </summary>
    internal ILogger<AudioPipeline> Logger => _logger;

    /// <summary>
    /// Reads a mono WAV file, runs it through the pipeline, and writes the result as a mono WAV file.
    /// Failures are rethrown as typed exceptions that name the stage (<c>read</c>, a processor type name, or <c>write</c>).
    /// </summary>
    /// <param name="inputPath">Path of the file to read.</param>
    /// <param name="outputPath">Path of the file to write.</param>
    /// <param name="reader">Reader used for the input file.</param>
    /// <param name="writer">Writer used for the output file.</param>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    /// <exception cref="AudioFormatException">Thrown when the input is malformed, in an unsupported format, or contains no samples.</exception>
    /// <exception cref="ProcessingException">Thrown when reading, a processor, or writing fails.</exception>
    public void ProcessFile(string inputPath, string outputPath, IAudioFileReader reader, IAudioFileWriter writer)
    {
        ArgumentNullException.ThrowIfNull(inputPath);
        ArgumentNullException.ThrowIfNull(outputPath);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(writer);

        (float[] samples, int sampleRate) input;
        try
        {
            input = reader.ReadMono(inputPath);
        }
        catch (Exception ex) when (ex is not DenoiseException)
        {
            // Malformed or unsupported content is a format problem; anything else (missing file, I/O) is a processing failure.
            throw ex is FormatException or InvalidDataException
                ? new AudioFormatException(AudioPipelineConstants.ReadStage, FormatStageMessage(AudioPipelineConstants.ReadStage, ex), ex)
                : new ProcessingException(AudioPipelineConstants.ReadStage, FormatStageMessage(AudioPipelineConstants.ReadStage, ex), ex);
        }

        if (input.samples.Length == 0)
        {
            throw new AudioFormatException(AudioPipelineConstants.ReadStage, AudioPipelineConstants.EmptyInputMessage);
        }

        float[] output = Process(input.samples, input.sampleRate);

        try
        {
            writer.WriteMono(outputPath, output, input.sampleRate);
        }
        catch (Exception ex) when (ex is not DenoiseException)
        {
            throw new ProcessingException(AudioPipelineConstants.WriteStage, FormatStageMessage(AudioPipelineConstants.WriteStage, ex), ex);
        }
    }

    private static string FormatStageMessage(string stage, Exception ex)
        => string.Format(System.Globalization.CultureInfo.InvariantCulture, AudioPipelineConstants.StageFailedMessage, stage, ex.Message);

    /// <summary>
    /// Reset all processors in the pipeline.
    /// </summary>
    public void Reset()
    {
        foreach (var processor in _processors)
        {
            processor.Reset();
        }
    }

    /// <summary>
    /// Returns a string representation of this pipeline.
    /// </summary>
    /// <returns>String describing the pipeline and its processors.</returns>
    public override string ToString()
    {
        if (_name != null)
        {
            return $"AudioPipeline '{_name}' with {_processors.Length} processor(s)";
        }

        return $"AudioPipeline with {_processors.Length} processor(s)";
    }
}
