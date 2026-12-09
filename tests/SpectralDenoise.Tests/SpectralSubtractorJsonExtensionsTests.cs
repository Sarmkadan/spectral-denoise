using System;
using SpectralDenoise;
using Xunit;

namespace SpectralDenoise.Tests;

/// <summary>
/// Test suite for the SpectralSubtractorJsonExtensions class.
/// </summary>
public class SpectralSubtractorJsonExtensionsTests
{
    private const int FrameSize = 1024;
    private const int Hop = 256;

    /// <summary>
    /// Tests that ToJson returns valid JSON with all properties.
    /// </summary>
    [Fact]
    public void ToJson_WithDefaultSettings_ReturnsValidJson()
    {
        // Arrange
        var sub = new SpectralSubtractor(FrameSize, Hop)
        {
            Alpha = 2.5,
            Beta = 0.03,
            OverSubtractionFactor = 1.5,
            SpectralFloor = 0.05,
            Mode = DenoiseMode.Wiener,
            AttackMs = 10,
            ReleaseMs = 50
        };

        // Act
        var json = sub.ToJson();

        // Assert
        Assert.NotNull(json);
        Assert.NotEmpty(json);
        Assert.Contains("alpha", json);
        Assert.Contains("beta", json);
        Assert.Contains("overSubtractionFactor", json);
        Assert.Contains("spectralFloor", json);
        Assert.Contains("mode", json);
        Assert.Contains("attackMs", json);
        Assert.Contains("releaseMs", json);
    }

    /// <summary>
    /// Tests that ToJson returns formatted JSON when called with indented settings.
    /// </summary>
    [Fact]
    public void ToJson_WithIndentedSettings_ReturnsFormattedJson()
    {
        // Arrange
        var sub = new SpectralSubtractor(FrameSize, Hop);

        // Act
        var json = sub.ToJson(indented: true);

        // Assert
        Assert.NotNull(json);
        Assert.Contains("\n", json); // Should have newlines for formatting
    }

    /// <summary>
    /// Tests that FromJson correctly deserializes a valid JSON string into a SpectralSubtractor instance.
    /// Note: FrameSize and Hop are constructor-only parameters marked with [JsonIgnore],
    /// so they are not serialized and will use default values after deserialization.
    /// </summary>
    [Fact]
    public void FromJson_WithValidJson_ReturnsDeserializedSubtractor()
    {
        // Arrange
        var original = new SpectralSubtractor(FrameSize, Hop)
        {
            Alpha = 2.5,
            Beta = 0.03,
            OverSubtractionFactor = 1.5,
            SpectralFloor = 0.05,
            Mode = DenoiseMode.Wiener,
            AttackMs = 10,
            ReleaseMs = 50
        };
        var json = original.ToJson();

        // Act
        var deserialized = SpectralSubtractorJsonExtensions.FromJson(json);

        // Assert
        Assert.NotNull(deserialized);
        Assert.Equal(original.Alpha, deserialized.Alpha);
        Assert.Equal(original.Beta, deserialized.Beta);
        Assert.Equal(original.OverSubtractionFactor, deserialized.OverSubtractionFactor);
        Assert.Equal(original.SpectralFloor, deserialized.SpectralFloor);
        Assert.Equal(original.Mode, deserialized.Mode);
        Assert.Equal(original.AttackMs, deserialized.AttackMs);
        Assert.Equal(original.ReleaseMs, deserialized.ReleaseMs);
        // FrameSize and Hop are not serialized (JsonIgnore), so they use defaults (1024, 256)
        Assert.Equal(1024, deserialized.FrameSize);
        Assert.Equal(256, deserialized.Hop);
    }

