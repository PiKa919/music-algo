using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
using MusicAlgo.Recs.Core;

namespace MusicAlgo.Jellyfin.Plugin;

public sealed class MusicAlgoPluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection services, IServerApplicationHost applicationHost)
    {
        services.AddHostedService<PlaybackEventService>();
        services.AddSingleton<ITrackLibrary, JellyfinTrackLibrary>();
    }
}
