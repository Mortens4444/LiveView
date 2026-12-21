using Microsoft.Extensions.Logging;
using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace LiveView.Recording.Logging
{
    /// <summary>
    /// Writes the log entries to a text file per day ({prefix}-yyyy-MM-dd.log), next to the log repository. In in-memory mode the
    /// log repository is lost when the application closes, so the file is the only place where a problem can be looked up later.
    /// Several processes (LiveView, CameraApp, the recorder service...) may write the same folder: every process has its own file prefix.
    /// </summary>
    public sealed class FileLoggerProvider : ILoggerProvider
    {
        /// <summary>Files older than this are deleted when the provider starts.</summary>
        public const int RetentionDays = 14;

        private readonly object sync = new object();
        private readonly string folder;
        private readonly string filePrefix;
        private readonly Func<object, string> stateFormatter;
        private readonly Func<Exception, string> exceptionFormatter;
        private bool disposed;

        /// <param name="stateFormatter">The message of a log state the formatter of the call does not describe well (e.g. the LogEntry of LiveView); null: the formatter of the call is used.</param>
        /// <param name="exceptionFormatter">The text of an exception; null: <see cref="Exception.ToString"/>.</param>
        public FileLoggerProvider(string folder, string filePrefix, Func<object, string> stateFormatter = null, Func<Exception, string> exceptionFormatter = null)
        {
            if (String.IsNullOrWhiteSpace(folder))
            {
                throw new ArgumentException("The log folder must be set.", nameof(folder));
            }

            if (String.IsNullOrWhiteSpace(filePrefix))
            {
                throw new ArgumentException("The file prefix must be set.", nameof(filePrefix));
            }

            this.folder = folder;
            this.filePrefix = filePrefix;
            this.stateFormatter = stateFormatter;
            this.exceptionFormatter = exceptionFormatter ?? (exception => exception.ToString());
            DeleteExpiredFiles(DateTime.Now);
        }

        /// <summary>%LOCALAPPDATA%\Sziltech\LiveView\Logs: the user running LiveView can always write it.</summary>
        public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sziltech", "LiveView", "Logs");

        /// <summary>The file of today, e.g. to show it to the user.</summary>
        public string CurrentFilePath => GetFilePath(DateTime.Now);

        public ILogger CreateLogger(string categoryName)
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(FileLoggerProvider));
            }

            return new FileLogger(this, categoryName);
        }

        public void Dispose()
        {
            disposed = true;
        }

        internal void Write(DateTime time, LogLevel logLevel, string categoryName, string message)
        {
            var line = String.Format(CultureInfo.InvariantCulture, "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}: {3}{4}",
                time, GetLevelName(logLevel), categoryName, message, Environment.NewLine);
            lock (sync)
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    // Shared: another process (or an editor) may have the file open.
                    using (var stream = new FileStream(GetFilePath(time), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    {
                        writer.Write(line);
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // Logging must never break the caller; the other providers still get the entry.
                }
            }
        }

        private string GetFilePath(DateTime time)
        {
            return Path.Combine(folder, $"{filePrefix}-{time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.log");
        }

        private void DeleteExpiredFiles(DateTime now)
        {
            try
            {
                if (!Directory.Exists(folder))
                {
                    return;
                }

                var firstKeptDay = now.Date.AddDays(1 - RetentionDays);
                foreach (var file in Directory.GetFiles(folder, $"{filePrefix}-*.log"))
                {
                    var day = Path.GetFileNameWithoutExtension(file).Substring(filePrefix.Length + 1);
                    if (DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && date < firstKeptDay)
                    {
                        File.Delete(file);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Tried again at the next start.
            }
        }

        private static string GetLevelName(LogLevel logLevel)
        {
            switch (logLevel)
            {
                case LogLevel.Trace: return "TRACE";
                case LogLevel.Debug: return "DEBUG";
                case LogLevel.Information: return "INFO";
                case LogLevel.Warning: return "WARN";
                case LogLevel.Error: return "ERROR";
                case LogLevel.Critical: return "CRIT";
                default: return logLevel.ToString().ToUpperInvariant();
            }
        }

        private sealed class FileLogger : ILogger
        {
            private readonly FileLoggerProvider provider;
            private readonly string categoryName;

            public FileLogger(FileLoggerProvider provider, string categoryName)
            {
                this.provider = provider;
                this.categoryName = categoryName ?? String.Empty;
            }

            public IDisposable BeginScope<TState>(TState state) => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            {
                if (!IsEnabled(logLevel))
                {
                    return;
                }

                var message = provider.stateFormatter?.Invoke(state) ?? (formatter != null ? formatter(state, exception) : state?.ToString());
                if (exception != null)
                {
                    message = String.Concat(message, Environment.NewLine, provider.exceptionFormatter(exception));
                }

                provider.Write(DateTime.Now, logLevel, categoryName, message ?? String.Empty);
            }
        }
    }
}
