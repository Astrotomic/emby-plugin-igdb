using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Emby.IGDB
{
    [DataContract]
    internal sealed class IgdbGame
    {
        [DataMember(Name = "id")] public long Id { get; set; }
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "slug")] public string Slug { get; set; }
        [DataMember(Name = "summary")] public string Summary { get; set; }
        [DataMember(Name = "first_release_date")] public long? FirstReleaseDate { get; set; }
        [DataMember(Name = "genres")] public List<IgdbNamed> Genres { get; set; }
        [DataMember(Name = "platforms")] public List<IgdbNamed> Platforms { get; set; }
        [DataMember(Name = "rating")] public double? Rating { get; set; }
        [DataMember(Name = "aggregated_rating")] public double? CriticRating { get; set; }
        [DataMember(Name = "themes")] public List<IgdbNamed> Themes { get; set; }
        [DataMember(Name = "keywords")] public List<IgdbNamed> Keywords { get; set; }
        [DataMember(Name = "game_modes")] public List<IgdbNamed> GameModes { get; set; }
        [DataMember(Name = "player_perspectives")] public List<IgdbNamed> Perspectives { get; set; }
        [DataMember(Name = "collections")] public List<IgdbNamed> Collections { get; set; }
        [DataMember(Name = "franchises")] public List<IgdbNamed> Franchises { get; set; }
        [DataMember(Name = "involved_companies")] public List<IgdbCompany> Companies { get; set; }
        [DataMember(Name = "age_ratings")] public List<IgdbAgeRating> AgeRatings { get; set; }
        [DataMember(Name = "alternative_names")] public List<IgdbNamed> AlternativeNames { get; set; }
        [DataMember(Name = "cover")] public IgdbImage Cover { get; set; }
        [DataMember(Name = "artworks")] public List<IgdbImage> Artworks { get; set; }
        [DataMember(Name = "screenshots")] public List<IgdbImage> Screenshots { get; set; }
    }

    [DataContract]
    internal sealed class IgdbCompany
    {
        [DataMember(Name = "company")] public IgdbNamed Company { get; set; }
        [DataMember(Name = "developer")] public bool Developer { get; set; }
        [DataMember(Name = "publisher")] public bool Publisher { get; set; }
    }

    [DataContract]
    internal sealed class IgdbAgeRating
    {
        [DataMember(Name = "organization")] public IgdbNamed Organization { get; set; }
        [DataMember(Name = "rating_category")] public IgdbRatingCategory Category { get; set; }
    }

    [DataContract]
    internal sealed class IgdbRatingCategory
    {
        [DataMember(Name = "rating")] public string Rating { get; set; }
    }

    [DataContract]
    internal sealed class IgdbNamed { [DataMember(Name = "id")] public long Id { get; set; } [DataMember(Name = "name")] public string Name { get; set; } }
    [DataContract]
    internal sealed class IgdbImage { [DataMember(Name = "image_id")] public string ImageId { get; set; } }
    [DataContract]
    internal sealed class TwitchToken
    {
        [DataMember(Name = "access_token")] public string AccessToken { get; set; }
        [DataMember(Name = "expires_in")] public int ExpiresIn { get; set; }
    }

    internal static class IgdbClient
    {
        private const string Fields = "id,name,slug,summary,first_release_date,genres.name,platforms.name,cover.image_id,artworks.image_id,screenshots.image_id,rating,aggregated_rating,themes.name,keywords.name,game_modes.name,player_perspectives.name,collections.id,collections.name,franchises.id,franchises.name,involved_companies.company.name,involved_companies.developer,involved_companies.publisher,age_ratings.organization.name,age_ratings.rating_category.rating,alternative_names.name";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        private static string cachedClientId, cachedClientSecret, cachedToken;
        private static DateTime tokenExpirationUtc, nextRequestUtc;
        private static readonly Regex ImageIdPattern = new Regex(@"\A[a-zA-Z0-9_]{1,100}\z", RegexOptions.Compiled);
        internal static bool Configured => !string.IsNullOrWhiteSpace(Plugin.Instance?.Configuration?.ClientId) &&
            !string.IsNullOrWhiteSpace(Plugin.Instance?.Configuration?.ClientSecret);

        internal static async Task<IReadOnlyList<IgdbGame>> Search(string name, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(name) || !Configured) return Array.Empty<IgdbGame>();
            var clean = Regex.Replace(name.Trim(), @"\s+", " ");
            if (clean.Length > 180) return Array.Empty<IgdbGame>();
            return await Query("search \"" + Escape(clean) + "\"; fields " + Fields + "; limit 20;", token).ConfigureAwait(false);
        }

        internal static async Task<IReadOnlyList<IgdbGame>> ById(string id, CancellationToken token)
        {
            if (!long.TryParse(id, out var number) || number <= 0 || !Configured)
                return Array.Empty<IgdbGame>();
            return await Query("fields " + Fields + "; where id = " + number + "; limit 1;", token).ConfigureAwait(false);
        }

        internal static int? Year(IgdbGame game)
        {
            if (game?.FirstReleaseDate == null) return null;
            try { return DateTimeOffset.FromUnixTimeSeconds(game.FirstReleaseDate.Value).Year; }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        internal static string ImageUrl(string imageId, string size)
        {
            if (!ImageIdPattern.IsMatch(imageId ?? "")) return null;
            if (size != "cover_big" && size != "screenshot_huge") return null;
            return "https://images.igdb.com/igdb/image/upload/t_" + size + "/" + imageId + ".jpg";
        }

        internal static bool IsImageUrl(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            return uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
                string.IsNullOrEmpty(uri.UserInfo) && uri.Host == "images.igdb.com" &&
                Regex.IsMatch(uri.AbsolutePath, @"\A/igdb/image/upload/t_(cover_big|screenshot_huge)/[A-Za-z0-9_]{1,100}\.jpg\z") &&
                string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);
        }

        private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"")
            .Replace(";", " ").Replace("\r", " ").Replace("\n", " ");

        private static async Task<IReadOnlyList<IgdbGame>> Query(string query, CancellationToken cancellationToken)
        {
            await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var config = Plugin.Instance.Configuration;
                string clientId = config.ClientId.Trim(), secret = config.ClientSecret.Trim();
                if (clientId != cachedClientId || secret != cachedClientSecret || DateTime.UtcNow >= tokenExpirationUtc)
                    await Authenticate(clientId, secret, cancellationToken).ConfigureAwait(false);

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    var delay = nextRequestUtc - DateTime.UtcNow;
                    if (delay > TimeSpan.Zero) await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                    nextRequestUtc = DateTime.UtcNow.AddMilliseconds(350);
                    using (var request = new HttpRequestMessage(HttpMethod.Post, "https://api.igdb.com/v4/games"))
                    {
                        request.Headers.TryAddWithoutValidation("Client-ID", clientId);
                        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + cachedToken);
                        request.Content = new StringContent(query, Encoding.UTF8, "text/plain");
                        using (var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                        {
                            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
                            {
                                await Authenticate(clientId, secret, cancellationToken).ConfigureAwait(false);
                                continue;
                            }
                            if ((int)response.StatusCode == 429 && attempt == 0)
                            {
                                var retry = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
                                if (retry > TimeSpan.FromSeconds(10)) throw new HttpRequestException("IGDB rate limit exceeded (retry later).");
                                nextRequestUtc = DateTime.UtcNow.Add(retry);
                                continue;
                            }
                            response.EnsureSuccessStatusCode();
                            var data = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                            using (var stream = new MemoryStream(data))
                            {
                                var serializer = new DataContractJsonSerializer(typeof(List<IgdbGame>));
                                return (List<IgdbGame>)serializer.ReadObject(stream);
                            }
                        }
                    }
                }
                return Array.Empty<IgdbGame>();
            }
            finally { Gate.Release(); }
        }

        private static async Task Authenticate(string clientId, string secret, CancellationToken token)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Post, "https://id.twitch.tv/oauth2/token"))
            {
                request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = clientId, ["client_secret"] = secret, ["grant_type"] = "client_credentials"
                });
                using (var response = await Http.SendAsync(request, token).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    var data = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    using (var stream = new MemoryStream(data))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(TwitchToken));
                        var auth = (TwitchToken)serializer.ReadObject(stream);
                        if (string.IsNullOrWhiteSpace(auth.AccessToken))
                            throw new InvalidOperationException("Twitch OAuth did not return an access token.");
                        cachedClientId = clientId;
                        cachedClientSecret = secret;
                        cachedToken = auth.AccessToken;
                        tokenExpirationUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, auth.ExpiresIn - 120));
                    }
                }
            }
        }
    }
}