    /// <summary>
    /// Tests that FromJson throws ArgumentNullException when json parameter is null.
    /// </summary>
    [Fact]
    public void FromJson_WithNullJson_ThrowsArgumentNullException()
    {
        // Arrange
        string? json = null;

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => SpectralSubtractorJsonExtensions.FromJson(json!));
    }

    /// <summary>
    /// Tests that FromJson throws JsonException when provided with invalid JSON.
    /// </summary>
    [Fact]
    public void FromJson_WithInvalidJson_ThrowsJsonException()
    {
        // Arrange
        var invalidJson = "{ invalid json";

        // Act & Assert
        Assert.Throws<System.Text.Json.JsonException>(() => SpectralSubtractorJsonExtensions.FromJson(invalidJson));
    }

    /// <summary>
    /// Tests that TryFromJson returns true and a valid subtractor when provided with valid JSON.
    /// Note: FrameSize and Hop are constructor-only parameters marked with [JsonIgnore],
    /// so they are not serialized and will use default values after deserialization.
    /// </summary>
    [Fact]
    public void TryFromJson_WithValidJson_ReturnsTrueAndSubtractor()
    {
        // Arrange
        var original = new SpectralSubtractor(FrameSize, Hop)
        {
            Alpha = 2.5,
            Beta = 0.03,
            OverSubtractionFactor = 1.5,
            SpectralFloor = 0.05,
            Mode = DenoiseMode.Wiener,
            AttackMs = 10,
            ReleaseMs = 50
        };
        var json = original.ToJson();

        // Act
        var result = SpectralSubtractorJsonExtensions.TryFromJson(json, out var subtractor);

        // Assert
        Assert.True(result);
        Assert.NotNull(subtractor);
        Assert.Equal(original.Alpha, subtractor!.Alpha);
        Assert.Equal(original.Beta, subtractor.Beta);
        Assert.Equal(original.OverSubtractionFactor, subtractor.OverSubtractionFactor);
        Assert.Equal(original.SpectralFloor, subtractor.SpectralFloor);
        Assert.Equal(original.Mode, subtractor.Mode);
        Assert.Equal(original.AttackMs, subtractor.AttackMs);
        Assert.Equal(original.ReleaseMs, subtractor.ReleaseMs);
        // FrameSize and Hop are not serialized (JsonIgnore), so they use defaults (1024, 256)
        Assert.Equal(1024, subtractor.FrameSize);
        Assert.Equal(256, subtractor.Hop);
    }

    /// <summary>
    /// Tests that TryFromJson returns false and null when provided with invalid JSON.
    /// </summary>
    [Fact]
    public void TryFromJson_WithInvalidJson_ReturnsFalseAndNull()
    {
        // Arrange
        var invalidJson = "{ invalid json";

        // Act
        var result = SpectralSubtractorJsonExtensions.TryFromJson(invalidJson, out var subtractor);

        // Assert
        Assert.False(result);
        Assert.Null(subtractor);
    }

    /// <summary>
    /// Tests that TryFromJson throws ArgumentNullException when json parameter is null.
    /// </summary>
    [Fact]
    public void TryFromJson_WithNullJson_ThrowsArgumentNullException()
    {
        // Arrange
        string? json = null;

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => SpectralSubtractorJsonExtensions.TryFromJson(json!, out _));
    }

    /// <summary>
    /// Tests that round-trip serialization preserves all serializable properties.
    /// Note: FrameSize and Hop are constructor-only parameters marked with [JsonIgnore],
    /// so they are not serialized and will use default values after deserialization.
    /// </summary>
    [Fact]
    public void RoundTripSerialization_PreservesAllSerializableProperties()
    {
        // Arrange
        var original = new SpectralSubtractor(2048, 512)
        {
            Alpha = 3.0,
            Beta = 0.01,
            OverSubtractionFactor = 2.0,
            SpectralFloor = 0.1,
            Mode = DenoiseMode.SpectralSubtraction,
            AttackMs = 5,
            ReleaseMs = 25
        };

        // Act
        var json = original.ToJson();
        var deserialized = SpectralSubtractorJsonExtensions.FromJson(json);

        // Assert - only serializable properties are preserved
        Assert.Equal(original.Alpha, deserialized.Alpha);
        Assert.Equal(original.Beta, deserialized.Beta);
        Assert.Equal(original.OverSubtractionFactor, deserialized.OverSubtractionFactor);
        Assert.Equal(original.SpectralFloor, deserialized.SpectralFloor);
        Assert.Equal(original.Mode, deserialized.Mode);
        Assert.Equal(original.AttackMs, deserialized.AttackMs);
        Assert.Equal(original.ReleaseMs, deserialized.ReleaseMs);
        // FrameSize and Hop are not serialized (JsonIgnore), so they use defaults (1024, 256)
        Assert.Equal(1024, deserialized.FrameSize);
        Assert.Equal(256, deserialized.Hop);
    }

    /// <summary>
    /// Tests that round-trip serialization with TryFromJson preserves all serializable properties.
    /// Note: FrameSize and Hop are constructor-only parameters marked with [JsonIgnore],
    /// so they are not serialized and will use default values after deserialization.
    /// </summary>
    [Fact]
    public void RoundTripSerialization_WithTryFromJson_PreservesAllSerializableProperties()
    {
        // Arrange
        var original = new SpectralSubtractor(2048, 512)
        {
            Alpha = 3.0,
            Beta = 0.01,
            OverSubtractionFactor = 2.0,
            SpectralFloor = 0.1,
            Mode = DenoiseMode.SpectralSubtraction,
            AttackMs = 5,
            ReleaseMs = 25
        };

        // Act
        var json = original.ToJson();
        var result = SpectralSubtractorJsonExtensions.TryFromJson(json, out var deserialized);

        // Assert - only serializable properties are preserved
        Assert.True(result);
        Assert.NotNull(deserialized);
        Assert.Equal(original.Alpha, deserialized!.Alpha);
        Assert.Equal(original.Beta, deserialized.Beta);
        Assert.Equal(original.OverSubtractionFactor, deserialized.OverSubtractionFactor);
        Assert.Equal(original.SpectralFloor, deserialized.SpectralFloor);
        Assert.Equal(original.Mode, deserialized.Mode);
        Assert.Equal(original.AttackMs, deserialized.AttackMs);
        Assert.Equal(original.ReleaseMs, deserialized.ReleaseMs);
        // FrameSize and Hop are not serialized (JsonIgnore), so they use defaults (1024, 256)
        Assert.Equal(1024, deserialized.FrameSize);
        Assert.Equal(256, deserialized.Hop);
    }

    /// <summary>
    /// Tests that properties are correctly serialized to camelCase.
    /// </summary>
    [Fact]
    public void Properties_AreCorrectlySerializedToCamelCase()
    {
        // Arrange
        var original = new SpectralSubtractor(FrameSize, Hop)
        {
            Alpha = 2.5,
            Beta = 0.03,
            OverSubtractionFactor = 1.5,
            SpectralFloor = 0.05,
            Mode = DenoiseMode.Wiener,
            AttackMs = 10,
            ReleaseMs = 50
        };
        var json = original.ToJson();

        // Assert - verify camelCase property names in JSON
        Assert.Contains("alpha", json);
        Assert.Contains("beta", json);
        Assert.Contains("overSubtractionFactor", json);
        Assert.Contains("spectralFloor", json);
        Assert.Contains("mode", json);
        Assert.Contains("attackMs", json);
        Assert.Contains("releaseMs", json);
        // FrameSize and Hop should be ignored (JsonIgnore)
        Assert.DoesNotContain("frameSize", json);
        Assert.DoesNotContain("hop", json);
    }

    /// <summary>
    /// Tests that deserialized subtractor can be used for processing.
    /// </summary>
    [Fact]
    public void DeserializedSubtractor_CanProcessAudio()
    {
        // Arrange
        var original = new SpectralSubtractor(FrameSize, Hop)
        {
            Alpha = 2.5,
            SpectralFloor = 0.05,
            Mode = DenoiseMode.Wiener
        };
        var json = original.ToJson();
        var deserialized = SpectralSubtractorJsonExtensions.FromJson(json);

        var signal = new float[FrameSize * 4];
        var rnd = new Random(42);
        for (int i = 0; i < signal.Length; i++)
            signal[i] = (float)(rnd.NextDouble() * 2 - 1);

        var noiseProfile = deserialized.EstimateNoiseProfile(signal);

        // Act
        var output = deserialized.Process(signal, noiseProfile);

        // Assert
        Assert.Equal(signal.Length, output.Length);
    }
}
