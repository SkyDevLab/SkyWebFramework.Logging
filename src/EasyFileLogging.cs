using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;


namespace SkyWebFramework.Logging
{
    public static class EasyFileLogging
    {
        public static ILoggingBuilder AddEasyFileLogging(this ILoggingBuilder builder, Action<EasyFileLoggerOptions>? configure = null)
        {
            var provider = new EasyFileLoggerProvider(configure);
            builder.Services.AddSingleton<ILoggerProvider>(_ => provider);
            builder.Services.AddSingleton<IAsyncDisposable>(_ => provider);
            return builder;
        }
    }
}
