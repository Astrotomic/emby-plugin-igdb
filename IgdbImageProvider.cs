using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace Emby.IGDB
{
    public sealed class IgdbImageProvider : IRemoteImageProvider, IHasOrder
    {
        private readonly IHttpClient imageClient;
        public IgdbImageProvider(IHttpClient imageClient) { this.imageClient = imageClient; }
        public string Name => IgdbExternalId.ProviderKey;
        public int Order => 90;
        public bool Supports(BaseItem item) => item is Game;
        public IEnumerable<ImageType> GetSupportedImages(BaseItem item) =>
            Supports(item) ? new[] { ImageType.Primary, ImageType.Backdrop } : Array.Empty<ImageType>();

        public async Task<IEnumerable<RemoteImageInfo>> GetImages(BaseItem item, LibraryOptions libraryOptions, CancellationToken token)
        {
            if (!Supports(item)) return Array.Empty<RemoteImageInfo>();
            var id = item.GetProviderId(Name);
            var games = await IgdbClient.ById(id, token).ConfigureAwait(false);
            if (games.Count != 1) return Array.Empty<RemoteImageInfo>();
            var game = games[0];
            var images = new List<RemoteImageInfo>();
            Add(images, game.Cover?.ImageId, "cover_big", ImageType.Primary);
            foreach (var art in game.Artworks ?? new List<IgdbImage>())
                Add(images, art.ImageId, "screenshot_huge", ImageType.Backdrop);
            foreach (var shot in game.Screenshots ?? new List<IgdbImage>())
                Add(images, shot.ImageId, "screenshot_huge", ImageType.Backdrop);
            return images;
        }

        private void Add(List<RemoteImageInfo> images, string id, string size, ImageType imageType)
        {
            var url = IgdbClient.ImageUrl(id, size);
            if (url == null || images.Any(i => i.Url == url)) return;
            images.Add(new RemoteImageInfo { ProviderName = Name, Type = imageType, Url = url });
        }

        public Task<HttpResponseInfo> GetImageResponse(string url, CancellationToken token)
        {
            if (!IgdbClient.IsImageUrl(url))
                throw new ArgumentException("Only validated IGDB image URLs are supported.", nameof(url));
            return imageClient.GetResponse(new HttpRequestOptions
            {
                Url = url,
                CancellationToken = token,
                UserAgent = "Emby.IGDB/0.1 (+https://github.com/Astrotomic/emby-plugin-igdb)"
            });
        }
    }
}
