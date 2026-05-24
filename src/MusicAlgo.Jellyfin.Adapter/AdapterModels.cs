using System;
using System.Collections.Generic;
using System.Linq;
using MusicAlgo.Recs.Core;

namespace MusicAlgo.Jellyfin.Adapter;

public sealed record JellyfinPlaylistSpec(
    string Name,
    string UserId,
    IReadOnlyList<string> TrackIds,
    string Description);

public sealed record JellyfinRecommendationSection(
    string Id,
    string Title,
    IReadOnlyList<TrackScore> Tracks);

public sealed record JellyfinSettings(
    string EmbeddingPath,
    string BillboardPath,
    int CandidateCount,
    int ResultCount,
    double BillboardMatchThreshold);

public interface IJellyfinPlaylistWriter
{
    void UpsertPlaylist(JellyfinPlaylistSpec spec);
}

public sealed class JellyfinRecommendationFacade
{
    private readonly RecommendationEngine _engine;
    private readonly BillboardMatcher _matcher;
    private readonly ITrackLibrary _library;

    public JellyfinRecommendationFacade(
        RecommendationEngine engine,
        BillboardMatcher matcher,
        ITrackLibrary library)
    {
        _engine = engine;
        _matcher = matcher;
        _library = library;
    }

    public RecommendationResult GetNextUp(
        string userId,
        string? seedTrackId,
        IReadOnlyList<string> sessionTrackIds,
        int candidateCount,
        int resultCount)
    {
        var request = new RecommendationRequest(
            userId,
            RecommendationMode.NextTrack,
            seedTrackId,
            sessionTrackIds,
            candidateCount,
            resultCount);

        return _engine.Recommend(request);
    }

    public RecommendationResult GetDiscovery(
        string userId,
        IReadOnlyList<string> sessionTrackIds,
        int candidateCount,
        int resultCount)
    {
        var request = new RecommendationRequest(
            userId,
            RecommendationMode.Discovery,
            SeedTrackId: null,
            SessionTrackIds: sessionTrackIds,
            candidateCount,
            resultCount);

        return _engine.Recommend(request);
    }

    public RecommendationResult GetLatestPlaylist(
        string userId,
        int candidateCount,
        int resultCount)
    {
        var request = new RecommendationRequest(
            userId,
            RecommendationMode.LatestPlaylist,
            SeedTrackId: null,
            SessionTrackIds: Array.Empty<string>(),
            candidateCount,
            resultCount);

        return _engine.Recommend(request);
    }

    public RecommendationResult GetRandomAlbum(
        string userId,
        int candidateCount,
        int resultCount)
    {
        var request = new RecommendationRequest(
            userId,
            RecommendationMode.RandomAlbum,
            SeedTrackId: null,
            SessionTrackIds: Array.Empty<string>(),
            candidateCount,
            resultCount);

        return _engine.Recommend(request);
    }

    public IReadOnlyList<JellyfinPlaylistSpec> BuildBillboardPlaylistsByYear(
        IReadOnlyList<BillboardEntry> entries,
        string userId,
        double threshold)
    {
        var matches = _matcher.MatchEntries(entries, _library.GetAllTracks(), threshold);
        return matches
            .GroupBy(match => match.Entry.ChartDate.Year)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var trackIds = group
                    .OrderBy(match => match.Entry.Rank)
                    .Select(match => match.TrackId)
                    .Distinct()
                    .ToList();

                return new JellyfinPlaylistSpec(
                    $"Billboard Hot 100 {group.Key}",
                    userId,
                    trackIds,
                    $"Auto-generated from Billboard Hot 100 {group.Key}.");
            })
            .ToList();
    }

    public IReadOnlyList<JellyfinPlaylistSpec> BuildBillboardPlaylistsByWeek(
        IReadOnlyList<BillboardEntry> entries,
        string userId,
        double threshold)
    {
        var matches = _matcher.MatchEntries(entries, _library.GetAllTracks(), threshold);
        return matches
            .GroupBy(match => match.Entry.ChartDate)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var trackIds = group
                    .OrderBy(match => match.Entry.Rank)
                    .Select(match => match.TrackId)
                    .Distinct()
                    .ToList();

                var label = group.Key.ToString("yyyy-MM-dd");
                return new JellyfinPlaylistSpec(
                    $"Billboard Hot 100 {label}",
                    userId,
                    trackIds,
                    $"Auto-generated from Billboard Hot 100 {label}.");
            })
            .ToList();
    }

    public IReadOnlyList<JellyfinRecommendationSection> BuildHomeSections(
        string userId,
        string? seedTrackId,
        IReadOnlyList<string> sessionTrackIds,
        int candidateCount,
        int resultCount)
    {
        var nextUp = GetNextUp(userId, seedTrackId, sessionTrackIds, candidateCount, resultCount);
        var discovery = GetDiscovery(userId, sessionTrackIds, candidateCount, resultCount);
        var latest = GetLatestPlaylist(userId, candidateCount, resultCount);

        return new List<JellyfinRecommendationSection>
        {
            new("next-up", "Next Up", nextUp.Tracks),
            new("discovery", "Discovery", discovery.Tracks),
            new("latest", "Latest", latest.Tracks)
        };
    }
}
