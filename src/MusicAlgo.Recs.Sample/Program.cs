using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using MusicAlgo.Recs.Core;

var tracksPath = Path.Combine("data", "sample", "tracks.json");
var eventsPath = Path.Combine("data", "training", "play_events_50000.json");
var embeddingsPath = Path.Combine("data", "training", "track_embeddings.json");

if (!File.Exists(eventsPath) || !File.Exists(embeddingsPath))
{
    Console.WriteLine("Trained custom data not found in data/training. Falling back to sample data.");
    eventsPath = Path.Combine("data", "sample", "play_events.json");
    embeddingsPath = Path.Combine("data", "sample", "embeddings.json");
}

if (!File.Exists(tracksPath) || !File.Exists(eventsPath) || !File.Exists(embeddingsPath))
{
    Console.WriteLine("Data files not found. Please run the training script first.");
    return;
}

Console.WriteLine("==================================================");
Console.WriteLine("MusicAlgo Recommendation Engine - Performance Test");
Console.WriteLine("==================================================");
Console.WriteLine($"Tracks:      {tracksPath}");
Console.WriteLine($"Events:      {eventsPath}");
Console.WriteLine($"Embeddings:  {embeddingsPath}");
Console.WriteLine("--------------------------------------------------");

var loadWatch = Stopwatch.StartNew();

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

loadWatch.Stop();
Console.WriteLine($"Loaded dataset in: {loadWatch.Elapsed.TotalMilliseconds:F2} ms");
Console.WriteLine($"Unique Users: {events.Select(e => e.UserId).Distinct().Count()}");
Console.WriteLine($"Play Events:  {events.Count}");
Console.WriteLine($"Track Catalog: {tracks.Count}");
Console.WriteLine("==================================================");

// Find a user with active sessions
var userId = events.FirstOrDefault()?.UserId ?? "user-1";
var sessionTrackIds = events
    .Where(e => e.UserId == userId)
    .OrderByDescending(e => e.TimestampUtc)
    .Take(5)
    .Select(e => e.TrackId)
    .ToList();

Console.WriteLine($"Testing recommendations for User: {userId}");
Console.WriteLine($"Recent Session Tracks: {sessionTrackIds.Count}");

var modes = new[]
{
    RecommendationMode.NextTrack,
    RecommendationMode.Discovery,
    RecommendationMode.LatestPlaylist,
    RecommendationMode.RandomAlbum
};

foreach (var mode in modes)
{
    Console.WriteLine();
    Console.WriteLine($"--- Mode: {mode} ---");

    var recWatch = Stopwatch.StartNew();
    
    var request = new RecommendationRequest(
        userId,
        mode,
        sessionTrackIds.FirstOrDefault(),
        sessionTrackIds,
        CandidateCount: 50,
        ResultCount: 5);

    var result = engine.Recommend(request);
    recWatch.Stop();

    Console.WriteLine($"Recommendation latency: {recWatch.Elapsed.TotalMilliseconds:F3} ms");

    if (result.Tracks.Count == 0)
    {
        Console.WriteLine("No recommendations generated.");
        continue;
    }

    foreach (var trackScore in result.Tracks)
    {
        if (!library.TryGetTrack(trackScore.TrackId, out var track))
        {
            Console.WriteLine($"- [Unknown] TrackId: {trackScore.TrackId} | score={trackScore.Score:F3} | {trackScore.Reason}");
            continue;
        }

        Console.WriteLine($"- {track.Title} by {track.Artist} | score={trackScore.Score:F3} | {trackScore.Reason}");
    }
}

Console.WriteLine();
Console.WriteLine("==================================================");

sealed class InMemoryPlayEventStore : IPlayEventStore
{
    private readonly List<PlayEvent> _events;

    public InMemoryPlayEventStore(List<PlayEvent> events)
    {
        _events = events;
    }

    public IReadOnlyList<PlayEvent> GetRecentEvents(string userId, TimeSpan window)
    {
        // Simple mock since our synthetic data timestamps can span past the current time
        return _events
            .Where(e => e.UserId == userId)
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
