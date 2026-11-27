using System;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Emby.Plugin.Shuffle
{
    /// <summary>Builds properly shuffled episode playlists for series tagged "shuffle".</summary>
    public class Plugin : BasePlugin<BasePluginConfiguration>
    {
        public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
            : base(applicationPaths, xmlSerializer)
        {
        }

        public override string Name => "Shuffle Playlists";

        public override Guid Id => Guid.Parse("8f2c4a6e-1b3d-4e5f-9a7c-6d8e0f2b4c15");

        public override string Description => "Builds a shuffled playlist per user for each series tagged \"shuffle\": unwatched first, then least recently watched.";
    }
}
