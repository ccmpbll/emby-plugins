using System;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Emby.Plugin.NoTrailers
{
    /// <summary>Removes remote (YouTube) trailer links from library items.</summary>
    public class Plugin : BasePlugin<BasePluginConfiguration>
    {
        public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
            : base(applicationPaths, xmlSerializer)
        {
        }

        public override string Name => "No Trailers";

        public override Guid Id => Guid.Parse("5b0e7d1c-3f6a-4c2e-9a8b-2d4f6e1a7c93");

        public override string Description => "Strips remote trailer links from movies, series and episodes so the Trailer button never shows.";
    }
}
