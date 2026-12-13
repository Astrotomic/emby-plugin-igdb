using System;
using System.Collections.Generic;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Emby.IGDB
{
    public class PluginConfiguration : BasePluginConfiguration
    {
        public string ClientId { get; set; } = string.Empty;
        public string ClientSecret { get; set; } = string.Empty;
    }

    public sealed class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
    {
        public static Plugin Instance { get; private set; }

        public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
            : base(applicationPaths, xmlSerializer) { Instance = this; }

        public override Guid Id => new Guid("7ba62f99-24c1-466d-a7a8-45917cd092cc");
        public override string Name => "IGDB";
        public override string Description => "IGDB game metadata and artwork for Emby Games libraries.";

        public IEnumerable<PluginPageInfo> GetPages()
        {
            yield return new PluginPageInfo
            {
                Name = "igdb-config",
                DisplayName = "IGDB",
                IsMainConfigPage = true,
                EmbeddedResourcePath = GetType().Namespace + ".Configuration.config.html"
            };
            yield return new PluginPageInfo
            {
                Name = "igdbconfigjs",
                EmbeddedResourcePath = GetType().Namespace + ".Configuration.config.js"
            };
        }
    }

    public sealed class IgdbExternalId : IExternalId
    {
        public const string ProviderKey = "IGDB";
        public string Name => ProviderKey;
        public string Key => ProviderKey;
        // IGDB web pages use a slug; a numeric IGDB ID does not form a valid web URL.
        public string UrlFormatString => null;
        public bool Supports(IHasProviderIds item) => item is Game;
    }
}
