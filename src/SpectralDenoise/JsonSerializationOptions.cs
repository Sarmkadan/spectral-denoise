using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace SpectralDenoise;

/// <summary>
/// Provides shared JSON serializer options for consistent serialization across the library.
/// Ensures culture-invariant number formatting, camelCase property naming, and type metadata resolution.
/// </summary>
public static class JsonSerializationOptions
{
    /// <summary>
    /// Gets the default JSON serializer options used throughout the library.
    /// Uses camelCase property naming, culture-invariant number formatting, ignores null values,
    /// and includes type metadata for proper polymorphic deserialization.
    /// </summary>
    /// <param name="indented">Whether to format the JSON with indentation for readability.</param>
    /// <returns>A configured JsonSerializerOptions instance.</returns>
    public static JsonSerializerOptions GetDefault(bool indented = false)
    {
        return new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = indented,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver()
        };
    }
}