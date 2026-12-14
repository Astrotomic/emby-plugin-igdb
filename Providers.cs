using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Providers;

namespace Emby.IGDB
{
    public sealed class IgdbGameProvider : IRemoteMetadataProvider<Game, GameInfo>, IHasSupportedExternalIdentifiers
    {
        private readonly ILogger logger;
        public IgdbGameProvider(ILogManager logs) { logger = logs.GetLogger("IGDB"); }
        public string Name => IgdbExternalId.ProviderKey;
        public string[] GetSupportedExternalIdentifiers() => new[] { Name };

        public async Task<MetadataResult<Game>> GetMetadata(GameInfo info, CancellationToken token)
        {
            var match = await FindExact(info, token).ConfigureAwait(false);
            if (match == null) return new MetadataResult<Game>();
            var game = new Game
            {
                Name = match.Name,
                Overview = match.Summary,
                ProductionYear = IgdbClient.Year(match),
                Genres = Names(match.Genres),
                CommunityRating = Score(match.Rating, 10),
                CriticRating = Score(match.CriticRating, 1),
                Studios = (match.Companies ?? new List<IgdbCompany>())
                    .Where(c => c != null && (c.Developer || c.Publisher))
                    .Select(c => c.Company?.Name).Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                Tags = Names(match.Themes, match.Keywords, match.GameModes, match.Perspectives, match.Collections, match.Franchises),
                OfficialRating = CountryRating(match, info.MetadataCountryCode)
            };
            if (match.FirstReleaseDate.HasValue)
            {
                try { game.PremiereDate = DateTimeOffset.FromUnixTimeSeconds(match.FirstReleaseDate.Value); }
                catch (ArgumentOutOfRangeException) { }
            }
            // Supply imported collection metadata; Emby owns collection creation and membership.
            game.ImportedCollections = CollectionLinks(match).ToArray();
            game.SetProviderId(Name, match.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return new MetadataResult<Game> { Item = game, HasMetadata = true };
        }

        public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(GameInfo info, CancellationToken token)
        {
            var id = info.GetProviderId(Name);
            var games = !string.IsNullOrWhiteSpace(id) ? await IgdbClient.ById(id, token).ConfigureAwait(false)
                : await IgdbClient.Search(info.Name, token).ConfigureAwait(false);
            return games.Where(g => !string.IsNullOrWhiteSpace(g.Name)).Select(g =>
            {
                var result = new RemoteSearchResult { Name = g.Name, SearchProviderName = Name };
                result.SetProviderId(Name, g.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return result;
            }).ToArray();
        }

        public Task<HttpResponseInfo> GetImageResponse(string url, CancellationToken token) =>
            throw new NotSupportedException("IGDB metadata searches do not return direct image responses.");

        private static IEnumerable<LinkedItemInfo> CollectionLinks(IgdbGame game)
        {
            var groups = new[] {
                new { Key = "IGDBCollection", Items = game.Collections },
                new { Key = "IGDBFranchise", Items = game.Franchises }
            };
            foreach (var group in groups)
            {
                foreach (var entry in (group.Items ?? new List<IgdbNamed>())
                    .Where(x => x != null && x.Id > 0 && !string.IsNullOrWhiteSpace(x.Name))
                    .GroupBy(x => x.Id).Select(x => x.First()))
                {
                    var link = new LinkedItemInfo { Name = entry.Name.Trim() };
                    link.SetProviderId(group.Key, entry.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    yield return link;
                }
            }
        }

        private static string[] Names(params List<IgdbNamed>[] groups) =>
            groups.Where(g => g != null).SelectMany(g => g)
                .Select(g => g?.Name?.Trim()).Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        private static float? Score(double? value, double divisor) =>
            value.HasValue && value.Value >= 0 && value.Value <= 100
                ? (float?)(value.Value / divisor) : null;

        private static string CountryRating(IgdbGame game, string country)
        {
            var code = (country ?? "").Trim().ToUpperInvariant();
            string board;
            switch (code)
            {
                case "DE": case "DEU": board = "USK"; break;
                case "US": case "USA": case "CA": case "CAN": board = "ESRB"; break;
                case "JP": case "JPN": board = "CERO"; break;
                case "AU": case "AUS": board = "ACB"; break;
                case "KR": case "KOR": board = "GRAC"; break;
                case "GB": case "GBR": case "FR": case "FRA": case "AT": case "AUT":
                case "CH": case "CHE": case "NL": case "NLD": case "ES": case "ESP":
                case "IT": case "ITA": case "BE": case "BEL": case "SE": case "SWE":
                case "NO": case "NOR": case "DK": case "DNK": case "FI": case "FIN":
                case "PL": case "POL": case "PT": case "PRT": case "IE": case "IRL": board = "PEGI"; break;
                default: board = null; break;
            }
            var available = (game.AgeRatings ?? new List<IgdbAgeRating>())
                .Where(r => !string.IsNullOrWhiteSpace(r?.Organization?.Name) &&
                    !string.IsNullOrWhiteSpace(r.Category?.Rating))
                .ToArray();
            var boards = new[] { board, "PEGI", "ESRB", "USK", "CERO", "ACB", "GRAC" }
                .Concat(available.Select(r => r.Organization.Name.Trim()).OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var candidate in boards)
            {
                var ratings = available
                    .Where(r => string.Equals(r.Organization.Name.Trim(), candidate, StringComparison.OrdinalIgnoreCase))
                    .Select(r => r.Category.Rating.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (ratings.Length != 1) continue;
                return ratings[0].StartsWith(candidate + " ", StringComparison.OrdinalIgnoreCase)
                    ? ratings[0] : candidate + " " + ratings[0];
            }
            return null;
        }

        private async Task<IgdbGame> FindExact(GameInfo info, CancellationToken token)
        {
            var id = info.GetProviderId(Name);
            if (!string.IsNullOrWhiteSpace(id))
            {
                var byId = await IgdbClient.ById(id, token).ConfigureAwait(false);
                return byId.Count == 1 ? byId[0] : null;
            }
            if (string.IsNullOrWhiteSpace(info.Name)) return null;
            var platform = IgdbMatching.ResolvePlatform(info.Path, info.GameSystem, out var reason);
            if (platform == null)
            {
                logger.Warn("IGDB automatic match rejected: title={0}; path={1}; reason={2}", info.Name, info.Path, reason);
                return null;
            }
            var found = await IgdbClient.Search(info.Name, token).ConfigureAwait(false);
            var exact = found.Where(g => IgdbMatching.TitleEquals(info.Name, g.Name) ||
                Names(g.AlternativeNames).Any(n => IgdbMatching.TitleEquals(info.Name, n))).ToArray();
            var eligible = exact.Where(g => IgdbMatching.SupportsPlatform(g, platform)).ToArray();
            if (info.Year.HasValue)
                eligible = eligible.Where(g => IgdbClient.Year(g) == info.Year).ToArray();
            if (eligible.Length == 1) return eligible[0];
            logger.Info("IGDB automatic match rejected: title={0}; path={1}; platform={2}; year={3}; reason={4}; candidates={5}",
                info.Name, info.Path, platform, info.Year,
                eligible.Length == 0 ? "no unique title/platform/year match" : "ambiguous matches",
                IgdbMatching.DescribeCandidates(found));
            return null;
        }
    }
}
