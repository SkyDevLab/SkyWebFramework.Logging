using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace SkyWebFramework.Logging.Tests;

public class ReliabilityTests
{
    [Fact]
    public async Task DisposeDrainsAcceptedEntriesAndIsIdempotent()
    {
        using var directory = new TestDirectory();
        var provider = new EasyFileLoggerProvider(options => options.Path = directory.LogPath);
        var logger = provider.CreateLogger("test");
        await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            for (var i = 0; i < 250; i++)
                logger.LogInformation("entry {Worker} {Index}", worker, i);
        })));

        await Task.WhenAll(provider.DisposeAsync().AsTask(), provider.DisposeAsync().AsTask());
        provider.Dispose();

        var text = await File.ReadAllTextAsync(directory.LogPath);
        Assert.Equal(2000, text.Split("Message:    entry ", StringSplitOptions.None).Length - 1);
        Assert.Throws<InvalidOperationException>(() => logger.LogInformation("after disposal"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RapidRotationsPreserveEntriesAndFinishCompression(bool compress)
    {
        using var directory = new TestDirectory();
        var provider = new EasyFileLoggerProvider(options =>
        {
            options.Path = directory.LogPath;
            options.UseJsonFormat = true;
            options.MaxFileSizeBytes = 1;
            options.KeepFiles = 100;
            options.CompressOldLogs = compress;
        });
        var logger = provider.CreateLogger("test");
        for (var i = 0; i < 30; i++)
            logger.LogInformation("entry {Index}", i);
        await provider.DisposeAsync();

        var rotated = Directory.GetFiles(directory.Path, "app.log.*").Where(file => file != directory.LogPath).ToArray();
        Assert.Equal(30, rotated.Length);
        Assert.All(rotated, file => Assert.Equal(compress, file.EndsWith(".gz", StringComparison.Ordinal)));
        var indices = new List<int>();
        foreach (var file in rotated)
        {
            using var stream = File.OpenRead(file);
            using Stream content = compress ? new GZipStream(stream, CompressionMode.Decompress) : stream;
            using var reader = new StreamReader(content);
            using var json = JsonDocument.Parse(await reader.ReadToEndAsync());
            indices.Add(json.RootElement.GetProperty("Properties").GetProperty("Index").GetInt32());
        }
        Assert.Equal(Enumerable.Range(0, 30), indices.OrderBy(x => x));
    }

    [Fact]
    public async Task RetentionKeepsNewestRotationsAndIgnoresUnrelatedFiles()
    {
        using var directory = new TestDirectory();
        var old = directory.LogPath + ".20000101_000000";
        File.WriteAllText(old, "old");
        File.WriteAllText(old + ".gz", "old compressed");
        var unrelated = directory.LogPath + ".backup";
        File.WriteAllText(unrelated, "keep");
        var provider = new EasyFileLoggerProvider(options =>
        {
            options.Path = directory.LogPath;
            options.MaxFileSizeBytes = 1;
            options.KeepFiles = 2;
        });
        var logger = provider.CreateLogger("test");
        for (var i = 0; i < 10; i++)
            logger.LogInformation("entry {Index}", i);
        await provider.DisposeAsync();

        Assert.False(File.Exists(old));
        Assert.False(File.Exists(old + ".gz"));
        Assert.True(File.Exists(unrelated));
        var rotated = Directory.GetFiles(directory.Path, "app.log.*")
            .Where(file => file != unrelated && file != directory.LogPath).ToArray();
        Assert.Equal(2, rotated.Length);
        var content = string.Join("\n", rotated.Select(File.ReadAllText));
        Assert.Contains("entry 8", content);
        Assert.Contains("entry 9", content);
    }

    [Fact]
    public async Task ZeroRetentionRemovesCompressedRotations()
    {
        using var directory = new TestDirectory();
        var provider = new EasyFileLoggerProvider(options =>
        {
            options.Path = directory.LogPath;
            options.MaxFileSizeBytes = 1;
            options.KeepFiles = 0;
            options.CompressOldLogs = true;
        });
        provider.CreateLogger("test").LogInformation("entry");
        await provider.DisposeAsync();
        Assert.Equal(new[] { directory.LogPath }, Directory.GetFiles(directory.Path));
    }

    [Fact]
    public async Task BackgroundFailureIsReportedByDispose()
    {
        using var directory = new TestDirectory();
        var provider = new EasyFileLoggerProvider(options => options.Path = directory.LogPath);
        provider.Options.Path = System.IO.Path.Combine(directory.Path, "missing", "app.log");
        provider.CreateLogger("test").LogInformation("entry");
        await Assert.ThrowsAsync<FileNotFoundException>(() => provider.DisposeAsync().AsTask());
    }

    [Fact]
    public async Task DirectProviderCapturesScopesBeforeTheyChange()
    {
        using var directory = new TestDirectory();
        var provider = new EasyFileLoggerProvider(options =>
        {
            options.Path = directory.LogPath;
            options.UseJsonFormat = true;
        });
        var logger = provider.CreateLogger("test");
        var scope = new Dictionary<string, object> { ["CorrelationId"] = "original" };
        using (logger.BeginScope(scope))
        {
            logger.LogInformation("value {Message}", "structured");
            scope["CorrelationId"] = "changed";
        }
        await provider.DisposeAsync();

        using var entry = JsonDocument.Parse(await File.ReadAllTextAsync(directory.LogPath));
        Assert.Equal("value structured", entry.RootElement.GetProperty("Message").GetString());
        Assert.Equal("structured", entry.RootElement.GetProperty("Properties").GetProperty("Message").GetString());
        Assert.Equal("original", entry.RootElement.GetProperty("Scopes")[0].GetProperty("CorrelationId").GetString());
    }

    [Fact]
    public async Task JsonCapturesStructuredPropertiesScopesAndActivity()
    {
        using var directory = new TestDirectory();
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddEasyFileLogging(options =>
        {
            options.Path = directory.LogPath;
            options.UseJsonFormat = true;
        }));
        using var activity = new Activity("request").SetIdFormat(ActivityIdFormat.W3C).Start();
        await using (var serviceProvider = services.BuildServiceProvider())
        {
            var factory = serviceProvider.GetRequiredService<ILoggerFactory>();
            var first = factory.CreateLogger("first");
            var second = factory.CreateLogger("second");
            using (first.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = "abc" }))
            using (second.BeginScope("nested {Tenant}", 7))
                second.LogInformation("Order {OrderId} {Amount}", 42, 12.5);
            second.LogInformation("outside");
        }

        var lines = await File.ReadAllLinesAsync(directory.LogPath);
        Assert.Equal(2, lines.Length);
        using var entry = JsonDocument.Parse(lines[0]);
        var root = entry.RootElement;
        Assert.Equal("Order 42 12.5", root.GetProperty("Message").GetString());
        Assert.Equal("Order {OrderId} {Amount}", root.GetProperty("MessageTemplate").GetString());
        Assert.Equal(42, root.GetProperty("Properties").GetProperty("OrderId").GetInt32());
        Assert.Equal(12.5, root.GetProperty("Properties").GetProperty("Amount").GetDouble());
        Assert.Equal(activity.TraceId.ToString(), root.GetProperty("TraceId").GetString());
        Assert.Equal(activity.SpanId.ToString(), root.GetProperty("SpanId").GetString());
        var scopes = root.GetProperty("Scopes").EnumerateArray().ToArray();
        Assert.Contains(scopes, scope => scope.ValueKind == JsonValueKind.Object &&
            scope.TryGetProperty("CorrelationId", out var value) && value.GetString() == "abc");
        Assert.Contains(scopes, scope => scope.ValueKind == JsonValueKind.Object &&
            scope.TryGetProperty("Tenant", out var value) && value.GetInt32() == 7);
        using var outside = JsonDocument.Parse(lines[1]);
        Assert.False(outside.RootElement.TryGetProperty("Scopes", out _));
    }

    private sealed class TestDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "skyweb-logging-" + Guid.NewGuid().ToString("N"));
        public string LogPath => System.IO.Path.Combine(Path, "app.log");

        public TestDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
