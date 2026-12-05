using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace SkyWebFramework.Logging
{
    public class EasyFileLoggerProvider : ILoggerProvider, IAsyncDisposable
    {
        private readonly Channel<string> _channel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
        {
            SingleWriter = false,
            SingleReader = true
        });
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _background;
        private readonly object _fileLock = new();
        private StreamWriter? _writer;
        public EasyFileLoggerOptions Options { get; }

        public EasyFileLoggerProvider(Action<EasyFileLoggerOptions>? configure)
        {
            Options = new EasyFileLoggerOptions();
            configure?.Invoke(Options);
            Directory.CreateDirectory(Path.GetDirectoryName(Options.Path) ?? "logs");
            OpenLogFile();
            _background = Task.Run(ProcessQueueAsync);
        }

        public ILogger CreateLogger(string categoryName) => new EasyFileLogger(categoryName, this);

        private void OpenLogFile()
        {
            lock (_fileLock)
            {
                _writer?.Dispose();
                _writer = new StreamWriter(new FileStream(Options.Path, FileMode.Append, FileAccess.Write, FileShare.Read))
                {
                    AutoFlush = true
                };
            }
        }

        public void Enqueue(string line)
        {
            if (!_channel.Writer.TryWrite(line))
            {
                Debug.WriteLine("EasyFileLogger: Failed to enqueue log message.");
            }
        }

        private async Task ProcessQueueAsync()
        {
            try
            {
                await foreach (var item in _channel.Reader.ReadAllAsync(_cts.Token))
                {
                    try
                    {
                        lock (_fileLock)
                        {
                            if (_writer == null)
                                OpenLogFile();

                            _writer?.WriteLine(item);
                            RotateIfNeeded();
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"EasyFileLogger write error: {ex}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Normal on shutdown
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"EasyFileLogger background error: {ex}");
            }
        }

        private void RotateIfNeeded()
        {
            try
            {
                var fi = new FileInfo(Options.Path);
                if (fi.Exists && fi.Length > Options.MaxFileSizeBytes)
                {
                    _writer?.Dispose();
                    var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
                    var newName = $"{Options.Path}.{stamp}";
                    File.Move(Options.Path, newName);

                    // NEW: Compress the rotated file if enabled
                    if (Options.CompressOldLogs)
                    {
                        Task.Run(() => CompressLogFile(newName));
                    }

                    CleanupOldFiles();
                    OpenLogFile();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"EasyFileLogger rotation error: {ex}");
            }
        }

        // NEW: Compress log file to save space
        private void CompressLogFile(string filePath)
        {
            try
            {
                var compressedPath = filePath + ".gz";
                using var originalFileStream = File.OpenRead(filePath);
                using var compressedFileStream = File.Create(compressedPath);
                using var compressor = new GZipStream(compressedFileStream, Options.CompressionLevel);
                originalFileStream.CopyTo(compressor);

                // Delete original file after successful compression
                File.Delete(filePath);

                Debug.WriteLine($"EasyFileLogger: Compressed {filePath} -> {compressedPath}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"EasyFileLogger compression error for {filePath}: {ex}");
            }
        }

        // UPDATED: Cleanup now handles both compressed and uncompressed files
        private void CleanupOldFiles()
        {
            try
            {
                var dir = Path.GetDirectoryName(Options.Path) ?? ".";
                var baseName = Path.GetFileName(Options.Path);

                // Get all log files (both .gz and uncompressed)
                var allLogFiles = Directory.GetFiles(dir, baseName + ".*")
                    .Where(f => !f.EndsWith(".tmp") && !f.EndsWith(".lock")) // Exclude temp files
                    .ToList();

                // Group by base name (without compression extension and timestamp)
                var fileGroups = allLogFiles
                    .Select(f => new
                    {
                        Path = f,
                        BaseName = GetBaseFileName(f),
                        IsCompressed = f.EndsWith(".gz"),
                        CreationTime = File.GetCreationTime(f)
                    })
                    .Where(x => !string.IsNullOrEmpty(x.BaseName))
                    .GroupBy(x => x.BaseName)
                    .OrderByDescending(g => g.Max(x => x.CreationTime))
                    .Skip(Options.KeepFiles)
                    .ToList();

                // Delete oldest files beyond KeepFiles limit
                foreach (var group in fileGroups)
                {
                    foreach (var file in group)
                    {
                        try
                        {
                            File.Delete(file.Path);
                            Debug.WriteLine($"EasyFileLogger: Deleted old log file {file.Path}");
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"EasyFileLogger: Failed to delete {file.Path}: {ex}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"EasyFileLogger cleanup error: {ex}");
            }
        }

        // NEW: Helper to get base filename without timestamp and compression extension
        private string? GetBaseFileName(string filePath)
        {
            var fileName = Path.GetFileName(filePath);
            if (fileName == null) return null;

            // Remove .gz extension if present
            if (fileName.EndsWith(".gz"))
            {
                fileName = fileName[..^3];
            }

            // Find the last dot that separates the timestamp
            var lastDot = fileName.LastIndexOf('.');
            if (lastDot > 0)
            {
                // Check if the part after last dot looks like a timestamp (yyyyMMdd_HHmmss)
                var timestampPart = fileName[(lastDot + 1)..];
                if (timestampPart.Length == 15 && timestampPart.Contains('_'))
                {
                    return fileName[..lastDot];
                }
            }

            return fileName;
        }

        public void Dispose()
        {
            DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            _channel.Writer.Complete();
            try { await _background.ConfigureAwait(false); } catch { }
            lock (_fileLock)
            {
                _writer?.Dispose();
                _writer = null;
            }
            _cts.Dispose();
        }
    }
}
