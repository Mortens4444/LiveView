using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Services.LicensePlates
{
    /// <summary>
    /// The public list of the wanted license plates of the Hungarian police (KÖRAL, police.hu), read from its web page like in Kalmar.
    /// The page finds only whole plates. The plates that the cameras see are not sent to it, except one that is on the downloaded list already.
    /// </summary>
    public sealed class PoliceWantedPlates
    {
        /// <summary>There must not be a slash before the question mark: the server would refuse it.</summary>
        private const string SearchUrl = "https://www.police.hu/hu/koral/forgalmi-rendszam-korozesek?ent_forg_rendsz_rendszam={0}" +
            "&ent_forg_rendsz_kibocsato_orszag_fk_kod_ertekek=All&ent_forg_rendsz_kore_szerv_fk_kod_ertekek=All&ent_forg_rendsz_kori_szerv_fk_kod_ertekek=All";

        private const string SearchField = "ent_forg_rendsz_rendszam";
        private const int RowsPerPage = 10;
        private const int MaxPages = 2000;

        private static readonly Regex TotalPattern = new Regex(@"Összes\s+találat:\s*(\d+)", RegexOptions.IgnoreCase);
        private static readonly Regex PlatePattern = new Regex(@"Rendszám:\s*</span>\s*([^<]+?)\s*</div>", RegexOptions.IgnoreCase);

        private static readonly HttpClient SharedClient = CreateClient();

        private readonly HttpClient client;
        private readonly TimeSpan pageDelay;

        public PoliceWantedPlates() : this(SharedClient, TimeSpan.FromMilliseconds(300)) { }

        /// <param name="pageDelay">The time between two pages: the whole list is hundreds of pages, the server must not be overloaded.</param>
        public PoliceWantedPlates(HttpClient client, TimeSpan pageDelay)
        {
            this.client = client;
            this.pageDelay = pageDelay;
        }

        private static HttpClient CreateClient()
        {
            var result = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            result.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (compatible; WantedPlates/1.0)");
            return result;
        }

        /// <summary>Only capital letters and digits: the page writes the same plate with and without hyphens.</summary>
        public static string Normalize(string licensePlate)
        {
            return String.Concat((licensePlate ?? String.Empty).Where(Char.IsLetterOrDigit)).ToUpperInvariant();
        }

        /// <summary>The page about a plate, for the browser.</summary>
        public static string GetUrl(string licensePlate)
        {
            return String.Format(SearchUrl, Uri.EscapeDataString(licensePlate));
        }

        /// <summary>Downloads the whole list. It takes some minutes.</summary>
        public async Task<HashSet<string>> DownloadAsync(CancellationToken cancellationToken = default)
        {
            var result = new HashSet<string>();
            var pages = 1;
            for (var page = 0; page < pages; page++)
            {
                if (page > 0)
                {
                    await Task.Delay(pageDelay, cancellationToken).ConfigureAwait(false);
                }

                var html = await client.GetStringAsync(page == 0 ? GetUrl(String.Empty) : $"{GetUrl(String.Empty)}&page={page}", cancellationToken).ConfigureAwait(false);
                var plates = GetPlates(html);
                if (page == 0)
                {
                    var total = TotalPattern.Match(html);
                    if (!total.Success || plates.Count == 0)
                    {
                        throw new InvalidOperationException("The police.hu page has changed, the wanted license plates cannot be read from it.");
                    }

                    pages = Math.Min(MaxPages, (Int32.Parse(total.Groups[1].Value) + RowsPerPage - 1) / RowsPerPage);
                }

                result.UnionWith(plates);
            }

            return result;
        }

        /// <summary>Asks the page about one plate.</summary>
        public async Task<bool> IsWantedAsync(string licensePlate, CancellationToken cancellationToken = default)
        {
            var html = await client.GetStringAsync(GetUrl(licensePlate), cancellationToken).ConfigureAwait(false);
            if (!html.Contains(SearchField, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The police.hu page has changed, the wanted license plates cannot be read from it.");
            }

            return GetPlates(html).Contains(licensePlate);
        }

        private static List<string> GetPlates(string html)
        {
            return PlatePattern.Matches(html).Select(match => Normalize(WebUtility.HtmlDecode(match.Groups[1].Value))).Where(plate => plate.Length > 0).ToList();
        }
    }
}
