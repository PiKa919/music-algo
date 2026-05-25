using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MusicAlgo.Recs.Core;

public sealed class InMemoryEmbeddingStore : IEmbeddingStore
{
    private readonly Dictionary<string, float[]> _embeddings;

    public InMemoryEmbeddingStore(Dictionary<string, float[]> embeddings)
    {
        _embeddings = embeddings;
    }

    public bool TryGetTrackEmbedding(string trackId, out float[] embedding) =>
        _embeddings.TryGetValue(trackId, out embedding!);

    public IEnumerable<string> GetAllTrackIds() => _embeddings.Keys;
}

public sealed class JsonEmbeddingStore : IEmbeddingStore
{
    private readonly Dictionary<string, float[]> _embeddings;

    private JsonEmbeddingStore(Dictionary<string, float[]> embeddings)
    {
        _embeddings = embeddings;
    }

    public static JsonEmbeddingStore Load(string path)
    {
        var json = File.ReadAllText(path);
        var data = JsonSerializer.Deserialize<Dictionary<string, float[]>>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        if (data == null)
        {
            throw new InvalidDataException("Embeddings file was empty or invalid.");
        }

        return new JsonEmbeddingStore(data);
    }

    public bool TryGetTrackEmbedding(string trackId, out float[] embedding) =>
        _embeddings.TryGetValue(trackId, out embedding!);

    public IEnumerable<string> GetAllTrackIds() => _embeddings.Keys;
}

public sealed class BruteForceAnnIndex : IAnnIndex
{
    private readonly IEmbeddingStore _embeddingStore;

    public BruteForceAnnIndex(IEmbeddingStore embeddingStore)
    {
        _embeddingStore = embeddingStore;
    }

    public IReadOnlyList<(string TrackId, double Score)> Search(
        float[] vector,
        int k,
        HashSet<string>? excludeTrackIds = null)
    {
        var results = new List<(string TrackId, double Score)>();
        foreach (var trackId in _embeddingStore.GetAllTrackIds())
        {
            if (excludeTrackIds != null && excludeTrackIds.Contains(trackId))
            {
                continue;
            }

            if (!_embeddingStore.TryGetTrackEmbedding(trackId, out var embedding))
            {
                continue;
            }

            var score = Similarity.CosineSimilarity(vector, embedding);
            results.Add((trackId, score));
        }

        return results
            .OrderByDescending(result => result.Score)
            .Take(k)
            .ToList();
    }
}

public sealed class UserEmbeddingUpdater
{
    public float[] Update(float[]? current, float[] trackEmbedding, double alpha)
    {
        if (trackEmbedding.Length == 0)
        {
            return current ?? Array.Empty<float>();
        }

        if (current == null || current.Length == 0)
        {
            var fresh = new float[trackEmbedding.Length];
            Array.Copy(trackEmbedding, fresh, trackEmbedding.Length);
            return fresh;
        }

        var next = new float[current.Length];
        var weight = Math.Clamp(alpha, 0d, 1d);
        for (var i = 0; i < current.Length; i++)
        {
            next[i] = (float)((1d - weight) * current[i] + weight * trackEmbedding[i]);
        }

        return next;
    }

    public float[] BuildFromEvents(
        IEnumerable<PlayEvent> events,
        IEmbeddingStore embeddingStore,
        double alphaBase)
    {
        float[]? current = null;
        foreach (var playEvent in events.OrderBy(e => e.TimestampUtc))
        {
            if (!embeddingStore.TryGetTrackEmbedding(playEvent.TrackId, out var embedding))
            {
                continue;
            }

            var alpha = alphaBase * playEvent.CompletionRatio;
            current = Update(current, embedding, alpha);
        }

        return current ?? Array.Empty<float>();
    }
}

public sealed class ContentBasedRecommender
{
    private readonly IEmbeddingStore _embeddingStore;
    private readonly IAnnIndex _annIndex;

