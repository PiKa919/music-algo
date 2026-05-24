using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MusicAlgo.Recs.Core;

var dataDir = Path.Combine("data", "sample");
var tracksPath = Path.Combine(dataDir, "tracks.json");
var eventsPath = Path.Combine(dataDir, "play_events.json");
var embeddingsPath = Path.Combine(dataDir, "embeddings.json");

if (!File.Exists(tracksPath) || !File.Exists(eventsPath) || !File.Exists(embeddingsPath))
{
    Console.WriteLine("Sample data not found. Run tools/sample_data_generate.py first.");
    return;
}

var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

var tracks = JsonSerializer.Deserialize<List<TrackMetadata>>(
    File.ReadAllText(tracksPath), options) ?? new List<TrackMetadata>();

var events = JsonSerializer.Deserialize<List<PlayEvent>>(
    File.ReadAllText(eventsPath), options) ?? new List<PlayEvent>();

var embeddingStore = JsonEmbeddingStore.Load(embeddingsPath);

var library = new InMemoryTrackLibrary(tracks);
var playStore = new InMemoryPlayEventStore(events);
var annIndex = new BruteForceAnnIndex(embeddingStore);

var engine = new RecommendationEngine(
    new ContentBasedRecommender(embeddingStore, annIndex),
    new CollaborativeRecommender(),
    new UserEmbeddingUpdater(),
    new RecencyRanker(new SystemClock()),
    playStore,
    library,
    embeddingStore);

var userId = "user-1";
var sessionTrackIds = events
    .Where(e => e.UserId == userId)
    .OrderByDescending(e => e.TimestampUtc)
    .Take(5)
    .Select(e => e.TrackId)
    .ToList();

var request = new RecommendationRequest(
    userId,
    RecommendationMode.NextTrack,
    sessionTrackIds.FirstOrDefault(),
    sessionTrackIds,
    CandidateCount: 50,
    ResultCount: 10);

var result = engine.Recommend(request);

Console.WriteLine("Top recommendations:");
foreach (var trackScore in result.Tracks)
{
    if (!library.TryGetTrack(trackScore.TrackId, out var track))
    {
        continue;
    }

    Console.WriteLine(
        $"{track.Title} - {track.Artist} | score={trackScore.Score:F3} | {trackScore.Reason}");
}

sealed class InMemoryPlayEventStore : IPlayEventStore
{
    private readonly List<PlayEvent> _events;

    public InMemoryPlayEventStore(List<PlayEvent> events)
    {
        _events = events;
    }

    public IReadOnlyList<PlayEvent> GetRecentEvents(string userId, TimeSpan window)
    {
        var cutoff = DateTimeOffset.UtcNow - window;
        return _events
            .Where(e => e.UserId == userId && e.TimestampUtc >= cutoff)
            .ToList();
    }
}

sealed class InMemoryTrackLibrary : ITrackLibrary
{
    private readonly Dictionary<string, TrackMetadata> _tracks;

    public InMemoryTrackLibrary(List<TrackMetadata> tracks)
    {
        _tracks = tracks.ToDictionary(track => track.TrackId, track => track);
    }

    public IReadOnlyList<TrackMetadata> GetAllTracks() => _tracks.Values.ToList();

    public bool TryGetTrack(string trackId, out TrackMetadata track) =>
        _tracks.TryGetValue(trackId, out track!);
}
