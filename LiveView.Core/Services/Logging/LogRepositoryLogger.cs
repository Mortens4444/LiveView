using Database.Interfaces;
using Database.Models;
using Microsoft.Extensions.Logging;
using Mtf.MessageBoxes.Exceptions;
using Mtf.Permissions.Services;
using System;
using System.Diagnostics;

namespace LiveView.Core.Services.Logging
{
    public class LogRepositoryLogger : ILogger
    {
        private readonly ILogRepository logRepository;
        private readonly string categoryName;
        private readonly int currentUserId;

        public LogRepositoryLogger(PermissionManager<User> permissionManager, ILogRepository logRepository, string categoryName)
        {
            this.logRepository = logRepository ?? throw new ArgumentNullException(nameof(logRepository));
            this.categoryName = categoryName ?? throw new ArgumentNullException(nameof(categoryName));
            currentUserId = permissionManager.CurrentUser?.Tag.Id ?? 1;
        }

        public IDisposable BeginScope<TState>(TState state) => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId logEventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            LogEntry logEntry;
            if (state is LogEntry stateLogEntry)
            {
                logEntry = stateLogEntry;
            }
            else
            {
                logEntry = new LogEntry
                {
                    OtherInformation = state.ToString()
                };
            }

            logEntry.Date = DateUtils.GetLogDateTime();
            logEntry.UserId = currentUserId;
            if (String.IsNullOrEmpty(logEntry.OtherInformation))
            {
                logEntry.OtherInformation = String.Empty;
            }
            logEntry.OtherInformation += exception?.GetDetails();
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
                $"Reason: {insertException.GetDetails()}";
        }
    }
}
