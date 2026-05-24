using System;
using System.Collections.Generic;

namespace MusicAlgo.Recs.Core;

public enum RecommendationMode
{
    NextTrack,
    RandomAlbum,
    Discovery,
    LatestPlaylist
}

public sealed record PlayEvent(
    string UserId,
    string TrackId,
    DateTimeOffset TimestampUtc,
    int PlayedSeconds,
    int TrackDurationSeconds,
    bool Completed,
    bool Skipped)
{
    public double CompletionRatio => TrackDurationSeconds <= 0
        ? 0d
        : Math.Clamp((double)PlayedSeconds / TrackDurationSeconds, 0d, 1d);
}

public sealed record TrackMetadata(
    string TrackId,
    string Title,
    string Artist,
    string Album,
    string AlbumId,
    int DurationSeconds,
    DateTimeOffset? ReleaseDateUtc,
    IReadOnlyList<string> Genres);

public sealed record BillboardEntry(
    DateTime ChartDate,
    int Rank,
    string Title,
    string Artist);

public sealed record BillboardMatch(
    BillboardEntry Entry,
    string TrackId,
    double Score);

public sealed record TrackScore(
    string TrackId,
    double Score,
    string Reason);

public sealed record RecommendationRequest(
    string UserId,
    RecommendationMode Mode,
    string? SeedTrackId,
    IReadOnlyList<string> SessionTrackIds,
    int CandidateCount,
    int ResultCount);

public sealed record RecommendationResult(
    IReadOnlyList<TrackScore> Tracks);
