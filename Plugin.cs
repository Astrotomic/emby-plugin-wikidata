using System;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;

namespace Emby.Wikidata
{
    public sealed class Plugin : BasePlugin
    {
        public override Guid Id => new Guid("f34447cb-531b-4ce0-a0bc-80a577278c22");
        public override string Name => "Wikidata";
        public override string Description => "Add Wikidata identifiers and metadata to people and music artists.";
    }

    public sealed class WikidataExternalId : IExternalId
    {
        public const string ProviderKey = "Wikidata";
        public string Name => ProviderKey;
        public string Key => ProviderKey;
        public string UrlFormatString => "https://www.wikidata.org/wiki/{0}";
        public bool Supports(IHasProviderIds item) => item is Person || item is MusicArtist;
    }
}
