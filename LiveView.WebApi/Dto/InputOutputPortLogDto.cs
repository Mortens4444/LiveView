using Mtf.Extensions.Interfaces;
using System.Net;
using System.Text.Json.Serialization;

namespace LiveView.WebApi.Dto
{
    public record InputOutputPortLogDto : IHaveIdWithSetter<int>
    {
        public int Id { get; set; }

        public int DeviceId { get; set; }

        public int UserId { get; set; }

        public DateTime Date { get; set; }

        public string Note { get; set; }

        public int PortNumber { get; set; }

        public int State { get; set; }

        [JsonPropertyName("html")]
        public string Html => ToHtml();

        public string ToHtml()
        {
            return $"<strong>{Id}</strong><br>" +
                $"<small>DeviceId: {DeviceId}</small><br>" +
                $"<small>UserId: {UserId}</small><br>" +
                $"<small>PortNumber: {PortNumber}</small><br>" +
                $"<small>Date: {Date}</small><br>" +
                $"<small>State: {State}</small><br>" +
                $"<small>Note: {WebUtility.HtmlEncode(Note)}</small>";
        }
    }
}
