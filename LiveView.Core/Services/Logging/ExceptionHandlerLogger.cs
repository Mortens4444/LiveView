using Microsoft.Extensions.Logging;
using Mtf.MessageBoxes.Exceptions;
using System;
using System.Text.RegularExpressions;

namespace LiveView.Core.Services.Logging
{
    /// <summary>
    /// The logger of the <see cref="ExceptionHandler"/> without its messages about missing satellite assemblies ("... cannot load assembly: X.resources, ..."):
    /// .NET looks for the translated texts of every assembly this way and uses the built-in ones when there are none, so they are not errors.
    /// </summary>
    public sealed class ExceptionHandlerLogger : ILogger<ExceptionHandler>
    {
        private static readonly Regex MissingSatelliteAssembly = new Regex(@" cannot load assembly: [^,]+\.resources(,|$)", RegexOptions.CultureInvariant);

        private readonly ILogger logger;

        public ExceptionHandlerLogger(ILogger logger)
        {
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public IDisposable BeginScope<TState>(TState state) => logger.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => logger.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            if (exception == null && MissingSatelliteAssembly.IsMatch(state?.ToString() ?? String.Empty))
            {
                return;
            }

            logger.Log(logLevel, eventId, state, exception, formatter);
        }
    }
}
