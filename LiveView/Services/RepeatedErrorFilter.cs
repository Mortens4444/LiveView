using System;
using System.Collections.Generic;

namespace LiveView.Services
{
    /// <summary>
    /// For work that is repeated every second (or more often): the same error is logged only once in <see cref="interval"/>,
    /// so it does not fill the log.
    /// </summary>
    public class RepeatedErrorFilter
    {
        private const int MaxErrors = 1000;

        private readonly Dictionary<string, DateTime> loggedErrors = new Dictionary<string, DateTime>();
        private readonly TimeSpan interval;

        public RepeatedErrorFilter(TimeSpan interval)
        {
            this.interval = interval;
        }

        /// <param name="source">What was done when the error occurred.</param>
        /// <param name="exception">The error; two errors are the same when their type and message are the same.</param>
        /// <param name="utcNow">The present time.</param>
        public bool ShouldLog(string source, Exception exception, DateTime utcNow)
        {
            var key = $"{source}|{exception.GetType().FullName}|{exception.Message}|{exception.InnerException?.Message}";
            lock (loggedErrors)
            {
                if (loggedErrors.TryGetValue(key, out var loggedAt) && utcNow - loggedAt < interval)
                {
                    return false;
                }

                if (loggedErrors.Count >= MaxErrors)
                {
                    loggedErrors.Clear(); // Messages with changing content (e.g. a port number).
                }

                loggedErrors[key] = utcNow;
                return true;
            }
        }
    }
}
