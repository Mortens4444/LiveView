using System;
using System.Diagnostics;
using System.Security;

namespace LiveView.Core.Services.Logging
{
    /// <summary>
    /// Writes to the Application log of the Windows Event Log. It is the last resort of the logging,
    /// when the log entry cannot be written to the database (or the in-memory storage), so it never throws.
    /// </summary>
    public static class WindowsEventLog
    {
        /// <summary>Used when an administrator (e.g. an installer) has registered it.</summary>
        public const string LiveViewSource = "LiveView";

        /// <summary>Registered on every Windows. Registering a new source needs administrator rights, so LiveView cannot do it itself.</summary>
        public const string FallbackSource = "Application";

        /// <summary>The Event Log refuses longer messages (31,839 bytes, the text is stored as UTF-16).</summary>
        private const int MaxMessageLength = 15000;

        private static readonly Lazy<string> source = new Lazy<string>(GetSource);

        public static void Write(string message, EventLogEntryType entryType)
        {
            try
            {
                message = message ?? String.Empty;
                if (message.Length > MaxMessageLength)
                {
                    message = message.Substring(0, MaxMessageLength);
                }

                EventLog.WriteEntry(source.Value, message, entryType);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
            }
        }

        private static string GetSource()
        {
            try
            {
                return EventLog.SourceExists(LiveViewSource) ? LiveViewSource : FallbackSource;
            }
            catch (Exception ex) when (ex is SecurityException || ex is InvalidOperationException)
            {
                // When the source does not exist, SourceExists searches every log, and a normal user cannot read the Security log.
                return FallbackSource;
            }
        }
    }
}
