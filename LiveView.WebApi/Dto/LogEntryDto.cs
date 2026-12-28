using Database.Enums;
using Database.Models;
using Mtf.Extensions.Interfaces;
using System.Net;
using System.Text.Json.Serialization;

namespace LiveView.WebApi.Dto
{
    public record LogEntryDto : IHaveIdWithSetter<long>
    {
        public long Id { get; set; }

        public DateTime Date { get; set; }

        public int UserId { get; set; }

        public int? OperationId { get; set; }

        public int? UserEventId { get; set; }

        public string OtherInformation { get; set; }

        public LogType LogType => LogEntry.GetLogType(OperationId, UserEventId, OtherInformation);

        [JsonPropertyName("html")]
        public string Html => ToHtml();

        public string ToHtml()
        {
            return $"<strong>{Id}</strong><br>" +
                $"<small>Date: {Date}</small><br>" +
                $"<small>LogType: {LogType}</small><br>" +
                $"<small>UserId: {UserId}</small><br>" +
                $"<small>OperationId: {OperationId}</small><br>" +
                $"<small>UserEventId: {UserEventId}</small><br>" +
                $"<small>OtherInformation: {WebUtility.HtmlEncode(OtherInformation)}</small>";
        }
    }
}
