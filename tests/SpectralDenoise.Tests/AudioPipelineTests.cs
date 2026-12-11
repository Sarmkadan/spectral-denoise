using SpectralDenoise;
using Xunit;

namespace SpectralDenoise.Tests;

public class AudioPipelineTests
{
    private const int SampleRate = 44_100;

    [Fact]
    public void Constructor_WithNullProcessors_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new AudioPipeline((IAudioProcessor[])null!));
    }

    [Fact]
    public void Constructor_WithEmptyProcessors_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new AudioPipeline(Array.Empty<IAudioProcessor>()));
    }

    [Fact]
    public void Constructor_WithNullProcessor_ThrowsArgumentException()
    {
        IAudioProcessor[] processors = [new TaggingProcessor(1), null!];

        Assert.ThrowsAny<ArgumentException>(() => new AudioPipeline(processors));
    }

    [Fact]
    public void Process_AppliesProcessorsInDeclaredOrder()
    {
        var pipeline = new AudioPipeline(
            new TaggingProcessor(10),
            new TaggingProcessor(20),
            new TaggingProcessor(30));

        float[] result = pipeline.Process([1, 2], SampleRate);

        Assert.Equal(new float[] { 1, 2, 10, 20, 30 }, result);
    }

    [Fact]
    public void Process_WithSingleProcessor_BehavesLikeProcessor()
    {
        var processor = new TaggingProcessor(42);
        var pipeline = new AudioPipeline(processor);
        float[] samples = [3, 6, 9];

        float[] expected = processor.Process(samples, SampleRate);
        float[] actual = pipeline.Process(samples, SampleRate);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void NamedConstructor_StoresNameWithoutAffectingProcessing()
    {
        const string name = "Tagged pipeline";
        IAudioProcessor[] processors = [new TaggingProcessor(7), new TaggingProcessor(8)];
        var namedPipeline = new AudioPipeline(name, processors);
        var unnamedPipeline = new AudioPipeline(processors);
        float[] samples = [1, 2, 3];

        float[] namedResult = namedPipeline.Process(samples, SampleRate);
        float[] unnamedResult = unnamedPipeline.Process(samples, SampleRate);

        Assert.Equal(name, namedPipeline.Name);
        Assert.Equal(unnamedResult, namedResult);
    }

    [Fact]
    public void OptionsConstructor_WithValidOptions_ExposesOptionsAndProcessesInOrder()
    {
        var options = PipelineOptions.Default;
        var pipeline = new AudioPipeline(options, new TaggingProcessor(1), new TaggingProcessor(2));

        float[] result = pipeline.Process([0], SampleRate);

        Assert.Equal(options, pipeline.Options);
        Assert.Equal(new float[] { 0, 1, 2 }, result);
    }

    [Fact]
    public void OptionsConstructor_WithInvalidOptions_ThrowsInvalidPipelineOptionsException()
    {
        var options = PipelineOptions.Default with { SampleRate = 0 };

        var exception = Assert.Throws<InvalidPipelineOptionsException>(
            () => new AudioPipeline(options, new TaggingProcessor(1)));

        Assert.Single(exception.Errors);
        Assert.Contains("SampleRate", exception.Errors[0]);
    }

    [Fact]
    public void OptionsConstructor_WithSeveralInvalidOptions_ReportsAllViolations()
    {
        var options = new PipelineOptions(0, 1000, 2000, 0.5, 1.0);

        var exception = Assert.Throws<InvalidPipelineOptionsException>(
            () => new AudioPipeline(options, "named", new TaggingProcessor(1)));

        Assert.Equal(5, exception.Errors.Count);
    }

    [Fact]
    public void OptionsConstructor_WithNoProcessors_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new AudioPipeline(PipelineOptions.Default));
    }

    [Fact]
    public void LegacyConstructors_WithoutOptions_LeaveOptionsNull()
    {
        var pipeline = new AudioPipeline(new TaggingProcessor(1));

        Assert.Null(pipeline.Options);
    }

    [Fact]
    public void Then_OnPipelineWithOptions_PreservesOptions()
    {
        var options = PipelineOptions.Default;
        var pipeline = new AudioPipeline(options, new TaggingProcessor(1));

        var extended = pipeline.Then(new TaggingProcessor(2));

        Assert.Equal(options, extended.Options);
        Assert.Equal(2, extended.Processors.Count);
    }

    [Fact]
    public void Then_OnPipelineWithoutOptions_LeavesOptionsNull()
    {
        var pipeline = new AudioPipeline(new TaggingProcessor(1));

        var extended = pipeline.Then(new TaggingProcessor(2));

        Assert.Null(extended.Options);
    }

    [Fact]
    public void Process_ProcessorThrows_ThrowsProcessingExceptionNamingStage()
    {
        var inner = new InvalidOperationException("kaboom");
        var pipeline = new AudioPipeline(new TaggingProcessor(1), new ThrowingProcessor(inner));

        var ex = Assert.Throws<ProcessingException>(() => pipeline.Process([1, 2], SampleRate));

        Assert.Equal(nameof(ThrowingProcessor), ex.Stage);
        Assert.Contains(nameof(ThrowingProcessor), ex.Message);
        Assert.Contains("kaboom", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void Process_ProcessorThrowsDenoiseException_RethrownUnchanged()
    {
        var original = new AudioFormatException("read", "bad format");
        var pipeline = new AudioPipeline(new ThrowingProcessor(original));

        var ex = Assert.Throws<AudioFormatException>(() => pipeline.Process([1], SampleRate));

        Assert.Same(original, ex);
    }

    [Fact]
    public void OnProcessorCompleted_FiresOnceForEachStageInOrder()
    {
        var calls = new List<(string Name, int Index)>();
        var pipeline = new AudioPipeline(new TaggingProcessor(1), new TaggingProcessor(2), new TaggingProcessor(3))
        {
            OnProcessorCompleted = (name, index, _) => calls.Add((name, index)),
        };

        pipeline.Process([0], SampleRate);

        Assert.Equal(new[] { 0, 1, 2 }, calls.Select(c => c.Index));
        Assert.All(calls, c => Assert.Equal(nameof(TaggingProcessor), c.Name));
    }

    [Fact]
    public void Reset_CallsResetOnEveryProcessor()
    {
        var first = new RecordingProcessor();
        var second = new RecordingProcessor();
        var pipeline = new AudioPipeline(first, second);

        pipeline.Reset();

        Assert.Equal(1, first.ResetCount);
        Assert.Equal(1, second.ResetCount);
    }

    [Fact]
    public void ProcessFile_ReaderThrowsDenoiseException_RethrownUnchangedWithoutWriting()
    {
        var original = new AudioFormatException("read", "bad header");
        var writer = new FakeWriter();
        var pipeline = new AudioPipeline(new TaggingProcessor(1));

        var ex = Assert.Throws<AudioFormatException>(() =>
            pipeline.ProcessFile("in.wav", "out.wav", new FakeReader(original), writer));

        Assert.Same(original, ex);
        Assert.Equal(0, writer.CallCount);
    }

    [Fact]
    public void ProcessFile_ReaderFails_ProcessorAndWriterNotCalled()
    {
        var processor = new RecordingProcessor();
        var writer = new FakeWriter();
        var pipeline = new AudioPipeline(processor);

        Assert.Throws<ProcessingException>(() =>
            pipeline.ProcessFile("in.wav", "out.wav", new FakeReader(new FileNotFoundException("missing", "in.wav")), writer));

        Assert.Equal(0, processor.ProcessCount);
        Assert.Equal(0, writer.CallCount);
    }

    [Fact]
    public void ProcessFile_EmptyInput_ProcessorAndWriterNotCalled()
    {
        var processor = new RecordingProcessor();
        var writer = new FakeWriter();
        var pipeline = new AudioPipeline(processor);

        Assert.Throws<AudioFormatException>(() =>
            pipeline.ProcessFile("in.wav", "out.wav", new FakeReader(([], SampleRate)), writer));

        Assert.Equal(0, processor.ProcessCount);
        Assert.Equal(0, writer.CallCount);
    }

    [Fact]
    public void ProcessFile_WriterThrowsDenoiseException_RethrownUnchanged()
    {
        var original = new AudioFormatException("write", "unsupported output");
        var pipeline = new AudioPipeline(new TaggingProcessor(1));

        var ex = Assert.Throws<AudioFormatException>(() =>
            pipeline.ProcessFile("in.wav", "out.wav", new FakeReader(([1], SampleRate)), new FakeWriter(original)));

        Assert.Same(original, ex);
    }

    [Fact]
    public void ProcessFile_ReadsProcessesAndWritesMono()
    {
        var reader = new FakeReader(([1, 2], SampleRate));
        var writer = new FakeWriter();
        var pipeline = new AudioPipeline(new TaggingProcessor(9));

        pipeline.ProcessFile("in.wav", "out.wav", reader, writer);

        Assert.Equal("in.wav", reader.LastPath);
        Assert.Equal("out.wav", writer.LastPath);
        Assert.Equal(SampleRate, writer.LastSampleRate);
        Assert.Equal(new float[] { 1, 2, 9 }, writer.LastSamples);
    }

    [Fact]
    public void ProcessFile_ReaderThrowsInvalidData_ThrowsAudioFormatExceptionAtReadStage()
    {
        var inner = new InvalidDataException("Missing RIFF header.");
        var pipeline = new AudioPipeline(new TaggingProcessor(1));

        var ex = Assert.Throws<AudioFormatException>(() =>
            pipeline.ProcessFile("in.wav", "out.wav", new FakeReader(inner), new FakeWriter()));

        Assert.Equal("read", ex.Stage);
        Assert.Contains("Stage 'read' failed", ex.Message);
        Assert.Contains("Missing RIFF header.", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void ProcessFile_ReaderThrowsFormatException_ThrowsAudioFormatException()
    {
        var inner = new FormatException("unsupported bits per sample 24");
        var pipeline = new AudioPipeline(new TaggingProcessor(1));

        var ex = Assert.Throws<AudioFormatException>(() =>
            pipeline.ProcessFile("in.wav", "out.wav", new FakeReader(inner), new FakeWriter()));

        Assert.Equal("read", ex.Stage);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void ProcessFile_ReaderThrowsFileNotFound_ThrowsProcessingExceptionAtReadStage()
    {
        var inner = new FileNotFoundException("missing", "in.wav");
        var pipeline = new AudioPipeline(new TaggingProcessor(1));

        var ex = Assert.Throws<ProcessingException>(() =>
            pipeline.ProcessFile("in.wav", "out.wav", new FakeReader(inner), new FakeWriter()));

        Assert.Equal("read", ex.Stage);
        Assert.Contains("Stage 'read' failed", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void ProcessFile_EmptyInput_ThrowsAudioFormatException()
    {
        var pipeline = new AudioPipeline(new TaggingProcessor(1));

        var ex = Assert.Throws<AudioFormatException>(() =>
            pipeline.ProcessFile("in.wav", "out.wav", new FakeReader(([], SampleRate)), new FakeWriter()));

        Assert.Equal("read", ex.Stage);
        Assert.Contains("no audio samples", ex.Message);
    }

    [Fact]
    public void ProcessFile_ProcessorThrows_ThrowsProcessingExceptionWithProcessorStage()
    {
        var inner = new InvalidOperationException("no noise profile");
        var writer = new FakeWriter();
        var pipeline = new AudioPipeline(new ThrowingProcessor(inner));

        var ex = Assert.Throws<ProcessingException>(() =>
            pipeline.ProcessFile("in.wav", "out.wav", new FakeReader(([1], SampleRate)), writer));

        Assert.Equal(nameof(ThrowingProcessor), ex.Stage);
        Assert.Same(inner, ex.InnerException);
        Assert.Null(writer.LastPath);
    }

    [Fact]
    public void ProcessFile_WriterThrows_ThrowsProcessingExceptionAtWriteStage()
    {
        var inner = new IOException("disk full");
        var pipeline = new AudioPipeline(new TaggingProcessor(1));

        var ex = Assert.Throws<ProcessingException>(() =>
            pipeline.ProcessFile("in.wav", "out.wav", new FakeReader(([1], SampleRate)), new FakeWriter(inner)));

        Assert.Equal("write", ex.Stage);
        Assert.Contains("Stage 'write' failed", ex.Message);
        Assert.Contains("disk full", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void ProcessFile_NullPath_ThrowsArgumentNullException()
    {
        var pipeline = new AudioPipeline(new TaggingProcessor(1));

        Assert.Throws<ArgumentNullException>(() =>
            pipeline.ProcessFile(null!, "out.wav", new FakeReader(([1], SampleRate)), new FakeWriter()));
    }

    [Fact]
    public void ProcessFile_RealWavGarbage_ThrowsAudioFormatExceptionAtReadStage()
    {
        string dir = Path.Combine(Path.GetTempPath(), "spectral-denoise-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string input = Path.Combine(dir, "garbage.wav");
            File.WriteAllBytes(input, new byte[] { 1, 2, 3 });
            var pipeline = new AudioPipeline(new TaggingProcessor(1));

            var ex = Assert.Throws<AudioFormatException>(() =>
                pipeline.ProcessFile(input, Path.Combine(dir, "out.wav"), new WavFile(), new WavFile()));

            Assert.Equal("read", ex.Stage);
            Assert.Contains("Stage 'read' failed", ex.Message);
            Assert.NotNull(ex.InnerException);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private sealed class ThrowingProcessor(Exception exception) : IAudioProcessor
    {
        public float[] Process(float[] samples, int sampleRate) => throw exception;

        public void Reset()
        {
        }
    }

    private sealed class FakeReader : IAudioFileReader
    {
        private readonly (float[] samples, int sampleRate)? _result;
        private readonly Exception? _exception;

        public FakeReader((float[] samples, int sampleRate) result) => _result = result;

        public FakeReader(Exception exception) => _exception = exception;

        public string? LastPath { get; private set; }

        public IEnumerable<(float[] samples, int sampleRate, bool isLastBlock)> ReadMonoStream(string path, int blockSize = 8192, IProgress<double>? progress = null)
            => throw new NotSupportedException();

        public (float[] samples, int sampleRate) ReadMono(string path)
        {
            LastPath = path;
            if (_exception != null)
                throw _exception;
            return _result!.Value;
        }

        public (float[] left, float[] right, int sampleRate) ReadStereo(string path)
            => throw new NotSupportedException();
    }

    private sealed class FakeWriter(Exception? exception = null) : IAudioFileWriter
    {
        public string? LastPath { get; private set; }
        public float[]? LastSamples { get; private set; }
        public int LastSampleRate { get; private set; }
        public int CallCount { get; private set; }

        public void WriteMono(string path, float[] samples, int sampleRate)
        {
            CallCount++;
            if (exception != null)
                throw exception;
            LastPath = path;
            LastSamples = samples;
            LastSampleRate = sampleRate;
        }

        public void WriteStereo(string path, float[] left, float[] right, int sampleRate)
            => throw new NotSupportedException();
    }

    private sealed class RecordingProcessor : IAudioProcessor
    {
        public int ProcessCount { get; private set; }
        public int ResetCount { get; private set; }

        public float[] Process(float[] samples, int sampleRate)
        {
            ProcessCount++;
            return samples;
        }

        public void Reset() => ResetCount++;
    }

    private sealed class TaggingProcessor(float tag) : IAudioProcessor
    {
        public float[] Process(float[] samples, int sampleRate)
        {
            var tagged = new float[samples.Length + 1];
            samples.CopyTo(tagged, 0);
            tagged[^1] = tag;
            return tagged;
        }

        public void Reset()
        {
        }
    }
}
