using Mtf.Police.Database.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Services
{
    /// <summary>Downloads the public picture of a wanted person from police.hu. It is not stored.</summary>
    public class WantedPersonPictures
    {
        private const string PageUrl = "https://www.police.hu/hu/koral/elfogatoparancs-alapjan-korozott-szemelyek/";
        private const string ThumbnailFolder = "/koral_public_thumbnails/";
        private const string PictureFolder = "/koral_public_images/";

        private static readonly HttpClient SharedHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 20 * 1024 * 1024 };

        private readonly HttpClient httpClient;

        public WantedPersonPictures(HttpClient httpClient = null)
        {
            this.httpClient = httpClient ?? SharedHttpClient;
        }

        /// <summary>The page of the person on police.hu, null when its number is not known.</summary>
        public static string GetPageUrl(WantedPerson person)
        {
            return !String.IsNullOrEmpty(person.KoralRecordId) && person.KoralRecordId.All(Char.IsAsciiDigit) ? PageUrl + person.KoralRecordId : null;
        }

        /// <summary>
        /// The addresses of the picture, the best one first: the list holds the small one (350 pixels wide), the page of the person shows a larger one (960 pixels).
        /// Empty when police.hu has no picture of the person (it shows a silhouette), or the address is not one of police.hu.
        /// </summary>
        public static IReadOnlyList<Uri> GetPictureAddresses(WantedPerson person)
        {
            if (!Uri.TryCreate(person.ImageUrl, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps ||
                !(address.Host == "police.hu" || address.Host.EndsWith(".police.hu", StringComparison.Ordinal)) ||
                address.AbsolutePath.Contains("/silhouettes/"))
            {
                return Array.Empty<Uri>();
            }

            return address.AbsolutePath.Contains(ThumbnailFolder)
                ? new[] { new Uri(address.AbsoluteUri.Replace(ThumbnailFolder, PictureFolder)), address }
                : new[] { address };
        }

        /// <exception cref="HttpRequestException">None of the addresses gives a picture.</exception>
        public virtual async Task<byte[]> DownloadAsync(WantedPerson person, CancellationToken cancellationToken)
        {
            var addresses = GetPictureAddresses(person);
            for (var i = 0; i < addresses.Count; i++)
            {
                try
                {
                    return await httpClient.GetByteArrayAsync(addresses[i], cancellationToken).ConfigureAwait(false);
                }
                catch (HttpRequestException) when (i < addresses.Count - 1)
                {
                    // The small picture is better than nothing.
                }
            }

            return null;
        }
    }
}
