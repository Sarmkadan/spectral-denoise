using System;
using System.Text.Json;

namespace SpectralDenoise;

/// <summary>
/// Provides JSON serialization extension methods for <see cref="SpectralSubtractor"/>.
/// </summary>
public static class SpectralSubtractorJsonExtensions
{

    /// <summary>
    /// Serializes this SpectralSubtractor instance to a JSON string.
    /// </summary>
    /// <param name="subtractor">The SpectralSubtractor instance to serialize.</param>
    /// <param name="indented">Whether to format the JSON with indentation for readability.</param>
    /// <returns>A JSON string representation of the SpectralSubtractor configuration.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="subtractor"/> is null.</exception>
    public static string ToJson(this SpectralSubtractor subtractor, bool indented = false)
    {
        ArgumentNullException.ThrowIfNull(subtractor);

        var options = JsonSerializationOptions.GetDefault(indented);
        return JsonSerializer.Serialize(subtractor, options);
    }

    /// <summary>
    /// Deserializes a JSON string to a SpectralSubtractor instance.
    /// </summary>
    /// <param name="json">The JSON string to deserialize.</param>
    /// <returns>The deserialized SpectralSubtractor instance.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is null.</exception>
    /// <exception cref="JsonException">Thrown when the JSON is invalid or cannot be deserialized.</exception>
    /// <exception cref="ArgumentException">Thrown when the deserialized configuration contains invalid values.</exception>
    public static SpectralSubtractor FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        var subtractor = JsonSerializer.Deserialize<SpectralSubtractor>(json, JsonSerializationOptions.GetDefault());

        if (subtractor is null)
        {
            throw new JsonException("Deserialization returned null.");
        }

        // Validate the deserialized instance
        subtractor.EnsureValid();

        return subtractor;
    }

    /// <summary>
    /// Attempts to deserialize a JSON string to a SpectralSubtractor instance.
    /// </summary>
    /// <param name="json">The JSON string to deserialize.</param>
    /// <param name="subtractor">Receives the deserialized instance if successful.</param>
    /// <returns>True if deserialization succeeded and validation passed; otherwise, false.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is null.</exception>
    public static bool TryFromJson(string json, out SpectralSubtractor? subtractor)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            subtractor = JsonSerializer.Deserialize<SpectralSubtractor>(json, JsonSerializationOptions.GetDefault());
            if (subtractor is null)
            {
                return false;
            }

            // Validate the deserialized instance
            subtractor.EnsureValid();
            return true;
        }
        catch (JsonException)
        {
            subtractor = null;
            return false;
        }
        catch (ArgumentException)
        {
            subtractor = null;
            return false;
        }
    }
}