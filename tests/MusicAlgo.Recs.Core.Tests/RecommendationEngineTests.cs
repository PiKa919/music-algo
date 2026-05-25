using MusicAlgo.Recs.Core;

namespace MusicAlgo.Recs.Core.Tests;

public class RecommendationEngineTests
{
    [Fact]
    public void Discovery_ExcludesAlreadyPlayedAndSessionTracks()
    {
        var now = DateTimeOffset.UtcNow;
        var events = new[]
        {
            new PlayEvent("u1", "a", now.AddDays(-2), 180, 200, false, false),
            new PlayEvent("u1", "b", now.AddDays(-1), 200, 200, true, false)
        };

        var tracks = new[]
        {
            Track("a", "album-1"),
            Track("b", "album-1"),
            Track("c", "album-2"),
            Track("d", "album-3")
        };

        var embeddings = new InMemoryEmbeddingStore(new Dictionary<string, float[]>
        {
            ["a"] = new[] { 1f, 0f },
            ["b"] = new[] { 0.9f, 0.1f },
            ["c"] = new[] { 0.95f, 0.05f },
            ["d"] = new[] { 0f, 1f }
        });

        var engine = CreateEngine(events, tracks, embeddings);

        var request = new RecommendationRequest(
            "u1",
            RecommendationMode.Discovery,
            SeedTrackId: null,
            SessionTrackIds: new[] { "c" },
            CandidateCount: 10,
            ResultCount: 5);

        var result = engine.Recommend(request);

        Assert.DoesNotContain(result.Tracks, t => t.TrackId == "a");
        Assert.DoesNotContain(result.Tracks, t => t.TrackId == "b");
        Assert.DoesNotContain(result.Tracks, t => t.TrackId == "c");
    }

    [Fact]
    public void RandomAlbum_ReturnsTracksFromWeightedAlbumOnly()
    {
        var now = DateTimeOffset.UtcNow;
        var events = new[]
        {
            new PlayEvent("u1", "a1", now.AddMinutes(-30), 220, 220, true, false),
            new PlayEvent("u1", "a2", now.AddMinutes(-20), 180, 220, false, false),
            new PlayEvent("u1", "a1", now.AddMinutes(-10), 200, 220, false, false)
        };

        var tracks = new[]
        {
            Track("a1", "album-a"),
            Track("a2", "album-a"),
            Track("b1", "album-b")
        };

        var embeddings = new InMemoryEmbeddingStore(new Dictionary<string, float[]>
        {
            ["a1"] = new[] { 1f, 0f },
            ["a2"] = new[] { 0.8f, 0.2f },
            ["b1"] = new[] { 0f, 1f }
        });

        var engine = CreateEngine(events, tracks, embeddings);

        var result = engine.Recommend(new RecommendationRequest(
            "u1",
            RecommendationMode.RandomAlbum,
            SeedTrackId: null,
            SessionTrackIds: Array.Empty<string>(),
            CandidateCount: 10,
            ResultCount: 10));

        Assert.NotEmpty(result.Tracks);
        Assert.All(result.Tracks, t => Assert.StartsWith("a", t.TrackId));
    }

    [Fact]
    public void NextTrack_DoesNotRecommendTracksAlreadyInSession()
    {
        var now = DateTimeOffset.UtcNow;
        var events = new[]
        {
            new PlayEvent("u1", "seed", now.AddHours(-2), 120, 120, true, false),
            new PlayEvent("u1", "x", now.AddHours(-1), 120, 120, true, false)
        };

        var tracks = new[]
        {
            Track("seed", "album-1"),
            Track("x", "album-2"),
            Track("y", "album-3")
        };

        var embeddings = new InMemoryEmbeddingStore(new Dictionary<string, float[]>
        {
            ["seed"] = new[] { 1f, 0f },
            ["x"] = new[] { 0.95f, 0.05f },
            ["y"] = new[] { 0.4f, 0.6f }
        });

        var engine = CreateEngine(events, tracks, embeddings);

        var result = engine.Recommend(new RecommendationRequest(
            "u1",
            RecommendationMode.NextTrack,
            SeedTrackId: "seed",
            SessionTrackIds: new[] { "x" },
            CandidateCount: 10,
            ResultCount: 5));

        Assert.DoesNotContain(result.Tracks, t => t.TrackId == "x");
    }

    private static RecommendationEngine CreateEngine(
        IEnumerable<PlayEvent> events,
        IEnumerable<TrackMetadata> tracks,
        IEmbeddingStore embeddingStore)
    {
        var ann = new BruteForceAnnIndex(embeddingStore);
        return new RecommendationEngine(
            new ContentBasedRecommender(embeddingStore, ann),
            new CollaborativeRecommender(),
            new UserEmbeddingUpdater(),
            new RecencyRanker(new FakeClock { UtcNow = DateTimeOffset.UtcNow }),
            new InMemoryPlayEventStoreForTests(events),
            new InMemoryTrackLibraryForTests(tracks),
            embeddingStore);
    }

    private static TrackMetadata Track(string id, string albumId)
        => new(
            id,
            $"track-{id}",
            "artist",
            "album",
            albumId,
            200,
            DateTimeOffset.UtcNow.AddYears(-1),
            new[] { "pop" });
}
