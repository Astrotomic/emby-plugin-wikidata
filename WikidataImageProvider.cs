using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace Emby.Wikidata
{
    public sealed class WikidataImageProvider : IRemoteImageProvider, IHasOrder
    {
        private const string UserAgent = "Emby.Wikidata/0.1.2 (+https://github.com/Astrotomic/emby-plugin-wikidata)";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1);
        private readonly IHttpClient imageClient;

        public WikidataImageProvider(IHttpClient imageClient)
        {
            this.imageClient = imageClient;
        }

        public string Name => WikidataExternalId.ProviderKey;
        public int Order => 90;
        public bool Supports(BaseItem item) => item is Person || item is MusicArtist;

        public IEnumerable<ImageType> GetSupportedImages(BaseItem item) =>
            Supports(item) ? new[] { ImageType.Primary } : Array.Empty<ImageType>();

        public async Task<IEnumerable<RemoteImageInfo>> GetImages(BaseItem item,
            LibraryOptions libraryOptions, CancellationToken cancellationToken)
        {
            string qid = item.GetProviderId(Name);
            if (!Supports(item) || string.IsNullOrEmpty(qid) ||
                !Regex.IsMatch(qid, @"\AQ[1-9][0-9]{0,15}\z"))
                return Array.Empty<RemoteImageInfo>();

            var claims = await ReadXml("https://www.wikidata.org/w/api.php?action=wbgetclaims&format=xml&property=P18&entity=" +
                qid, cancellationToken).ConfigureAwait(false);
            var usable = claims.Descendants("claim").Where(c =>
                (string)c.Attribute("rank") != "deprecated" &&
                (string)c.Element("mainsnak")?.Attribute("snaktype") == "value").ToArray();

            var preferred = usable.Where(c => (string)c.Attribute("rank") == "preferred").ToArray();
            if (preferred.Length > 0)
                usable = preferred;

            var filenames = usable.Select(c => (string)c.Element("mainsnak")?.Element("datavalue")?.Attribute("value"))
                .Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.Ordinal).ToArray();
            if (filenames.Length == 0)
                return Array.Empty<RemoteImageInfo>();

            var images = new List<RemoteImageInfo>();
            foreach (var filename in filenames)
            {
                var data = await ReadXml("https://commons.wikimedia.org/w/api.php?action=query&format=xml&redirects=1&prop=imageinfo&iiprop=url%7Csize%7Cmime&titles=" +
                    Uri.EscapeDataString("File:" + filename), cancellationToken).ConfigureAwait(false);

                foreach (var image in data.Descendants("ii"))
                {
                    var mime = (string)image.Attribute("mime");
                    var url = (string)image.Attribute("url");
                    if ((mime != "image/jpeg" && mime != "image/png" && mime != "image/webp") ||
                        !IsCommonsImage(url))
                        continue;

                    // The original upload URL is stable; remove tracking query parameters.
                    var originalUrl = new Uri(url).GetLeftPart(UriPartial.Path);
                    if (images.Any(i => i.Url == originalUrl))
                        continue;

                    images.Add(new RemoteImageInfo
                    {
                        ProviderName = Name,
                        Type = ImageType.Primary,
                        Url = originalUrl,
                        Width = (int?)image.Attribute("width"),
                        Height = (int?)image.Attribute("height")
                    });
                }
            }

            return images;
        }

        public Task<HttpResponseInfo> GetImageResponse(string url, CancellationToken cancellationToken)
        {
            if (!IsCommonsImage(url))
                throw new ArgumentException("Only Wikimedia Commons image URLs are supported.", nameof(url));

            return imageClient.GetResponse(new HttpRequestOptions
            {
                Url = url,
                UserAgent = UserAgent,
                CancellationToken = cancellationToken
            });
        }

        private static bool IsCommonsImage(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo) &&
            uri.Host == "upload.wikimedia.org" &&
            uri.AbsolutePath.StartsWith("/wikipedia/commons/", StringComparison.Ordinal);

        private static async Task<XDocument> ReadXml(string url, CancellationToken token)
        {
            await Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    request.Headers.UserAgent.ParseAdd(UserAgent);
                    request.Headers.Accept.ParseAdd("application/xml");
                    using (var response = await Http.SendAsync(request, token).ConfigureAwait(false))
                    {
                        response.EnsureSuccessStatusCode();
                        var xml = XDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                        if (xml.Root?.Element("error") != null)
                            throw new HttpRequestException("Wikimedia API returned an error.");
                        return xml;
                    }
                }
            }
            finally
            {
                Gate.Release();
            }
        }
    }
}
