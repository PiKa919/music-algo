using System;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Serialization;

namespace MusicAlgo.Jellyfin.Plugin;

public sealed class MusicAlgoPlugin : BasePlugin<PluginConfiguration>
{
    public MusicAlgoPlugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public static MusicAlgoPlugin? Instance { get; private set; }

    public override string Name => "Music Algo";

    public override Guid Id => Guid.Parse("f2d5c8d8-2c50-4b7d-9c1f-0b20961c1c2e");

    public override string Description => "Recommendation engine integration for Jellyfin.";
}
