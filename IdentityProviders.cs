using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;

namespace Emby.Wikidata
{
    public sealed class PersonIdentityProvider : WikidataIdentityProvider<Person, PersonLookupInfo> { }
    public sealed class ArtistIdentityProvider : WikidataIdentityProvider<MusicArtist, ArtistInfo> { }

    // Custom providers can enrich the item after the usual metadata fetchers have run.
    public abstract class WikidataIdentityProvider<TItem, TInfo> : ICustomMetadataProvider<TItem>, IHasOrder
        where TItem : BaseItem, IHasLookupInfo<TInfo>
        where TInfo : ItemLookupInfo, new()
    {
        public string Name => "Wikidata identity enrichment";
        public int Order => 99;

        public async Task<ItemUpdateType> FetchAsync(MetadataResult<TItem> result,
            MetadataRefreshOptions options, LibraryOptions libraryOptions, CancellationToken token)
        {
            var item = result.Item;
            if (item == null || item.IsLocked || options.MetadataRefreshMode == MetadataRefreshMode.ValidationOnly ||
                !string.IsNullOrWhiteSpace(item.GetProviderId(WikidataExternalId.ProviderKey)))
                return ItemUpdateType.None;

            var lookup = ((IHasLookupInfo<TInfo>)item).GetLookupInfo(libraryOptions);
            var match = await WikidataLookup.Find(lookup, item is Person, token, item).ConfigureAwait(false);
            if (match == null)
                return ItemUpdateType.None;

            item.SetProviderId(WikidataExternalId.ProviderKey, match.Id);
            return ItemUpdateType.MetadataDownload;
        }
    }
}
