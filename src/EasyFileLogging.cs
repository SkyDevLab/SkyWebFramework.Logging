using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;


namespace SkyWebFramework.Logging
{
    public static class EasyFileLogging
    {
        public static ILoggingBuilder AddEasyFileLogging(this ILoggingBuilder builder, Action<EasyFileLoggerOptions>? configure = null)
        {
            var provider = new EasyFileLoggerProvider(configure);
            builder.AddProvider(provider);
            builder.Services.AddSingleton<ILoggerProvider>(provider);
            builder.Services.AddSingleton<IAsyncDisposable>(provider);
            return builder;
        }
    }
}
