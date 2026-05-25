using System;
using System.Collections.Generic;
using System.IO;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MusicAlgo.Recs.Core;
using MusicAlgo.Jellyfin.Adapter;

namespace MusicAlgo.Jellyfin.Plugin;

public sealed class MusicAlgoPluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection services, IServerApplicationHost applicationHost)
    {
        // 1. Hosted Background Services
        services.AddHostedService<PlaybackEventService>();

        // 2. PlayEvent Storage and Library Metadata
        services.AddSingleton<ITrackLibrary, JellyfinTrackLibrary>();
        services.AddSingleton<IPlayEventStore, StreamingPlayEventStore>(); // Incremental caching store

        // 3. System Utilities
        services.AddSingleton<IClock, SystemClock>();

        // 4. Dynamic Embedding Store (config-driven path resolution with Cold-Start wrapper)
        services.AddSingleton<IEmbeddingStore>(sp =>
        {
            var config = MusicAlgoPlugin.Instance?.Configuration;
            var path = config?.EmbeddingPath ?? "data/embeddings.json";

            if (!Path.IsPathRooted(path))
            {
                var basePath = MusicAlgoPlugin.Instance?.DataFolderPath;
                if (!string.IsNullOrWhiteSpace(basePath))
                {
                    var resolved = Path.Combine(basePath, path);
                    if (File.Exists(resolved))
                    {
                        path = resolved;
                    }
                    else
                    {
                        // Development workspace fallback
                        resolved = Path.Combine(Directory.GetCurrentDirectory(), path);
                        if (File.Exists(resolved))
                        {
                            path = resolved;
                        }
                    }
                }
            }

            IEmbeddingStore baseStore;
            try
            {
                if (File.Exists(path))
                {
                    baseStore = JsonEmbeddingStore.Load(path);
                }
                else
                {
                    baseStore = new InMemoryEmbeddingStore(new Dictionary<string, float[]>());
                }
            }
            catch (Exception ex)
            {
                var logger = sp.GetService<ILogger<MusicAlgoPluginServiceRegistrator>>();
                logger?.LogError(ex, "Failed to load track embeddings from: {Path}", path);
                baseStore = new InMemoryEmbeddingStore(new Dictionary<string, float[]>());
            }

            var library = sp.GetRequiredService<ITrackLibrary>();
            return new ColdStartEmbeddingStore(baseStore, library);
        });

        // 5. Vector Search Index (Vantage-Point Tree O(log N) metric index)
        services.AddSingleton<IAnnIndex, VpTreeAnnIndex>();

        // 6. Recommendation Layers
        services.AddSingleton<ContentBasedRecommender>();
        services.AddSingleton<CollaborativeRecommender>();
        services.AddSingleton<UserEmbeddingUpdater>();
        services.AddSingleton<RecencyRanker>();
        services.AddSingleton<BillboardMatcher>();

        // 7. Core Recommendation Engine
        services.AddSingleton<RecommendationEngine>();

        // 8. Adapter Facade (for external Jellyfin APIs/Controllers)
        services.AddSingleton<JellyfinRecommendationFacade>();

        // 9. Playlist Writers & Automatic Refreshers
        services.AddSingleton<IJellyfinPlaylistWriter, JellyfinPlaylistWriter>();
        services.AddSingleton<RecommendationPlaylistService>();
    }
}
