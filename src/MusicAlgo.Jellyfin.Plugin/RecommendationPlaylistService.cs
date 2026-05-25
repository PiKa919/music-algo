using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MusicAlgo.Jellyfin.Adapter;

namespace MusicAlgo.Jellyfin.Plugin;

public sealed class RecommendationPlaylistService
{
    private readonly ILogger<RecommendationPlaylistService> _logger;
    private readonly JellyfinRecommendationFacade _facade;
    private readonly IJellyfinPlaylistWriter _playlistWriter;

    public RecommendationPlaylistService(
        ILogger<RecommendationPlaylistService> logger,
        JellyfinRecommendationFacade facade,
        IJellyfinPlaylistWriter playlistWriter)
    {
        _logger = logger;
        _facade = facade;
        _playlistWriter = playlistWriter;
    }

    public void RefreshPlaylists(string userId)
    {
        Task.Run(() =>
        {
            try
            {
                _logger.LogInformation("Refreshing smart playlists for user: {UserId}", userId);

                var config = MusicAlgoPlugin.Instance?.Configuration;
                var candidates = config?.CandidateCount ?? 80;
                var results = config?.ResultCount ?? 20;

                // 1. Refresh "Discovery"
                var discovery = _facade.GetDiscovery(userId, Array.Empty<string>(), candidates, results);
                if (discovery.Tracks.Count > 0)
                {
                    var spec = new JellyfinPlaylistSpec(
                        "MusicAlgo - Discovery",
                        userId,
                        discovery.Tracks.Select(t => t.TrackId).ToList(),
                        "Your dynamic music discovery recommendations, learned from your live playbacks."
                    );
                    _playlistWriter.UpsertPlaylist(spec);
                }

                // 2. Refresh "Next Up"
                var nextUp = _facade.GetNextUp(userId, null, Array.Empty<string>(), candidates, results);
                if (nextUp.Tracks.Count > 0)
                {
                    var spec = new JellyfinPlaylistSpec(
                        "MusicAlgo - Next Up",
                        userId,
                        nextUp.Tracks.Select(t => t.TrackId).ToList(),
                        "Dynamic transitions based on your latest musical taste context."
                    );
                    _playlistWriter.UpsertPlaylist(spec);
                }

                // 3. Refresh "Latest Favorites"
                var latest = _facade.GetLatestPlaylist(userId, candidates, results);
                if (latest.Tracks.Count > 0)
                {
                    var spec = new JellyfinPlaylistSpec(
                        "MusicAlgo - Latest Favorites",
                        userId,
                        latest.Tracks.Select(t => t.TrackId).ToList(),
                        "Your favorite tracks dynamically decay-weighted over the last 30 days."
                    );
                    _playlistWriter.UpsertPlaylist(spec);
                }

                _logger.LogInformation("Successfully updated all smart playlists for user: {UserId}", userId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while refreshing smart playlists for user: {UserId}", userId);
            }
        });
    }
}
