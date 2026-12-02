# 🪵 SkyWebFramework.Logging

<div align="center">

**A lightweight, high-performance file logger for .NET**

*Smart category filtering • Automatic compression • Zero-config simplicity*

[![NuGet](https://img.shields.io/nuget/v/SkywebFramework.Logging?style=flat-square&color=blue)](https://www.nuget.org/packages/SkywebFramework.Logging)
[![Downloads](https://img.shields.io/nuget/dt/SkywebFramework.Logging?style=flat-square&color=green)](https://www.nuget.org/packages/SkywebFramework.Logging)
[![GitHub Repository](https://img.shields.io/badge/GitHub-SkyWebFramework.Logging-181717?style=flat-square&logo=github)](https://github.com/SkyDevLab/SkyWebFramework.Logging)
[![License](https://img.shields.io/badge/license-MIT-orange?style=flat-square)](https://github.com/SkyDevLab/SkyWebFramework.Logging/blob/main/LICENSE.txt)

</div>

---

## ✨ Why SkywebFramework.Logging?

Perfect for applications that need **flexible, disk-efficient logging** without the complexity of larger frameworks. Get production-ready logging in seconds, not hours.

```csharp
// It's really this easy
builder.Logging.AddEasyFileLogging();
```

## 🎯 Key Features

<table>
<tr>
<td width="50%">

### 📁 Smart File Management
- Automatic log rotation
- Configurable size limits
- Timestamp-based file naming
- Keep N most recent logs

</td>
<td width="50%">

### 🗜️ Intelligent Compression
- GZip compression (85%+ size reduction)
- Automatic processing of old logs
- Asynchronous, non-blocking
- Configurable compression levels

</td>
</tr>
<tr>
<td width="50%">

### 🎯 Category Filtering
- Per-namespace log levels
- Wildcard pattern matching
- Reduce third-party noise
- Debug specific components

</td>
<td width="50%">

### ⚡ High Performance
- Background Channel-based processing
- Non-blocking writes
- Minimal memory footprint
- Production-ready throughput

</td>
</tr>
</table>

## 📦 Installation

```bash
dotnet add package SkywebFramework.Logging
```

## 🚀 Quick Start

### Basic Console App

```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var services = new ServiceCollection();
services.AddLogging(builder => builder.AddEasyFileLogging());

var logger = services.BuildServiceProvider()
    .GetRequiredService<ILogger<Program>>();

logger.LogInformation("🎉 Hello from SkywebFramework.Logging!");
```

### ASP.NET Core

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Logging.AddEasyFileLogging(options =>
{
    options.Path = "logs/webapi.log";
    options.MinLevel = LogLevel.Information;
    options.CompressOldLogs = true;
});

var app = builder.Build();
```

## ⚙️ Configuration

### Basic Options

```csharp
builder.AddEasyFileLogging(options =>
{
    options.Path = "logs/myapp.log";              // Log file location
    options.MaxFileSizeBytes = 10 * 1024 * 1024;  // 10 MB rotation threshold
    options.MinLevel = LogLevel.Warning;          // Global minimum level
    options.KeepFiles = 10;                       // Retain 10 old files
    options.UseJsonFormat = false;                // Text format (default)
    options.UseCompactFormat = true;              // Compact text output
});
```

### 🎨 Smart Category Filtering

Set different log levels for different parts of your application:

```csharp
builder.AddEasyFileLogging(options =>
{
    options.MinLevel = LogLevel.Warning; // Default for everything
    
    // 🔍 Detailed logging for your code
    options.CategoryLevels["MyApp.Services"] = LogLevel.Debug;
    options.CategoryLevels["MyApp.Data"] = LogLevel.Information;
    
    // 🔇 Reduce framework noise
    options.CategoryLevels["Microsoft.AspNetCore"] = LogLevel.Error;
    options.CategoryLevels["Microsoft.EntityFrameworkCore"] = LogLevel.Warning;
    
    // 🐛 Deep dive into specific issues
    options.CategoryLevels["MyApp.Services.PaymentService"] = LogLevel.Trace;
});
```

### 🗜️ Compression Settings

```csharp
builder.AddEasyFileLogging(options =>
{
    options.CompressOldLogs = true;
    options.CompressionLevel = CompressionLevel.Optimal;
    
    // Result: 10MB log → ~1.5MB compressed (85% savings!)
});
```

## 📝 Usage Examples

### In Your Services

```csharp
public class UserService
{
    private readonly ILogger<UserService> _logger;

    public UserService(ILogger<UserService> logger)
    {
        _logger = logger;
    }

    public async Task<User> CreateUserAsync(string username)
    {
        _logger.LogDebug("Creating user: {Username}", username);
        
        try
        {
            var user = await _repository.CreateAsync(username);
            _logger.LogInformation("✓ User created: {Username} (ID: {UserId})", 
                username, user.Id);
            return user;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "✗ Failed to create user: {Username}", username);
            throw;
        }
    }
}
```

### Structured Logging

```csharp
_logger.LogInformation(
    "Order processed: {OrderId} | User: {UserId} | Total: {Amount:C} | Items: {ItemCount}",
    order.Id, user.Id, order.Total, order.Items.Count
);
```

## 🎯 Configuration Patterns

### 🛠️ Development Environment

```csharp
options.MinLevel = LogLevel.Debug;
options.CategoryLevels["MyApp.*"] = LogLevel.Trace;
options.CategoryLevels["Microsoft.*"] = LogLevel.Information;
```

### 🚀 Production Environment

```csharp
options.MinLevel = LogLevel.Warning;
options.CategoryLevels["MyApp.Services.*"] = LogLevel.Information;
options.CategoryLevels["MyApp.Data.*"] = LogLevel.Warning;
options.CategoryLevels["Microsoft.*"] = LogLevel.Error;
options.CompressOldLogs = true;
```

### 🐛 Troubleshooting Mode

```csharp
// Temporarily enable detailed logging for investigation
options.CategoryLevels["MyApp.Services.PaymentService"] = LogLevel.Trace;
options.CategoryLevels["MyApp.Data.PaymentRepository"] = LogLevel.Debug;
```

## 📊 Output Formats

### Compact Text *(Default)*

```
[2024-01-15 14:30:45.123] [Information] [MyApp.Services.UserService] User created successfully
[2024-01-15 14:30:45.456] [Warning] [MyApp.Data.UserRepository] Slow query detected (342ms)
```

### Detailed Text

```
------------------------------------------------------------------------------------------
Time:       2024-01-15 14:30:45.123
Level:      Information
Category:   MyApp.Services.UserService
Machine:    PROD-SERVER-01
Thread ID:  7
Message:    User created successfully
------------------------------------------------------------------------------------------
```

### JSON Format

```json
{
  "Timestamp": "2024-01-15T14:30:45.123Z",
  "Level": "Information",
  "Category": "MyApp.Services.UserService",
  "Message": "User created successfully",
  "Exception": null,
  "Machine": "PROD-SERVER-01",
  "ThreadId": 7
}
```

## 🔧 File Management

### Log Rotation Behavior

| Event | Action |
|-------|--------|
| File reaches `MaxFileSizeBytes` | Current log rotated to `myapp.log.20240115_143045` |
| Compression enabled | Rotated file compressed to `myapp.log.20240115_143045.gz` |
| Exceeds `KeepFiles` limit | Oldest files automatically deleted |

### Compression Benefits

- **10MB log file** → **~1.5MB compressed** (85% reduction)
- Keep more history without extra disk space
- Faster backups and transfers
- Asynchronous processing (no performance impact)

## 💡 Performance Tips

✅ **Use appropriate log levels** in production  
✅ **Enable category filtering** to reduce noise  
✅ **Enable compression** for long-term storage  
✅ **Set reasonable file size limits** (10-50MB recommended)  

❌ Don't log everything at `Trace` level in production  
❌ Don't set `MaxFileSizeBytes` too small (causes frequent rotations)  

## 🔍 Troubleshooting

### Logs Not Appearing?

Check your filtering configuration:

```csharp
// ❌ This might be filtered
_logger.LogDebug("Debug message");  // Won't appear if MinLevel = Information

// ✅ This will appear
_logger.LogInformation("Info message");  // Appears if MinLevel <= Information
```

### File Permission Issues?

Ensure your application has write access to the log directory:

```bash
# Linux/Mac
chmod 755 /path/to/logs

# Windows: Grant write permissions to the application user
```

## 📋 Complete Production Example

```csharp
builder.Logging.AddEasyFileLogging(options =>
{
    // File management
    options.Path = "logs/production.log";
    options.MaxFileSizeBytes = 50 * 1024 * 1024;  // 50 MB
    options.KeepFiles = 30;                        // 30 days of logs
    
    // Output format
    options.UseJsonFormat = true;                  // Structured logs
    
    // Smart filtering
    options.MinLevel = LogLevel.Warning;
    options.CategoryLevels["MyApp.Services"] = LogLevel.Information;
    options.CategoryLevels["MyApp.Data"] = LogLevel.Debug;
    options.CategoryLevels["Microsoft.*"] = LogLevel.Error;
    options.CategoryLevels["System.Net.Http.*"] = LogLevel.Warning;
    
    // Compression
    options.CompressOldLogs = true;
    options.CompressionLevel = CompressionLevel.Optimal;
});
```

## 🤝 Contributing

We welcome contributions! Found a bug or have a feature idea?

- 🐛 [Report an issue](https://github.com/yourrepo/SkywebFramework.Logging/issues)
- 💡 [Request a feature](https://github.com/yourrepo/SkywebFramework.Logging/issues/new)
- 🔧 [Submit a pull request](https://github.com/yourrepo/SkywebFramework.Logging/pulls)

## 📄 License

MIT License - Free for commercial and personal use.

---

<div align="center">

**Made with ❤️ by the SkywebFramework team**

[Documentation](https://docs.SkywebFramework.dev) • [NuGet](https://www.nuget.org/packages/SkywebFramework.Logging) • [GitHub](https://github.com/yourrepo/SkywebFramework.Logging)

</div>