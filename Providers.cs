using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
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
                Genres = match.Genres?.Select(g => g.Name).Where(g => !string.IsNullOrWhiteSpace(g)).Distinct().ToArray()
            };
            if (match.FirstReleaseDate.HasValue)
            {
                try { game.PremiereDate = DateTimeOffset.FromUnixTimeSeconds(match.FirstReleaseDate.Value); }
                catch (ArgumentOutOfRangeException) { }
            }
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

        private async Task<IgdbGame> FindExact(GameInfo info, CancellationToken token)
        {
            var id = info.GetProviderId(Name);
            if (!string.IsNullOrWhiteSpace(id))
            {
                var byId = await IgdbClient.ById(id, token).ConfigureAwait(false);
                return byId.Count == 1 ? byId[0] : null;
            }
            if (string.IsNullOrWhiteSpace(info.Name)) return null;
            var found = await IgdbClient.Search(info.Name, token).ConfigureAwait(false);
            var exact = found.Where(g => string.Equals(g.Name?.Trim(), info.Name.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
            if (info.Year.HasValue)
            {
                var year = exact.Where(g => IgdbClient.Year(g) == info.Year).ToArray();
                if (year.Length == 1) return year[0];
                if (year.Length > 1) return null;
            }
            if (exact.Length == 1) return exact[0];
            if (exact.Length > 1)
                logger.Debug("Ambiguous IGDB match for {0}: {1} exact title matches. Use Identify to select an IGDB ID.", info.Name, exact.Length);
            return null;
        }
    }
}