    public ContentBasedRecommender(IEmbeddingStore embeddingStore, IAnnIndex annIndex)
    {
        _embeddingStore = embeddingStore;
        _annIndex = annIndex;
    }

    public IReadOnlyList<TrackScore> RecommendFromSeed(
        string seedTrackId,
        int k,
        HashSet<string>? excludeTrackIds = null)
    {
        if (!_embeddingStore.TryGetTrackEmbedding(seedTrackId, out var embedding))
        {
            return Array.Empty<TrackScore>();
        }

        var results = _annIndex.Search(embedding, k + 1, excludeTrackIds);
        return results
            .Where(result => result.TrackId != seedTrackId)
            .Take(k)
            .Select(result => new TrackScore(result.TrackId, result.Score, "content"))
            .ToList();
    }

    public IReadOnlyList<TrackScore> RecommendFromEmbedding(
        float[] embedding,
        int k,
        HashSet<string>? excludeTrackIds = null)
    {
        var results = _annIndex.Search(embedding, k, excludeTrackIds);
        return results
            .Select(result => new TrackScore(result.TrackId, result.Score, "content"))
            .ToList();
    }
}

public sealed class CollaborativeRecommender
{
    public IReadOnlyList<TrackScore> Recommend(
        IReadOnlyList<PlayEvent> events,
        HashSet<string> excludeTrackIds,
        int k)
    {
        var scores = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var playEvent in events)
        {
            if (excludeTrackIds.Contains(playEvent.TrackId))
            {
                continue;
            }

            var weight = 0.5d + 0.5d * playEvent.CompletionRatio;
            scores.TryGetValue(playEvent.TrackId, out var current);
            scores[playEvent.TrackId] = current + weight;
        }

        return scores
            .OrderByDescending(pair => pair.Value)
            .Take(k)
            .Select(pair => new TrackScore(pair.Key, pair.Value, "collab"))
            .ToList();
    }
}

public sealed class RecencyRanker
{
    private readonly IClock _clock;

    public RecencyRanker(IClock clock)
    {
        _clock = clock;
    }

    public IReadOnlyList<TrackScore> ApplyBoost(
        IReadOnlyList<TrackScore> input,
        IReadOnlyDictionary<string, DateTimeOffset> lastPlayedUtc,
        TimeSpan halfLife)
    {
        var now = _clock.UtcNow;
        var decayConstant = Math.Log(2d) / halfLife.TotalSeconds;
        return input
            .Select(score =>
            {
                if (!lastPlayedUtc.TryGetValue(score.TrackId, out var lastPlayed))
                {
                    return score;
                }

                var ageSeconds = Math.Max(0d, (now - lastPlayed).TotalSeconds);
                var decay = Math.Exp(-decayConstant * ageSeconds);
                var boosted = score.Score * (1d + decay);
                return score with { Score = boosted };
            })
            .OrderByDescending(item => item.Score)
            .ToList();
    }

    public double RecencyWeight(DateTimeOffset timestampUtc, TimeSpan halfLife)
    {
        var ageSeconds = Math.Max(0d, (_clock.UtcNow - timestampUtc).TotalSeconds);
        var decayConstant = Math.Log(2d) / halfLife.TotalSeconds;
        return Math.Exp(-decayConstant * ageSeconds);
    }
}

public sealed class RecommendationEngine
{
    private readonly ContentBasedRecommender _content;
    private readonly CollaborativeRecommender _collab;
    private readonly UserEmbeddingUpdater _embeddingUpdater;
    private readonly RecencyRanker _recency;
    private readonly IPlayEventStore _playEvents;
    private readonly ITrackLibrary _library;
    private readonly IEmbeddingStore _embeddingStore;

    private readonly TimeSpan _collabWindow = TimeSpan.FromDays(90);
    private readonly TimeSpan _discoveryWindow = TimeSpan.FromDays(365);
    private readonly TimeSpan _latestWindow = TimeSpan.FromDays(30);
    private readonly TimeSpan _recencyHalfLife = TimeSpan.FromDays(7);

