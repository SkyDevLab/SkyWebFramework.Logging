using Microsoft.Extensions.Logging;
using System;
using System.Text.Json;

namespace SkyWebFramework.Logging
{
    public class EasyFileLogger : ILogger
    {
        private readonly string _category;
        private readonly EasyFileLoggerProvider _provider;

        public EasyFileLogger(string category, EasyFileLoggerProvider provider)
        {
            _category = category;
            _provider = provider;
        }

#if NET7_0_OR_GREATER
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
#else
        public IDisposable? BeginScope<TState>(TState state) => NullScope.Instance;
#endif

        public bool IsEnabled(LogLevel logLevel)
        {
            // Check category-specific levels first (most specific to least specific)
            var matchingRule = _provider.Options.CategoryLevels
                .Where(rule => MatchesCategoryPattern(_category, rule.Key))
                .OrderByDescending(rule => rule.Key.Length) // Longer pattern = more specific
                .FirstOrDefault();

            if (matchingRule.Key != null)
            {
                return logLevel >= matchingRule.Value;
            }

            // Fall back to global minimum level
            return logLevel >= _provider.Options.MinLevel;
        }

        private bool MatchesCategoryPattern(string category, string pattern)
        {
            // Handle wildcard patterns
            if (pattern.EndsWith("*"))
            {
                var prefix = pattern.TrimEnd('*');
                return category.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            }

            // Handle exact matches
            return string.Equals(category, pattern, StringComparison.OrdinalIgnoreCase);
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId,
            TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            var message = formatter(state, exception);
            var log = new LogEntry
            {
                Timestamp = timestamp,
                Level = logLevel.ToString(),
                Category = _category,
                Message = message,
                Exception = exception?.ToString(),
                Machine = Environment.MachineName,
                ThreadId = Environment.CurrentManagedThreadId
            };

            string formatted = _provider.Options.UseJsonFormat
                ? JsonSerializer.Serialize(log, new JsonSerializerOptions { WriteIndented = false })
                : log.ToPrettyString(_provider.Options.UseCompactFormat);

            _provider.Enqueue(formatted);
        }

        private class NullScope : IDisposable
        {
            public static NullScope Instance { get; } = new();
            public void Dispose() { }
        }

        private class LogEntry
        {
            public string Timestamp { get; set; } = "";
            public string Level { get; set; } = "";
            public string Category { get; set; } = "";
            public string Message { get; set; } = "";
            public string? Exception { get; set; }
            public string Machine { get; set; } = "";
            public int ThreadId { get; set; }

            public string ToPrettyString(bool compact = false)
            {
                if (compact)
                {
                    return $"[{Timestamp}] [{Level,-11}] [{Category}] {Message}";
                }

                var separator = new string('-', 90);
                var sb = new System.Text.StringBuilder();
                sb.AppendLine(separator);
                sb.AppendLine($"Time:       {Timestamp}");
                sb.AppendLine($"Level:      {Level}");
                sb.AppendLine($"Category:   {Category}");
                sb.AppendLine($"Machine:    {Machine}");
                sb.AppendLine($"Thread ID:  {ThreadId}");
                sb.AppendLine($"Message:    {Message}");
                if (!string.IsNullOrEmpty(Exception))
                {
                    sb.AppendLine("Exception:");
                    sb.AppendLine(Exception);
                }
                sb.AppendLine(separator);
                return sb.ToString();
            }
        }
    }
}
