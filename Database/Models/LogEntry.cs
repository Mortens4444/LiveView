using Database.Enums;
using Mtf.Extensions.Interfaces;
using System;

namespace Database.Models
{
    public class LogEntry : IHaveId<long>, Mtf.Database.Interfaces.IHasIdentifier<long>
    {
        public long Id { get; set; }

        public DateTime Date { get; set; }

        public int UserId { get; set; }

        public int? OperationId { get; set; }

        public int? UserEventId { get; set; }

        public string OtherInformation { get; set; }

        public LogType LogType => GetLogType(OperationId, UserEventId, OtherInformation);

        /// <summary>
        /// The entries without an operation and an event are errors only when they contain an exception, e.g. "CameraApp.exe started" is a message.
        /// The same rule is in SelectWhereLogEntry.sql.
        /// </summary>
        public static LogType GetLogType(int? operationId, int? userEventId, string otherInformation)
        {
            return operationId.HasValue ? LogType.Operation :
                userEventId.HasValue ? LogType.Event :
                otherInformation != null && otherInformation.IndexOf("exception", StringComparison.OrdinalIgnoreCase) >= 0 ? LogType.Error : LogType.Message;
        }
    }
}