    public RecommendationEngine(
        ContentBasedRecommender content,
        CollaborativeRecommender collab,
        UserEmbeddingUpdater embeddingUpdater,
        RecencyRanker recency,
        IPlayEventStore playEvents,
        ITrackLibrary library,
        IEmbeddingStore embeddingStore)
    {
        _content = content;
        _collab = collab;
        _embeddingUpdater = embeddingUpdater;
        _recency = recency;
        _playEvents = playEvents;
        _library = library;
        _embeddingStore = embeddingStore;
    }

    public RecommendationResult Recommend(RecommendationRequest request)
    {
        return request.Mode switch
        {
            RecommendationMode.NextTrack => RecommendNextTrack(request),
            RecommendationMode.Discovery => RecommendDiscovery(request),
            RecommendationMode.LatestPlaylist => RecommendLatest(request),
            RecommendationMode.RandomAlbum => RecommendRandomAlbum(request),
            _ => new RecommendationResult(Array.Empty<TrackScore>())
        };
    }

    private IReadOnlyList<TrackScore> GetColdStartTracks(int count, HashSet<string> exclude)
    {
        return _library.GetAllTracks()
            .Where(t => !exclude.Contains(t.TrackId))
            .OrderByDescending(t => t.ReleaseDateUtc ?? DateTimeOffset.MinValue) // Latest first
            .Take(count)
            .Select(t => new TrackScore(t.TrackId, 0.5d, "cold_start"))
            .ToList();
    }

    private RecommendationResult RecommendNextTrack(RecommendationRequest request)
    {
        var recentEvents = _playEvents.GetRecentEvents(request.UserId, _collabWindow);
        var exclude = new HashSet<string>(request.SessionTrackIds);

        var seedTrackId = request.SeedTrackId ?? request.SessionTrackIds.LastOrDefault();
        var contentScores = seedTrackId == null
            ? Array.Empty<TrackScore>()
            : _content.RecommendFromSeed(seedTrackId, request.CandidateCount, exclude);

        var collabScores = _collab.Recommend(recentEvents, exclude, request.CandidateCount);

        var merged = MergeScores(contentScores, collabScores, 0.7d, 0.3d);
        if (merged.Count == 0)
        {
            merged = GetColdStartTracks(request.ResultCount, exclude);
        }

        return new RecommendationResult(merged.Take(request.ResultCount).ToList());
    }

    private RecommendationResult RecommendDiscovery(RecommendationRequest request)
    {
        var recentEvents = _playEvents.GetRecentEvents(request.UserId, _discoveryWindow);
        var exclude = new HashSet<string>(recentEvents.Select(ev => ev.TrackId));
        foreach (var id in request.SessionTrackIds)
        {
            exclude.Add(id);
        }

        var userEmbedding = _embeddingUpdater.BuildFromEvents(recentEvents, _embeddingStore, 0.2d);
        if (userEmbedding.Length == 0)
        {
            return new RecommendationResult(GetColdStartTracks(request.ResultCount, exclude));
        }

        var contentScores = _content.RecommendFromEmbedding(userEmbedding, request.CandidateCount, exclude);
        if (contentScores.Count == 0)
        {
            contentScores = GetColdStartTracks(request.ResultCount, exclude);
        }

        return new RecommendationResult(contentScores.Take(request.ResultCount).ToList());
    }

    private RecommendationResult RecommendLatest(RecommendationRequest request)
    {
        var recentEvents = _playEvents.GetRecentEvents(request.UserId, _latestWindow);
        if (recentEvents.Count == 0)
        {
            return new RecommendationResult(GetColdStartTracks(request.ResultCount, new HashSet<string>()));
        }

        var scores = new Dictionary<string, double>(StringComparer.Ordinal);
        var lastPlayed = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);

