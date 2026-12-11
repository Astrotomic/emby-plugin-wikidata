# Emby Wikidata

Wikidata metadata provider for Emby Server 4.10.3.0. Registers a Wikidata ID and an external page link for people and music artists. The first implementation targets the 4.10.0.24-beta2 plugin SDK.

## Build and install

Run `dotnet build Emby.Wikidata.csproj -c Release` or download the **Emby.Wikidata** artifact from a successful Actions run. Copy the extracted `Emby.Wikidata.dll` into the server's plugins directory and restart Emby.

## Try one record

Enable Wikidata where Emby offers metadata downloaders and place it after your preferred providers. Open a person with a TMDB, IMDb or TVDB person ID, or a music artist with a MusicBrainz, TheAudioDB or Discogs artist ID. Refresh missing metadata. Check the Wikidata ID in Edit Metadata and follow the Wikidata link from the details page. For an explicit lookup, enter a QID such as `Q5608` in Identify. Repeat with the corresponding artist and verify the saved IDs after restarting.

The provider returns a localized label and short Wikidata description, with English fallback. For people it also reads unambiguous Gregorian birth and death dates with day precision. Emby handles field merging according to provider order and the refresh mode you choose.

Automatic matches use external identifiers that are present when Emby calls the provider. Starting in 0.1.1, a late-running custom provider named Wikidata identity enrichment also fills missing Wikidata IDs from the existing record after the ordinary providers run, without modifying other metadata. Existing Wikidata IDs and locked records are left alone. Multiple distinct candidate items produce no result. Queries go to the public Wikidata Query Service and are serialized across both providers. This build is intended for individual refreshes before a library-wide rollout.

Full Wikipedia biographies, aliases, and navigation between local records are outside this first implementation.
