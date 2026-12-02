using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace SkyWebFramework.Logging
{
    public class EasyFileLoggerProvider : ILoggerProvider, ISupportExternalScope, IAsyncDisposable
    {
        private readonly Channel<string> _channel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
        {
            SingleWriter = false,
            SingleReader = true
        });
        private readonly Task _background;
        private readonly object _disposeLock = new();
        private Task? _disposeTask;
        private StreamWriter? _writer;
        private IExternalScopeProvider _scopeProvider = new LoggerExternalScopeProvider();
        public EasyFileLoggerOptions Options { get; }

        public EasyFileLoggerProvider(Action<EasyFileLoggerOptions>? configure)
        {
            Options = new EasyFileLoggerOptions();
            configure?.Invoke(Options);
            if (Options.KeepFiles < 0)
                throw new ArgumentOutOfRangeException(nameof(Options.KeepFiles));
            if (Options.MaxFileSizeBytes <= 0)
                throw new ArgumentOutOfRangeException(nameof(Options.MaxFileSizeBytes));
            var directory = Path.GetDirectoryName(Options.Path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            OpenLogFile();
            _background = Task.Run(ProcessQueueAsync);
        }

        public ILogger CreateLogger(string categoryName) => new EasyFileLogger(categoryName, this);

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) =>
            _scopeProvider = scopeProvider ?? throw new ArgumentNullException(nameof(scopeProvider));

        internal IExternalScopeProvider ScopeProvider => _scopeProvider;

        private void OpenLogFile()
        {
            _writer = new StreamWriter(new FileStream(Options.Path, FileMode.Append, FileAccess.Write, FileShare.Read))
            {
                AutoFlush = true
            };
        }

        public void Enqueue(string line)
        {
            if (!_channel.Writer.TryWrite(line))
                throw new InvalidOperationException("The file logger is stopped or has failed.");
        }

        private async Task ProcessQueueAsync()
        {
            try
            {
                await foreach (var item in _channel.Reader.ReadAllAsync().ConfigureAwait(false))
                {
                    _writer!.WriteLine(item);
                    RotateIfNeeded();
                }
            }
            catch (Exception ex)
            {
                _channel.Writer.TryComplete(ex);
                throw;
            }
        }

        private void RotateIfNeeded()
        {
            if (new FileInfo(Options.Path).Length <= Options.MaxFileSizeBytes)
                return;

            _writer!.Dispose();
            _writer = null;
            try
            {
                var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
                var directory = Path.GetDirectoryName(Options.Path);
                if (string.IsNullOrEmpty(directory))
                    directory = ".";
                var namePattern = new Regex("^" + Regex.Escape(Path.GetFileName(Options.Path) + "." + stamp) +
                    @"(?:_(?<suffix>\d{6,}))?(?:\.gz)?$", RegexOptions.CultureInvariant);
                var existing = Directory.EnumerateFiles(directory)
                    .Select(path => namePattern.Match(Path.GetFileName(path)))
                    .Where(match => match.Success)
                    .ToList();
                var suffix = existing.Count == 0 ? -1 : existing.Max(match =>
                    match.Groups["suffix"].Success ? long.Parse(match.Groups["suffix"].Value) : 0);
                var rotatedPath = suffix < 0
                    ? $"{Options.Path}.{stamp}"
                    : $"{Options.Path}.{stamp}_{suffix + 1:D6}";

                File.Move(Options.Path, rotatedPath);
                if (Options.CompressOldLogs)
                    CompressLogFile(rotatedPath);
                CleanupOldFiles();
            }
            finally
            {
                OpenLogFile();
            }
        }

        private void CompressLogFile(string filePath)
        {
            var compressedPath = filePath + ".gz";
            var temporaryPath = compressedPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var original = File.OpenRead(filePath))
                using (var compressed = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var gzip = new GZipStream(compressed, Options.CompressionLevel))
                    original.CopyTo(gzip);

                File.Move(temporaryPath, compressedPath);
                File.Delete(filePath);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        private void CleanupOldFiles()
        {
            var directory = Path.GetDirectoryName(Options.Path);
            if (string.IsNullOrEmpty(directory))
                directory = ".";
            var baseName = Path.GetFileName(Options.Path);
            var pattern = new Regex("^" + Regex.Escape(baseName) +
                @"\.(?<rotation>\d{8}_\d{6}(?:_\d{6,})?)(?:\.gz)?$", RegexOptions.CultureInvariant);
            var groups = Directory.EnumerateFiles(directory)
                .Select(path => new { Path = path, Match = pattern.Match(Path.GetFileName(path)) })
                .Where(file => file.Match.Success)
                .GroupBy(file => file.Match.Groups["rotation"].Value)
                .OrderByDescending(group => group.Key, StringComparer.Ordinal)
                .Skip(Options.KeepFiles);

            foreach (var group in groups)
                foreach (var file in group)
                    File.Delete(file.Path);
        }

        public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

        public ValueTask DisposeAsync()
        {
            lock (_disposeLock)
            {
                if (_disposeTask == null)
                {
                    _channel.Writer.TryComplete();
                    _disposeTask = DrainAndCloseAsync();
                }
                return new ValueTask(_disposeTask);
            }
        }

        private async Task DrainAndCloseAsync()
        {
            try
            {
                await _background.ConfigureAwait(false);
            }
            finally
            {
                _writer?.Dispose();
                _writer = null;
            }
        }
    }
}
