using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace Emby.Wikidata
{
    public sealed class PersonProvider : WikidataProvider<Person, PersonLookupInfo> { }
    public sealed class ArtistProvider : WikidataProvider<MusicArtist, ArtistInfo> { }

    public abstract class WikidataProvider<TItem, TInfo> : IRemoteMetadataProvider<TItem, TInfo>,
        IHasSupportedExternalIdentifiers
        where TItem : BaseItem, IHasLookupInfo<TInfo>, new()
        where TInfo : ItemLookupInfo, new()
    {
        public string Name => WikidataExternalId.ProviderKey;
        public string[] GetSupportedExternalIdentifiers() => new[] { Name };

        public async Task<MetadataResult<TItem>> GetMetadata(TInfo info, CancellationToken token)
        {
            var match = await WikidataLookup.Find(info, typeof(TItem) == typeof(Person), token).ConfigureAwait(false);
            if (match == null)
                return new MetadataResult<TItem>();

            var item = new TItem { Name = match.Label, Overview = match.Description };
            item.SetProviderId(Name, match.Id);
            if (typeof(TItem) == typeof(Person))
            {
                item.PremiereDate = match.Birth;
                item.EndDate = match.Death;
            }
            return new MetadataResult<TItem> { Item = item, HasMetadata = true };
        }

        public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(TInfo info, CancellationToken token)
        {
            var match = await WikidataLookup.Find(info, typeof(TItem) == typeof(Person), token).ConfigureAwait(false);
            if (match == null)
                return Array.Empty<RemoteSearchResult>();

            var result = new RemoteSearchResult { Name = match.Label, SearchProviderName = Name };
            result.SetProviderId(Name, match.Id);
            return new[] { result };
        }

        // Search results from this provider never advertise an image URL.
        public Task<HttpResponseInfo> GetImageResponse(string url, CancellationToken token) =>
            throw new NotSupportedException("Wikidata search results have no image.");
    }
}
