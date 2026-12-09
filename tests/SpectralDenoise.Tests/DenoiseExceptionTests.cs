using System;
using SpectralDenoise;
using Xunit;

namespace SpectralDenoise.Tests;

public class DenoiseExceptionTests
{
    [Fact]
    public void Constructor_WithStageMessageAndInner_StoresAllThree()
    {
        var inner = new InvalidOperationException("boom");

        var ex = new DenoiseException("read", "failed", inner);

        Assert.Equal("read", ex.Stage);
        Assert.Equal("failed", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void Constructor_WithNullStage_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new DenoiseException(null!, "message"));
    }

    [Fact]
    public void AudioFormatException_IsDenoiseException()
    {
        var ex = new AudioFormatException("read", "bad header");

        Assert.IsAssignableFrom<DenoiseException>(ex);
        Assert.Equal("read", ex.Stage);
        Assert.Equal("bad header", ex.Message);
    }

    [Fact]
    public void ProcessingException_IsDenoiseException_AndKeepsInner()
    {
        var inner = new IOException("disk gone");

        var ex = new ProcessingException("write", "could not write", inner);

        Assert.IsAssignableFrom<DenoiseException>(ex);
        Assert.Equal("write", ex.Stage);
        Assert.Same(inner, ex.InnerException);
    }
}