        foreach (var playEvent in recentEvents)
        {
            var weight = 0.2d + 0.8d * playEvent.CompletionRatio;
            var recencyWeight = _recency.RecencyWeight(playEvent.TimestampUtc, _recencyHalfLife);
            scores.TryGetValue(playEvent.TrackId, out var current);
            scores[playEvent.TrackId] = current + weight * recencyWeight;
            lastPlayed[playEvent.TrackId] = playEvent.TimestampUtc;
        }

        var trackScores = scores
            .OrderByDescending(pair => pair.Value)
            .Select(pair => new TrackScore(pair.Key, pair.Value, "latest"))
            .ToList();

        var boostedFavorites = _recency.ApplyBoost(trackScores, lastPlayed, _recencyHalfLife);

        // Target: Blending 70% favorites and 30% discoveries
        var discoveryCount = (int)Math.Max(1, Math.Round(request.ResultCount * 0.3d));
        var favoritesCount = Math.Max(1, request.ResultCount - discoveryCount);

        var finalFavorites = boostedFavorites.Take(favoritesCount).ToList();
        var playedTrackIds = new HashSet<string>(boostedFavorites.Select(f => f.TrackId));

        // Retrieve similar sound, tone, genre discoveries from the top 3 favorites
        var discoveries = new List<TrackScore>();
        var topFavorites = finalFavorites.Take(3).ToList();
        
        foreach (var fav in topFavorites)
        {
            var similar = _content.RecommendFromSeed(fav.TrackId, discoveryCount, playedTrackIds);
            foreach (var simTrack in similar)
            {
                var scaledScore = simTrack.Score * 0.7d; // scale so they blend gracefully
                discoveries.Add(simTrack with { Score = scaledScore, Reason = "latest_discovery" });
            }
        }

        var uniqueDiscoveries = discoveries
            .GroupBy(d => d.TrackId)
            .Select(g => g.First())
            .OrderByDescending(d => d.Score)
            .Take(discoveryCount)
            .ToList();

        // Interleave flow: 2 favorites followed by 1 matching discovery
        var blendedList = new List<TrackScore>(request.ResultCount);
        var favIndex = 0;
        var discIndex = 0;

        while (blendedList.Count < request.ResultCount && (favIndex < finalFavorites.Count || discIndex < uniqueDiscoveries.Count))
        {
            for (var i = 0; i < 2 && favIndex < finalFavorites.Count; i++)
            {
                blendedList.Add(finalFavorites[favIndex++]);
            }

            if (discIndex < uniqueDiscoveries.Count)
            {
                blendedList.Add(uniqueDiscoveries[discIndex++]);
            }
        }

        // Fill up to result count with remaining favorites if any
        while (blendedList.Count < request.ResultCount && favIndex < boostedFavorites.Count)
        {
            blendedList.Add(boostedFavorites[favIndex++]);
        }

