using Database.Models;
using LiveView.Core.Services;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService;
using Mtf.MessageBoxes;
using System;

namespace LiveView.Extensions
{
    public static class ILoggerExtensions
    {
        private static void Log<TLoggerType>(this ILogger<TLoggerType> logger, LogLevel logLevel, LogEntry logEntry, Exception ex = null)
        {
            logger.Log(logLevel, new EventId(), logEntry, ex, (state, exception) =>
                $"LogEntry: Date={state.Date}, UserId={state.UserId}, OperationId={state.OperationId}, UserEventId={state.UserEventId}, OtherInformation={state.OtherInformation}"
            );
        }

        public static void LogInfo<TLoggerType>(this ILogger<TLoggerType> logger, Enum operation, string message, params object[] args)
        {
            logger.Log(LogLevel.Information, new LogEntry
            {
                Date = DateUtils.GetLogDateTime(),
                OperationId = UniqueIdGenerator.Get(operation),
                OtherInformation = String.Format(message, args)
            });
        }

        public static void LogWarning<TLoggerType>(this ILogger<TLoggerType> logger, Enum operation, string message, params object[] args)
        {
            logger.Log(LogLevel.Warning, new LogEntry
            {
                Date = DateUtils.GetLogDateTime(),
                OperationId = UniqueIdGenerator.Get(operation),
                OtherInformation = String.Format(message, args)
            });
        }

        public static void LogError<TLoggerType>(this ILogger<TLoggerType> logger, string message, params object[] args)
        {
            logger.Log(LogLevel.Error, new LogEntry
            {
                Date = DateUtils.GetLogDateTime(),
                OtherInformation = String.Format(message, args)
            });
        }

        public static void LogException<TLoggerType>(this ILogger<TLoggerType> logger, Exception exception, string message = null)
        {
            logger.Log(LogLevel.Error, new LogEntry
            {
                Date = DateUtils.GetLogDateTime(),
                OtherInformation = message ?? String.Empty // The loggers add the exception with its stack trace.
            }, exception);
        }

        public static void LogExceptionAndShowErrorBox<TLoggerType>(this ILogger<TLoggerType> logger, Exception exception, string message = null)
        {
            logger.LogException(exception, message);
            ErrorBox.Show(Lng.Elem("General error"), Lng.Elem(message ?? exception.Message));
        }
    }
}
