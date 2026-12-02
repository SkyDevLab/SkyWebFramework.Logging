using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SkyWebFramework.Logging;

namespace SkyWebFramework.Logging.Tests;

public class LoggingTests
{
    [Fact]
    public async Task AddEasyFileLogging_WritesLogEntryToFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "skyweb-logging-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var logPath = Path.Combine(tempDir, "app.log");

        try
        {
            var services = new ServiceCollection();
            services.AddLogging(builder =>
            {
                builder.SetMinimumLevel(LogLevel.Information);
                builder.AddEasyFileLogging(options =>
                {
                    options.Path = logPath;
                    options.MinLevel = LogLevel.Information;
                });
            });

            await using (var provider = services.BuildServiceProvider())
            {
                var logger = provider.GetRequiredService<ILogger<LoggingTests>>();
                logger.LogInformation("Hello SkyWebFramework.Logging {Number}", 42);
            }

            await Task.Delay(150);

            var files = Directory.GetFiles(tempDir, "*.log");
            Assert.NotEmpty(files);
            using var fs = new FileStream(files[0], FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs);
            var content = await reader.ReadToEndAsync();
            Assert.Contains("Hello SkyWebFramework.Logging 42", content);
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
            catch (IOException)
            {
                // Ignore transient file handle release timing on Windows
            }
        }
    }

    [Fact]
    public void EasyFileLoggerOptions_HasSensibleDefaults()
    {
        var options = new EasyFileLoggerOptions();

        Assert.Equal("logs/easy.log", options.Path);
        Assert.Equal(5 * 1024 * 1024, options.MaxFileSizeBytes);
        Assert.Equal(LogLevel.Information, options.MinLevel);
        Assert.Equal(5, options.KeepFiles);
    }
}
