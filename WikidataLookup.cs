using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;

namespace Emby.Wikidata
{
    internal sealed class WikidataMatch
    {
        public string Id, Label, Description;
        public DateTime? Birth, Death;
    }

    internal static class WikidataLookup
    {
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1);
        private static readonly XNamespace Results = "http://www.w3.org/2005/sparql-results#";
        private static readonly Regex Qid = new Regex(@"\AQ[1-9][0-9]{0,15}\z");
        private static DateTime nextRequestUtc;

        internal static async Task<WikidataMatch> Find(ItemLookupInfo info, bool person, CancellationToken token, IHasProviderIds ids = null)
        {
            string subject = Subjects(ids ?? info, person);
            if (subject == null)
                return null;

            string lang = info.MetadataLanguage ?? "en";
            if (!Regex.IsMatch(lang, @"\A[a-zA-Z]{2,3}(-[a-zA-Z0-9]{2,8})*\z"))
                lang = "en";

            string query = $@"SELECT ?item ?label ?description ?birth ?death ?human WHERE {{
                {subject}
                BIND(EXISTS {{ ?item wdt:P31 wd:Q5 }} AS ?human)
                OPTIONAL {{ ?item rdfs:label ?local FILTER(LANGMATCHES(LANG(?local), '{lang}')) }}
                OPTIONAL {{ ?item rdfs:label ?english FILTER(LANG(?english) = 'en') }}
                BIND(COALESCE(?local, ?english) AS ?label)
                OPTIONAL {{ ?item schema:description ?summary FILTER(LANGMATCHES(LANG(?summary), '{lang}')) }}
                OPTIONAL {{ ?item schema:description ?fallback FILTER(LANG(?fallback) = 'en') }}
                BIND(COALESCE(?summary, ?fallback) AS ?description)
                {ExactDate("P569", "birth")}
                {ExactDate("P570", "death")}
            }}";

            using (var request = new HttpRequestMessage(HttpMethod.Get,
                "https://query.wikidata.org/sparql?query=" + Uri.EscapeDataString(query)))
            {
                request.Headers.Accept.ParseAdd("application/sparql-results+xml");
                request.Headers.UserAgent.ParseAdd("Emby.Wikidata/0.1 (+https://github.com/Astrotomic/emby-plugin-wikidata)");
                await Gate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    var delay = nextRequestUtc - DateTime.UtcNow;
                    if (delay > TimeSpan.Zero)
                        await Task.Delay(delay, token).ConfigureAwait(false);
                    nextRequestUtc = DateTime.UtcNow.AddSeconds(1);
                    using (var response = await Http.SendAsync(request, token).ConfigureAwait(false))
                    {
                        if (response.Headers.RetryAfter != null)
                            nextRequestUtc = response.Headers.RetryAfter.Date?.UtcDateTime ??
                                DateTime.UtcNow.Add(response.Headers.RetryAfter.Delta ?? TimeSpan.FromSeconds(60));
                        response.EnsureSuccessStatusCode();
                        var xml = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return Parse(xml, person);
                    }
                }
                finally { Gate.Release(); }
            }
        }

        private static string Subjects(IHasProviderIds info, bool person)
        {
            string qid = info.GetProviderId(WikidataExternalId.ProviderKey)?.Trim();
            if (!string.IsNullOrEmpty(qid))
                return Qid.IsMatch(qid) ? $"VALUES ?item {{ wd:{qid} }}" : null;

            var patterns = new List<string>();
            if (person)
            {
                Add(patterns, "P345", info.GetProviderId("Imdb"), @"nm[0-9]{1,12}");
                Add(patterns, "P4985", info.GetProviderId("Tmdb"), @"[0-9]{1,12}");
                Add(patterns, "P7920", info.GetProviderId("Tvdb"), @"[0-9]{1,12}");
            }
            else
            {
                if (Guid.TryParseExact(info.GetProviderId("MusicBrainzArtist"), "D", out var mbid))
                    patterns.Add($"{{ ?item wdt:P434 '{mbid:D}' }}");
                Add(patterns, "P2850", info.GetProviderId("AudioDbArtist"), @"[0-9]{1,12}");
                Add(patterns, "P1953", info.GetProviderId("DiscogsArtist"), @"[0-9]{1,12}");
            }
            if (patterns.Count == 0)
                return null;

            return "{ SELECT DISTINCT ?item WHERE { " + string.Join(" UNION ", patterns) + " } LIMIT 2 }";
        }

        private static void Add(List<string> patterns, string property, string id, string pattern)
        {
            if (id != null && Regex.IsMatch(id, @"\A" + pattern + @"\z"))
                patterns.Add($"{{ ?item wdt:{property} '{id}' }}");
        }

        private static string ExactDate(string property, string variable) =>
            $@"OPTIONAL {{ ?item p:{property} ?{variable}Statement .
                ?{variable}Statement a wikibase:BestRank ; psv:{property} ?{variable}Value .
                ?{variable}Value wikibase:timeValue ?{variable} ;
                    wikibase:timePrecision 11 ; wikibase:timeCalendarModel wd:Q1985727 . }}";

        private static WikidataMatch Parse(string xml, bool person)
        {
            var rows = XDocument.Parse(xml).Descendants(Results + "result").ToArray();
            string[] subjects = rows.Select(r => Value(r, "item")).Distinct().ToArray();
            if (subjects.Length != 1 || !Uri.TryCreate(subjects[0], UriKind.Absolute, out var uri))
                return null;
            var id = uri.Segments.Last();
            var first = rows[0];
            var label = Value(first, "label");
            if (!Qid.IsMatch(id) || label == null || (person && Value(first, "human") != "true"))
                return null;
            return new WikidataMatch
            {
                Id = id, Label = label, Description = Value(first, "description"),
                Birth = Date(rows, "birth"), Death = Date(rows, "death")
            };
        }

        private static string Value(XElement row, string name) =>
            row.Elements(Results + "binding").FirstOrDefault(b => (string)b.Attribute("name") == name)
                ?.Elements().FirstOrDefault()?.Value;

        private static DateTime? Date(XElement[] rows, string name)
        {
            var dates = rows.Select(r => Value(r, name)).Where(v => v != null).Distinct().ToArray();
            if (dates.Length == 1 && DateTime.TryParse(dates[0], CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date))
                return date;
            return null;
        }
    }
}
