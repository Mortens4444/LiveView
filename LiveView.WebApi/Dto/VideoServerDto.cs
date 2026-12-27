using Mtf.Extensions.Interfaces;
using System.Net;
using System.Text.Json.Serialization;

namespace LiveView.WebApi.Dto
{
    public record VideoServerDto : IHaveIdWithSetter<int>
    {
        public int Id { get; set; }

        public string? IpAddress { get; set; }

        /// <summary>The credentials are only received. They are never sent, and a missing one does not change.</summary>
        public string? Username { get; set; }

        public string? Password { get; set; }

        public string? MacAddress { get; set; }

        public string? Hostname { get; set; }

        public string? DongleSn { get; set; }

        public string? SerialNumber { get; set; }

        public string? WinUser { get; set; }

        public string? WinPass { get; set; }

        public bool StartInMotionPopup { get; set; }

        public override string ToString() => Hostname ?? String.Empty;

        [JsonPropertyName("html")]
        public string Html => ToHtml();

        public string ToHtml()
        {
            return $"<strong>{WebUtility.HtmlEncode(Hostname) ?? "N/A"}</strong><br>" +
                $"<small>IP: {WebUtility.HtmlEncode(IpAddress) ?? "N/A"}</small>";
        }
    }
}