        return new RecommendationResult(blendedList.Take(request.ResultCount).ToList());
    }

    private RecommendationResult RecommendRandomAlbum(RecommendationRequest request)
    {
        var recentEvents = _playEvents.GetRecentEvents(request.UserId, _collabWindow);
        var albumWeights = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var playEvent in recentEvents)
        {
            if (!_library.TryGetTrack(playEvent.TrackId, out var track))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(track.AlbumId))
            {
                continue;
            }

            var weight = 0.5d + 0.5d * playEvent.CompletionRatio;
            albumWeights.TryGetValue(track.AlbumId, out var current);
            albumWeights[track.AlbumId] = current + weight;
        }

        string selectedAlbum;
        if (albumWeights.Count == 0)
        {
            // Pick a random album from the catalog
            var allAlbums = _library.GetAllTracks()
                .Where(t => !string.IsNullOrWhiteSpace(t.AlbumId))
                .Select(t => t.AlbumId)
                .Distinct()
                .ToList();

            if (allAlbums.Count == 0)
            {
                return new RecommendationResult(Array.Empty<TrackScore>());
            }

            selectedAlbum = allAlbums[new Random().Next(allAlbums.Count)];
        }
        else
        {
            selectedAlbum = PickWeightedRandom(albumWeights);
        }

        var tracks = _library
            .GetAllTracks()
            .Where(track => track.AlbumId == selectedAlbum)
            .Take(request.ResultCount)
            .Select(track => new TrackScore(track.TrackId, 1d, "random_album"))
            .ToList();

        return new RecommendationResult(tracks);
    }

    private static IReadOnlyList<TrackScore> MergeScores(
        IReadOnlyList<TrackScore> primary,
        IReadOnlyList<TrackScore> secondary,
        double primaryWeight,
        double secondaryWeight)
    {
        var scores = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var score in primary)
        {
            scores.TryGetValue(score.TrackId, out var current);
            scores[score.TrackId] = current + score.Score * primaryWeight;
        }

        foreach (var score in secondary)
        {
            scores.TryGetValue(score.TrackId, out var current);
            scores[score.TrackId] = current + score.Score * secondaryWeight;
        }

        return scores
            .OrderByDescending(pair => pair.Value)
            .Select(pair => new TrackScore(pair.Key, pair.Value, "merged"))
            .ToList();
    }

    private static string PickWeightedRandom(Dictionary<string, double> weights)
    {
        var total = weights.Values.Sum();
        if (total <= 0d)
        {
            return weights.Keys.First();
        }

        var roll = new Random().NextDouble() * total;
        foreach (var pair in weights)
        {
            roll -= pair.Value;
            if (roll <= 0d)
            {
                return pair.Key;
            }
        }

        return weights.Keys.Last();
    }
}

public sealed class BillboardIngestor
{
    public IReadOnlyList<BillboardEntry> LoadFromCsv(string path, int startYear, int endYear)
    {
        using var reader = new StreamReader(path);
        var header = reader.ReadLine();
        if (header == null)
        {
            return Array.Empty<BillboardEntry>();
        }

        var columns = header.Split(',').Select(col => col.Trim().ToLowerInvariant()).ToArray();
        var dateIdx = FindIndex(columns, new[] { "chart_date", "date", "week", "chart_week" });
        var rankIdx = FindIndex(columns, new[] { "rank", "position", "chart_rank" });
        var titleIdx = FindIndex(columns, new[] { "title", "song", "track", "song_title" });
        var artistIdx = FindIndex(columns, new[] { "artist", "performer", "artist_name" });

        if (dateIdx < 0 || rankIdx < 0 || titleIdx < 0 || artistIdx < 0)
        {
            return Array.Empty<BillboardEntry>();
        }

        var entries = new List<BillboardEntry>();
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var parts = SplitCsvLine(line, columns.Length);
            if (parts.Length != columns.Length)
            {
                continue;
            }

            if (!DateTime.TryParse(parts[dateIdx], out var chartDate))
            {
                continue;
            }

            if (chartDate.Year < startYear || chartDate.Year > endYear)
            {
                continue;
            }

            if (!int.TryParse(parts[rankIdx], out var rank))
            {
                continue;
            }

            entries.Add(new BillboardEntry(
                chartDate.Date,
                rank,
                parts[titleIdx].Trim(),
                parts[artistIdx].Trim()));
        }

        return entries;
    }

    public IReadOnlyList<BillboardEntry> LoadFromJson(string path, int startYear, int endYear)
    {
        var json = File.ReadAllText(path);
        var raw = JsonSerializer.Deserialize<List<BillboardJsonEntry>>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        if (raw == null)
        {
            return Array.Empty<BillboardEntry>();
        }

        return raw
            .Where(entry => entry.ChartDate.HasValue)
            .Where(entry => entry.ChartDate!.Value.Year >= startYear && entry.ChartDate!.Value.Year <= endYear)
            .Where(entry => entry.Rank.HasValue)
            .Select(entry => new BillboardEntry(
                entry.ChartDate!.Value,
                entry.Rank!.Value,
                entry.Title ?? string.Empty,
                entry.Artist ?? string.Empty))
            .ToList();
    }

    private static int FindIndex(string[] columns, string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            var index = Array.IndexOf(columns, candidate);
            if (index >= 0)
            {
                return index;
            }
        }

        return -1;
    }

    private static string[] SplitCsvLine(string line, int columnCount)
    {
        var values = new List<string>(columnCount);
        var current = new List<char>();
        var inQuotes = false;

        foreach (var ch in line)
        {
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (ch == ',' && !inQuotes)
            {
                values.Add(new string(current.ToArray()));
                current.Clear();
                continue;
            }

            current.Add(ch);
        }

        values.Add(new string(current.ToArray()));
        return values.ToArray();
    }

    private sealed class BillboardJsonEntry
    {
        public DateTime? ChartDate { get; set; }
        public int? Rank { get; set; }
        public string? Title { get; set; }
        public string? Artist { get; set; }
    }
}

