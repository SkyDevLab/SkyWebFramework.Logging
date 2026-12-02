using Microsoft.Extensions.Logging;
using System.Collections.Generic;
using System.IO.Compression;

namespace SkyWebFramework.Logging
{
    public class EasyFileLoggerOptions
    {
        public string Path { get; set; } = "logs/easy.log";
        public long MaxFileSizeBytes { get; set; } = 5 * 1024 * 1024; // 5 MB
        public LogLevel MinLevel { get; set; } = LogLevel.Information;
        public int KeepFiles { get; set; } = 5;
        public bool UseJsonFormat { get; set; } = false;
        public bool UseCompactFormat { get; set; } = false;

        // NEW: Smart category filtering
        public Dictionary<string, LogLevel> CategoryLevels { get; set; } = new();

        // NEW: Log compression
        public bool CompressOldLogs { get; set; } = false;
        public CompressionLevel CompressionLevel { get; set; } = CompressionLevel.Optimal;
    }
}
