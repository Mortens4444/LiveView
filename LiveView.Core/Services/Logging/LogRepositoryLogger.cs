using Database.Interfaces;
using Database.Models;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;
using System;
using System.Diagnostics;

namespace LiveView.Core.Services.Logging
{
    public class LogRepositoryLogger : ILogger
    {
        /// <summary>The entries logged while nobody is logged in belong to the first (built-in) user.</summary>
        private const int DefaultUserId = 1;

        private readonly PermissionManager<User> permissionManager;
        private readonly ILogRepository logRepository;
        private readonly string categoryName;

        public LogRepositoryLogger(PermissionManager<User> permissionManager, ILogRepository logRepository, string categoryName)
        {
            this.permissionManager = permissionManager ?? throw new ArgumentNullException(nameof(permissionManager));
            this.logRepository = logRepository ?? throw new ArgumentNullException(nameof(logRepository));
            this.categoryName = categoryName ?? throw new ArgumentNullException(nameof(categoryName));
        }

        public IDisposable BeginScope<TState>(TState state) => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId logEventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            // Always a new entry: the other loggers (e.g. the file log) get the same state and add the exception to it on their own.
            var stateLogEntry = state as LogEntry;
            var logEntry = new LogEntry
            {
                Date = DateUtils.GetLogDateTime(),
                // Read at every entry: the loggers are made once, most of them before the login.
                UserId = permissionManager.CurrentUser?.Tag?.Id ?? DefaultUserId,
                OperationId = stateLogEntry?.OperationId,
                UserEventId = stateLogEntry?.UserEventId,
                OtherInformation = GetOtherInformation(stateLogEntry == null ? state?.ToString() : stateLogEntry.OtherInformation, exception)
            };
            try
            {
                logRepository.Insert(logEntry);
            }
            catch (Exception insertException)
            {
                // A failing log must not break the caller (Microsoft.Extensions.Logging would rethrow it),
                // and the entry must not be lost either: it goes to the Windows Event Log.
                WindowsEventLog.Write(GetEventLogMessage(logLevel, logEntry, insertException), logLevel >= LogLevel.Error ? EventLogEntryType.Error : EventLogEntryType.Warning);
            }
        }

        /// <summary>The message in the first line, then the exception: its type, message, inner exceptions and stack trace.</summary>
        private static string GetOtherInformation(string message, Exception exception)
        {
            if (exception == null)
            {
                return message ?? String.Empty;
            }

            return String.IsNullOrEmpty(message) ? exception.ToString() : String.Concat(message, Environment.NewLine, exception.ToString());
        }

        private string GetEventLogMessage(LogLevel logLevel, LogEntry logEntry, Exception insertException)
        {
            return $"{AppDomain.CurrentDomain.FriendlyName} could not write a log entry to the log repository.{Environment.NewLine}{Environment.NewLine}" +
                $"Level: {logLevel}{Environment.NewLine}" +
                $"Category: {categoryName}{Environment.NewLine}" +
                $"Date: {logEntry.Date:yyyy-MM-dd HH:mm:ss.fff}{Environment.NewLine}" +
                $"User id: {logEntry.UserId}{Environment.NewLine}" +
                $"Operation id: {logEntry.OperationId}{Environment.NewLine}" +
                $"User event id: {logEntry.UserEventId}{Environment.NewLine}" +
                $"Log entry: {logEntry.OtherInformation}{Environment.NewLine}{Environment.NewLine}" +
                $"Reason: {insertException}";
        }
    }
}
