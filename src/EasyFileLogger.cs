using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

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

        public IDisposable BeginScope<TState>(TState state)
#if !NET6_0
            where TState : notnull
#endif
            =>
            _provider.ScopeProvider.Push(state);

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

            if (state is IEnumerable<KeyValuePair<string, object?>> properties)
            {
                log.Properties = new Dictionary<string, JsonElement>();
                foreach (var property in properties)
                {
                    if (property.Key == "{OriginalFormat}")
                        log.MessageTemplate = property.Value?.ToString();
                    else
                        log.Properties[property.Key] = SerializeValue(property.Value);
                }
                if (log.Properties.Count == 0)
                    log.Properties = null;
            }

            var scopes = new List<object>();
            _provider.ScopeProvider.ForEachScope((scope, list) =>
            {
                if (scope is IEnumerable<KeyValuePair<string, object?>> values)
                {
                    var fields = new Dictionary<string, JsonElement>();
                    foreach (var value in values)
                        fields[value.Key] = SerializeValue(value.Value);
                    list.Add(fields);
                }
                else
                    list.Add(scope?.ToString() ?? "");
            }, scopes);
            if (scopes.Count > 0)
                log.Scopes = scopes;

            var activity = Activity.Current;
            if (activity?.IdFormat == ActivityIdFormat.W3C)
            {
                log.TraceId = activity.TraceId.ToString();
                log.SpanId = activity.SpanId.ToString();
                if (activity.ParentSpanId != default)
                    log.ParentSpanId = activity.ParentSpanId.ToString();
            }

            string formatted = _provider.Options.UseJsonFormat
                ? JsonSerializer.Serialize(log, new JsonSerializerOptions { WriteIndented = false })
                : log.ToPrettyString(_provider.Options.UseCompactFormat);

            _provider.Enqueue(formatted);
        }

        private static JsonElement SerializeValue(object? value)
        {
            try
            {
                return JsonSerializer.SerializeToElement(value, value?.GetType() ?? typeof(object));
            }
            catch (Exception ex) when (ex is JsonException || ex is NotSupportedException)
            {
                return JsonSerializer.SerializeToElement(value?.ToString());
            }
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
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public string? MessageTemplate { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public Dictionary<string, JsonElement>? Properties { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public List<object>? Scopes { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public string? TraceId { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public string? SpanId { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public string? ParentSpanId { get; set; }

            public string ToPrettyString(bool compact = false)
            {
                var context = Scopes == null ? "" : $" Scopes: {JsonSerializer.Serialize(Scopes)}";
                if (TraceId != null)
                    context += $" TraceId: {TraceId} SpanId: {SpanId}";
                if (compact)
                {
                    return $"[{Timestamp}] [{Level,-11}] [{Category}] {Message}{context}";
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
                if (context.Length > 0)
                    sb.AppendLine($"Context:   {context.TrimStart()}");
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