public sealed class BillboardMatcher
{
    public IReadOnlyList<BillboardMatch> MatchEntries(
        IReadOnlyList<BillboardEntry> entries,
        IReadOnlyList<TrackMetadata> library,
        double threshold = 0.82d)
    {
        var matches = new List<BillboardMatch>();
        foreach (var entry in entries)
        {
            var bestScore = 0d;
            string? bestTrackId = null;

            foreach (var track in library)
            {
                var titleScore = Similarity.CompositeStringScore(entry.Title, track.Title);
                var artistScore = Similarity.CompositeStringScore(entry.Artist, track.Artist);
                var score = 0.6d * titleScore + 0.4d * artistScore;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestTrackId = track.TrackId;
                }
            }

            if (bestTrackId != null && bestScore >= threshold)
            {
                matches.Add(new BillboardMatch(entry, bestTrackId, bestScore));
            }
        }

        return matches;
    }
}

public sealed class ColdStartEmbeddingStore : IEmbeddingStore
{
    private readonly IEmbeddingStore _baseStore;
    private readonly ITrackLibrary _library;
    private readonly Dictionary<string, float[]> _fallbackCache = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    public ColdStartEmbeddingStore(IEmbeddingStore baseStore, ITrackLibrary library)
    {
        _baseStore = baseStore;
        _library = library;
    }

    public IEnumerable<string> GetAllTrackIds()
    {
        return _baseStore.GetAllTrackIds().Union(_library.GetAllTracks().Select(t => t.TrackId));
    }

    public bool TryGetTrackEmbedding(string trackId, out float[] embedding)
    {
        if (_baseStore.TryGetTrackEmbedding(trackId, out embedding!))
        {
            return true;
        }

        lock (_lock)
        {
            if (_fallbackCache.TryGetValue(trackId, out embedding!))
            {
                return true;
            }

            if (!_library.TryGetTrack(trackId, out var track))
            {
                embedding = Array.Empty<float>();
                return false;
            }

            var artistTracks = _library.GetAllTracks()
                .Where(t => t.TrackId != trackId && string.Equals(t.Artist, track.Artist, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var embeddings = new List<float[]>();
            foreach (var t in artistTracks)
            {
                if (_baseStore.TryGetTrackEmbedding(t.TrackId, out var emb))
                {
                    embeddings.Add(emb);
                }
            }

            if (embeddings.Count == 0)
            {
                var genreTracks = _library.GetAllTracks()
                    .Where(t => t.TrackId != trackId && t.Genres.Intersect(track.Genres, StringComparer.OrdinalIgnoreCase).Any())
                    .Take(20)
                    .ToList();

                foreach (var t in genreTracks)
                {
                    if (_baseStore.TryGetTrackEmbedding(t.TrackId, out var emb))
                    {
                        embeddings.Add(emb);
                    }
                }
            }

            if (embeddings.Count > 0)
            {
                var dim = embeddings[0].Length;
                var avg = new float[dim];
                for (var i = 0; i < dim; i++)
                {
                    avg[i] = embeddings.Sum(e => e[i]) / embeddings.Count;
                }
                _fallbackCache[trackId] = avg;
                embedding = avg;
                return true;
            }

            embedding = Array.Empty<float>();
            return false;
        }
    }
}

