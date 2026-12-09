using Microsoft.Extensions.Logging;

namespace SpectralDenoise.Tests;

/// <summary>
/// Test logger that records every event with its level, event id, formatted message and structured properties.
/// </summary>
internal sealed class CapturingLogger<T> : ILogger<T>
{
    private readonly List<LogEntry> _entries = [];

    public IReadOnlyList<LogEntry> Entries => _entries;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var properties = state is IEnumerable<KeyValuePair<string, object?>> values
            ? values.ToDictionary(kv => kv.Key, kv => kv.Value)
            : new Dictionary<string, object?>();

        _entries.Add(new LogEntry(logLevel, eventId, formatter(state, exception), properties));
    }

    internal sealed record LogEntry(LogLevel Level, EventId EventId, string Message, IReadOnlyDictionary<string, object?> Properties);
}
